using System.Text;

namespace GuacClient;

/// <summary>
/// Stateful parser that buffers incoming WebSocket text data and emits
/// complete Guacamole instructions one at a time.
/// </summary>
public class GuacamoleInstructionParser
{
    private readonly StringBuilder _buffer = new();

    public void Append(string data) => _buffer.Append(data);

    /// <summary>
    /// Attempts to read the next complete instruction from the buffer.
    /// Returns null if no complete instruction is available yet.
    /// </summary>
    public string[]? TryReadNext()
    {
        var buf = _buffer.ToString();
        int semicolon = buf.IndexOf(';');
        if (semicolon < 0) return null;

        string raw = buf[..(semicolon + 1)];
        _buffer.Remove(0, semicolon + 1);

        return GuacamoleProtocol.Decode(raw);
    }

    /// <summary>
    /// Reads all currently available complete instructions.
    /// </summary>
    public IEnumerable<string[]> ReadAll()
    {
        string[]? instruction;
        while ((instruction = TryReadNext()) != null)
            yield return instruction;
    }
}
