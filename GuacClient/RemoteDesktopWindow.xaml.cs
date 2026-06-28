using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GuacClient;

public partial class RemoteDesktopWindow : Window
{
    private readonly ConnectionInfo _conn;
    private readonly string _serverUrl;
    private readonly string _token;
    private readonly string _dataSource;
    private readonly string _username;
    private readonly string _password;

    private GuacamoleTunnel? _tunnel;
    private readonly GuacamoleDisplay _display = new();
    private int _mouseButtonMask = 0;
    private Point _cursorHotspot;

    public RemoteDesktopWindow(ConnectionInfo conn, string serverUrl, string token, string dataSource,
        string username, string password)
    {
        _conn       = conn;
        _serverUrl  = serverUrl;
        _token      = token;
        _dataSource = dataSource;
        _username   = username;
        _password   = password;

        InitializeComponent();
        Title = conn.Name;
        Loaded += OnLoaded;
        Closed += OnClosed;

        _display.FrameReady    += OnFrameReady;
        _display.CursorChanged += OnCursorChanged;
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        // Use physical pixels for the remote session size
        var dpi   = VisualTreeHelper.GetDpi(this);
        int w     = (int)(ActualWidth  * dpi.DpiScaleX);
        int h     = (int)(ActualHeight * dpi.DpiScaleY);
        int dpiX  = (int)(96 * dpi.DpiScaleX);

        _tunnel = new GuacamoleTunnel();
        _tunnel.BatchReceived += OnBatch;
        _tunnel.Disconnected  += OnDisconnected;

        try
        {
            await _tunnel.ConnectAsync(_serverUrl, _token, _dataSource, _conn.Id, w, h, dpiX, _username, _password);
            StatusText.Visibility = Visibility.Collapsed;
            Focus();
        }
        catch (Exception ex)
        {
            StatusText.Text = $"Failed to connect: {ex.Message}";
        }
    }

    private async void OnClosed(object? sender, EventArgs e)
    {
        if (_tunnel != null)
            await _tunnel.DisposeAsync();
    }

    private void OnBatch(List<string[]> batch)
    {
        Dispatcher.InvokeAsync(() =>
        {
            foreach (var instruction in batch)
                _display.HandleInstruction(instruction);
        });
    }

    private void OnFrameReady()
    {
        // Bind Source once — WriteableBitmap notifies WPF of pixel changes automatically
        var bmp = _display.GetLayer(0);
        if (bmp != null && !ReferenceEquals(DisplayImage.Source, bmp))
            DisplayImage.Source = bmp;
    }

    private void OnCursorChanged(BitmapSource cursor, Point hotspot)
    {
        _cursorHotspot    = hotspot;
        CursorImage.Source = cursor;
        CursorImage.Width  = cursor.PixelWidth;
        CursorImage.Height = cursor.PixelHeight;
    }

    private void OnDisconnected(Exception? ex)
    {
        Dispatcher.Invoke(() =>
        {
            StatusText.Text = ex != null ? $"Disconnected: {ex.Message}" : "Disconnected";
            StatusText.Visibility = Visibility.Visible;
        });
    }

    // ── Input handling ───────────────────────────────────────────────

    private void Window_KeyDown(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        bool shift = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
        int sym = KeySymMapping.ToKeySym(e.Key, shift);
        if (sym != 0)
            _tunnel?.EnqueueKey(sym, true);
    }

    private void Window_KeyUp(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        bool shift = Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift);
        int sym = KeySymMapping.ToKeySym(e.Key, shift);
        if (sym != 0)
            _tunnel?.EnqueueKey(sym, false);
    }

    private (int x, int y) ScaleMousePos(System.Windows.Point pos)
    {
        double scaleX = _display.Width  / DisplayImage.ActualWidth;
        double scaleY = _display.Height / DisplayImage.ActualHeight;
        return ((int)(pos.X * scaleX), (int)(pos.Y * scaleY));
    }

    private void UpdateCursorOverlay(System.Windows.Point imagePos)
    {
        Canvas.SetLeft(CursorImage, imagePos.X - _cursorHotspot.X);
        Canvas.SetTop (CursorImage, imagePos.Y - _cursorHotspot.Y);
    }

    private void Display_MouseMove(object sender, MouseEventArgs e)
    {
        var pos = e.GetPosition(DisplayImage);
        UpdateCursorOverlay(pos);
        var (x, y) = ScaleMousePos(pos);
        _tunnel?.EnqueueMouse(x, y, _mouseButtonMask);
    }

    private void Display_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _mouseButtonMask |= GetButtonMask(e.ChangedButton);
        var (x, y) = ScaleMousePos(e.GetPosition(DisplayImage));
        _tunnel?.EnqueueMouse(x, y, _mouseButtonMask);
    }

    private void Display_MouseUp(object sender, MouseButtonEventArgs e)
    {
        _mouseButtonMask &= ~GetButtonMask(e.ChangedButton);
        var (x, y) = ScaleMousePos(e.GetPosition(DisplayImage));
        _tunnel?.EnqueueMouse(x, y, _mouseButtonMask);
    }

    private void Display_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        var (x, y) = ScaleMousePos(e.GetPosition(DisplayImage));
        int scrollMask = e.Delta > 0 ? 8 : 16;
        _tunnel?.EnqueueMouse(x, y, _mouseButtonMask | scrollMask);
        _tunnel?.EnqueueMouse(x, y, _mouseButtonMask);
    }

    private static int GetButtonMask(MouseButton button) => button switch
    {
        MouseButton.Left   => 1,
        MouseButton.Middle => 2,
        MouseButton.Right  => 4,
        _                  => 0
    };
}
