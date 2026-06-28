using System.Net.WebSockets;
using System.Text;
using System.Threading.Channels;

namespace GuacClient;

public class GuacamoleTunnel : IAsyncDisposable
{
    private readonly ClientWebSocket _ws = new();
    private readonly GuacamoleInstructionParser _parser = new();
    private readonly CancellationTokenSource _cts = new();
    private readonly Channel<string> _sendQueue = Channel.CreateUnbounded<string>(
        new UnboundedChannelOptions { SingleReader = true });
    private Task? _receiveLoop;
    private Task? _sendLoop;
    private Timer? _keepAlive;

    private string _username = "";
    private string _password = "";

    /// <summary>Fired once per WebSocket receive with all display instructions in that message.</summary>
    public event Action<List<string[]>>? BatchReceived;
    public event Action<Exception?>? Disconnected;

    public bool IsConnected => _ws.State == WebSocketState.Open;

    public async Task ConnectAsync(string serverUrl, string token, string dataSource,
        string connectionId, int width, int height, int dpi,
        string username, string password)
    {
        _username = username;
        _password = password;

        var wsBase = serverUrl
            .TrimEnd('/')
            .Replace("https://", "wss://")
            .Replace("http://", "ws://")
            + "/websocket-tunnel";

        var ianaTimezone = GetIanaTimezone();

        var url = $"{wsBase}" +
                  $"?token={Uri.EscapeDataString(token)}" +
                  $"&GUAC_ID={Uri.EscapeDataString(connectionId)}" +
                  $"&GUAC_TYPE=c" +
                  $"&GUAC_DATA_SOURCE={Uri.EscapeDataString(dataSource)}" +
                  $"&GUAC_WIDTH={width}" +
                  $"&GUAC_HEIGHT={height}" +
                  $"&GUAC_DPI={dpi}" +
                  $"&GUAC_IMAGE=image%2Fpng" +
                  $"&GUAC_IMAGE=image%2Fwebp" +
                  $"&GUAC_AUDIO=audio%2FL16" +
                  $"&GUAC_TIMEZONE={Uri.EscapeDataString(ianaTimezone)}";

        GuacamoleAPI.Log($"Connecting: {url}");

        _ws.Options.AddSubProtocol("guacamole");
        await _ws.ConnectAsync(new Uri(url), _cts.Token);

        GuacamoleAPI.Log("WebSocket connected");

        _receiveLoop = ReceiveLoopAsync();
        _sendLoop    = SendLoopAsync();

        _keepAlive = new Timer(_ => Enqueue(GuacamoleProtocol.Nop()),
            null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
    }

    private async Task ReceiveLoopAsync()
    {
        var buf = new byte[1 << 20]; // 1MB receive buffer
        try
        {
            while (!_cts.IsCancellationRequested && _ws.State == WebSocketState.Open)
            {
                var result = await _ws.ReceiveAsync(buf, _cts.Token);
                if (result.MessageType == WebSocketMessageType.Close)
                    break;

                _parser.Append(Encoding.UTF8.GetString(buf, 0, result.Count));

                List<string[]>? batch = null;
                foreach (var instruction in _parser.ReadAll())
                {
                    var opcode = instruction[0];

                    if (opcode == "" || opcode == "nop")
                        continue;

                    if (opcode == "required")
                    {
                        await HandleRequired(instruction);
                        continue;
                    }

                    if (opcode == "error")
                    {
                        var msg  = instruction.Length > 1 ? instruction[1] : "unknown";
                        var code = instruction.Length > 2 ? instruction[2] : "?";
                        GuacamoleAPI.Log($"Server error {code}: {msg}");
                        Disconnected?.Invoke(new Exception($"Server error {code}: {msg}"));
                        return;
                    }

                    batch ??= new List<string[]>();
                    batch.Add(instruction);
                }

                if (batch != null)
                    BatchReceived?.Invoke(batch);
            }
            Disconnected?.Invoke(null);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            GuacamoleAPI.Log($"Tunnel error: {ex.Message}");
            Disconnected?.Invoke(ex);
        }
    }

    /// <summary>
    /// Responds to a 'required' instruction by sending argv streams for each requested param.
    /// </summary>
    private async Task HandleRequired(string[] instruction)
    {
        var fields = instruction[1..];
        GuacamoleAPI.Log($"Required: [{string.Join(", ", fields)}]");

        for (int i = 0; i < fields.Length; i++)
        {
            var value = fields[i] switch
            {
                "username" => _username,
                "password" => _password,
                _          => ""
            };
            await SendArgvStreamAsync(i, fields[i], value);
        }
    }

    private async Task SendArgvStreamAsync(int streamIndex, string name, string value)
    {
        Enqueue(GuacamoleProtocol.Encode("argv", streamIndex.ToString(), "text/plain", name));
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(value));
        Enqueue(GuacamoleProtocol.Encode("blob", streamIndex.ToString(), b64));
        Enqueue(GuacamoleProtocol.Encode("end",  streamIndex.ToString()));
        // Give the send loop a moment to flush before we proceed
        await Task.Yield();
    }

    public void EnqueueMouse(int x, int y, int buttonMask) =>
        Enqueue(GuacamoleProtocol.Mouse(x, y, buttonMask));

    public void EnqueueKey(int keysym, bool pressed) =>
        Enqueue(GuacamoleProtocol.Key(keysym, pressed));

    private void Enqueue(string message) =>
        _sendQueue.Writer.TryWrite(message);

    private async Task SendLoopAsync()
    {
        await foreach (var message in _sendQueue.Reader.ReadAllAsync(_cts.Token))
        {
            if (_ws.State != WebSocketState.Open) continue;
            try
            {
                var bytes = Encoding.UTF8.GetBytes(message);
                await _ws.SendAsync(bytes, WebSocketMessageType.Text, true, _cts.Token);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex) { GuacamoleAPI.Log($"Send error: {ex.Message}"); }
        }
    }

    private static string GetIanaTimezone()
    {
        var local = TimeZoneInfo.Local;
        if (TimeZoneInfo.TryConvertWindowsIdToIanaId(local.Id, out var iana))
            return iana;
        return local.Id.Contains('/') ? local.Id : "UTC";
    }

    public async ValueTask DisposeAsync()
    {
        _keepAlive?.Dispose();
        _sendQueue.Writer.Complete();
        await _cts.CancelAsync();
        if (_ws.State == WebSocketState.Open)
            await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
        _ws.Dispose();
    }
}
