using System.Text;

namespace GuacClient;

/// <summary>
/// Encodes and decodes messages in the Guacamole protocol format.
/// Format: LENGTH.VALUE,LENGTH.VALUE,...;
/// Example: "4.draw,1.0,4.COPY;"
/// </summary>
public static class GuacamoleProtocol
{
    public static string Encode(params string[] args)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            sb.Append(arg.Length);
            sb.Append('.');
            sb.Append(arg);
            sb.Append(i < args.Length - 1 ? ',' : ';');
        }
        return sb.ToString();
    }

    /// <summary>
    /// Decodes a single complete instruction (ending with ';') into its arguments.
    /// </summary>
    public static string[]? Decode(string instruction)
    {
        if (!instruction.EndsWith(';'))
            return null;

        var args = new List<string>();
        int pos = 0;
        int end = instruction.Length - 1; // exclude trailing ';'

        while (pos < end)
        {
            int dot = instruction.IndexOf('.', pos);
            if (dot < 0) return null;

            if (!int.TryParse(instruction[pos..dot], out int length))
                return null;

            int valueStart = dot + 1;
            int valueEnd = valueStart + length;
            if (valueEnd > end) return null;

            args.Add(instruction[valueStart..valueEnd]);
            pos = valueEnd;

            if (pos < end)
            {
                if (instruction[pos] != ',') return null;
                pos++;
            }
        }

        return args.Count > 0 ? args.ToArray() : null;
    }

    // Common instruction builders
    public static string Nop() => Encode("nop");
    public static string Size(int width, int height, int dpi) => Encode("size", width.ToString(), height.ToString(), dpi.ToString());
    public static string Audio(params string[] mimeTypes) => Encode(["audio", .. mimeTypes]);
    public static string Video(params string[] mimeTypes) => Encode(["video", .. mimeTypes]);
    public static string Image(params string[] mimeTypes) => Encode(["image", .. mimeTypes]);
    public static string Connect(string token, string dataSource, string connectionId) =>
        Encode("connect", "token", token, "GUAC_DATA_SOURCE", dataSource, "GUAC_ID", connectionId);
    public static string Mouse(int x, int y, int buttonMask) => Encode("mouse", x.ToString(), y.ToString(), buttonMask.ToString());
    public static string Key(int keysym, bool pressed) => Encode("key", keysym.ToString(), pressed ? "1" : "0");
    public static string ClipboardSend(string text) => Encode("clipboard", "stream-1", "text/plain", text);
    public static string Sync(long timestamp) => Encode("sync", timestamp.ToString());
}
