using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GuacClient;

/// <summary>
/// Maintains the layer-based display state from Guacamole drawing instructions.
/// Layer 0 is the main visible layer. Negative indices are off-screen buffers.
/// Call Render() to get a BitmapSource suitable for display.
/// </summary>
public class GuacamoleDisplay
{
    private readonly Dictionary<int, WriteableBitmap> _layers = new();
    private int _width = 1024;
    private int _height = 768;

    public int Width => _width;
    public int Height => _height;

    /// <summary>Raised on the UI thread when a sync instruction means the frame is ready.</summary>
    public event Action? FrameReady;

    /// <summary>Raised when the remote cursor image or hotspot changes.</summary>
    public event Action<BitmapSource, Point>? CursorChanged;

    public WriteableBitmap? GetLayer(int index) => _layers.GetValueOrDefault(index);

    private WriteableBitmap GetOrCreateLayer(int index, int? w = null, int? h = null)
    {
        if (!_layers.TryGetValue(index, out var bmp))
        {
            bmp = new WriteableBitmap(w ?? _width, h ?? _height, 96, 96, PixelFormats.Bgra32, null);
            _layers[index] = bmp;
        }
        return bmp;
    }

    public void HandleInstruction(string[] args)
    {
        if (args.Length == 0) return;
        switch (args[0])
        {
            case "size" when args.Length >= 3:
                HandleSize(args);
                break;
            case "png" when args.Length >= 6:
                HandlePng(args);
                break;
            case "img" when args.Length >= 7:
                HandleImg(args);
                break;
            case "blob" when args.Length >= 3:
                HandleBlob(args);
                break;
            case "end" when args.Length >= 2:
                HandleEnd(args);
                break;
            case "copy" when args.Length >= 10:
                HandleCopy(args);
                break;
            case "rect" when args.Length >= 7:
                HandleRect(args);
                break;
            case "cfill" when args.Length >= 7:
                HandleCfill(args);
                break;
            case "transfer" when args.Length >= 10:
                HandleTransfer(args);
                break;
            case "cursor" when args.Length >= 8:
                HandleCursor(args);
                break;
            case "sync":
                FrameReady?.Invoke();
                break;
        }
    }

    private void HandleSize(string[] args)
    {
        // size, layer, width, height
        if (!int.TryParse(args[1], out int layer)) return;
        if (!int.TryParse(args[2], out int w)) return;
        if (!int.TryParse(args[3], out int h)) return;

        if (layer == 0) { _width = w; _height = h; }

        var bmp = new WriteableBitmap(w, h, 96, 96, PixelFormats.Bgra32, null);
        _layers[layer] = bmp;
    }

    private void HandlePng(string[] args)
    {
        // png, channelMask, layer, x, y, data(base64)
        if (!int.TryParse(args[2], out int layer)) return;
        if (!int.TryParse(args[3], out int x)) return;
        if (!int.TryParse(args[4], out int y)) return;

        try
        {
            var bytes = Convert.FromBase64String(args[5]);
            DrawImageBytes(bytes, layer, x, y);
        }
        catch { }
    }

    // For streaming image instructions (img/blob/end)
    private readonly Dictionary<int, (int layer, int x, int y, string mime, List<byte> data)> _streams = new();

    private void HandleImg(string[] args)
    {
        // img, stream, channelMask, layer, mime, x, y
        if (!int.TryParse(args[1], out int stream)) return;
        if (!int.TryParse(args[3], out int layer)) return;
        if (!int.TryParse(args[5], out int x)) return;
        if (!int.TryParse(args[6], out int y)) return;
        string mime = args[4];
        _streams[stream] = (layer, x, y, mime, []);
    }

    private void HandleBlob(string[] args)
    {
        // blob, stream, data(base64)
        if (!int.TryParse(args[1], out int stream)) return;
        if (!_streams.TryGetValue(stream, out var s)) return;
        try
        {
            var bytes = Convert.FromBase64String(args[2]);
            s.data.AddRange(bytes);
            _streams[stream] = s;
        }
        catch { }
    }

    private void HandleEnd(string[] args)
    {
        // end, stream
        if (!int.TryParse(args[1], out int stream)) return;
        if (!_streams.Remove(stream, out var s)) return;
        DrawImageBytes([.. s.data], s.layer, s.x, s.y);
    }

    private void DrawImageBytes(byte[] bytes, int layer, int x, int y)
    {
        try
        {
            var ms = new MemoryStream(bytes);
            var decoder = BitmapDecoder.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            var frame = decoder.Frames[0];

            // Convert to Bgra32
            var converted = new FormatConvertedBitmap(frame, PixelFormats.Bgra32, null, 0);
            int w = converted.PixelWidth;
            int h = converted.PixelHeight;
            var pixels = new byte[w * h * 4];
            converted.CopyPixels(pixels, w * 4, 0);

            var target = GetOrCreateLayer(layer);
            var destRect = new Int32Rect(x, y, Math.Min(w, target.PixelWidth - x), Math.Min(h, target.PixelHeight - y));
            if (destRect.Width > 0 && destRect.Height > 0)
                target.WritePixels(destRect, pixels, w * 4, 0);
        }
        catch { }
    }

    private void HandleCopy(string[] args)
    {
        // copy, srcLayer, srcX, srcY, srcW, srcH, channelMask, dstLayer, dstX, dstY
        if (!int.TryParse(args[1], out int srcLayer)) return;
        if (!int.TryParse(args[2], out int srcX)) return;
        if (!int.TryParse(args[3], out int srcY)) return;
        if (!int.TryParse(args[4], out int srcW)) return;
        if (!int.TryParse(args[5], out int srcH)) return;
        if (!int.TryParse(args[7], out int dstLayer)) return;
        if (!int.TryParse(args[8], out int dstX)) return;
        if (!int.TryParse(args[9], out int dstY)) return;

        var src = GetLayer(srcLayer);
        if (src == null) return;
        var dst = GetOrCreateLayer(dstLayer);

        int w = Math.Min(srcW, Math.Min(src.PixelWidth - srcX, dst.PixelWidth - dstX));
        int h = Math.Min(srcH, Math.Min(src.PixelHeight - srcY, dst.PixelHeight - dstY));
        if (w <= 0 || h <= 0) return;

        var pixels = new byte[w * h * 4];
        src.CopyPixels(new Int32Rect(srcX, srcY, w, h), pixels, w * 4, 0);
        dst.WritePixels(new Int32Rect(dstX, dstY, w, h), pixels, w * 4, 0);
    }

    private void HandleRect(string[] args)
    {
        // rect, layer, x, y, width, height
        // (used to define clip/composite region — minimal stub for now)
    }

    private void HandleCfill(string[] args)
    {
        // cfill, channelMask, layer, r, g, b, a
        if (!int.TryParse(args[2], out int layer)) return;
        if (!int.TryParse(args[3], out int r)) return;
        if (!int.TryParse(args[4], out int g)) return;
        if (!int.TryParse(args[5], out int b)) return;
        if (!int.TryParse(args[6], out int a)) return;

        var target = GetOrCreateLayer(layer);
        int w = target.PixelWidth;
        int h = target.PixelHeight;
        var pixels = new byte[w * h * 4];
        for (int i = 0; i < w * h; i++)
        {
            pixels[i * 4 + 0] = (byte)b;
            pixels[i * 4 + 1] = (byte)g;
            pixels[i * 4 + 2] = (byte)r;
            pixels[i * 4 + 3] = (byte)a;
        }
        target.WritePixels(new Int32Rect(0, 0, w, h), pixels, w * 4, 0);
    }

    private void HandleCursor(string[] args)
    {
        // cursor, hotspot_x, hotspot_y, src_layer, src_x, src_y, width, height
        if (!int.TryParse(args[1], out int hotX)) return;
        if (!int.TryParse(args[2], out int hotY)) return;
        if (!int.TryParse(args[3], out int srcLayer)) return;
        if (!int.TryParse(args[4], out int srcX)) return;
        if (!int.TryParse(args[5], out int srcY)) return;
        if (!int.TryParse(args[6], out int w)) return;
        if (!int.TryParse(args[7], out int h)) return;
        if (w <= 0 || h <= 0) return;

        var layer = GetLayer(srcLayer);
        if (layer == null) return;

        int safeW = Math.Min(w, layer.PixelWidth  - srcX);
        int safeH = Math.Min(h, layer.PixelHeight - srcY);
        if (safeW <= 0 || safeH <= 0) return;

        var pixels = new byte[safeW * safeH * 4];
        layer.CopyPixels(new Int32Rect(srcX, srcY, safeW, safeH), pixels, safeW * 4, 0);

        var cursor = BitmapSource.Create(safeW, safeH, 96, 96, PixelFormats.Bgra32, null, pixels, safeW * 4);
        cursor.Freeze();
        CursorChanged?.Invoke(cursor, new Point(hotX, hotY));
    }

    private void HandleTransfer(string[] args)
    {
        // transfer, srcLayer, srcX, srcY, srcW, srcH, fn, dstLayer, dstX, dstY
        // Treat as a copy for basic compatibility
        if (args.Length >= 10)
        {
            var copyArgs = new[] { "copy", args[1], args[2], args[3], args[4], args[5], "3", args[7], args[8], args[9] };
            HandleCopy(copyArgs);
        }
    }
}
