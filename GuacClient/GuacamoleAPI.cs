using System.IO;
using System.Net.Http;
using System.Text.Json;

namespace GuacClient;

public record ConnectionInfo(string Id, string Name, string Protocol, string DataSource);

public class GuacamoleAPI : IDisposable
{
    private readonly HttpClient _http;
    private readonly string _baseUrl;

    public string? Token { get; private set; }
    public string? DataSource { get; private set; }
    public List<string> AvailableDataSources { get; private set; } = [];

    public GuacamoleAPI(string baseUrl)
    {
        _baseUrl = baseUrl.TrimEnd('/');
        _http = new HttpClient(new HttpClientHandler
        {
            AllowAutoRedirect = false,
            ServerCertificateCustomValidationCallback = HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
        });
    }

    public async Task<string?> LoginAsync(string username, string password, string? totp = null)
    {
        var fields = new Dictionary<string, string>
        {
            ["username"] = username,
            ["password"] = password,
        };
        if (totp != null)
            fields["guac-totp"] = totp;

        var content = new FormUrlEncodedContent(fields);
        HttpResponseMessage response;
        try
        {
            response = await _http.PostAsync($"{_baseUrl}/api/tokens", content);
        }
        catch (Exception ex)
        {
            return $"Connection failed: {ex.Message}";
        }

        var body = await response.Content.ReadAsStringAsync();

        if ((int)response.StatusCode is 301 or 302 or 307 or 308)
            return "Redirected — check server URL or proxy settings";

        var ct = response.Content.Headers.ContentType?.MediaType ?? "";
        if (ct.Contains("text/html"))
            return "Unexpected HTML response — possible SSO/proxy interception";

        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            return "totp_required";

        if (!response.IsSuccessStatusCode)
        {
            try
            {
                var err = JsonDocument.Parse(body).RootElement;
                return err.TryGetProperty("message", out var msg) ? msg.GetString() : $"HTTP {(int)response.StatusCode}";
            }
            catch { return $"HTTP {(int)response.StatusCode}"; }
        }

        try
        {
            var doc = JsonDocument.Parse(body).RootElement;
            Token = doc.GetProperty("authToken").GetString();
            DataSource = doc.GetProperty("dataSource").GetString();

            AvailableDataSources = doc.TryGetProperty("availableDataSources", out var ds)
                ? [.. ds.EnumerateArray().Select(x => x.GetString() ?? "").Where(s => s.Length > 0)]
                : [DataSource ?? ""];

            Log($"Login OK — dataSource: {DataSource}, availableDataSources: [{string.Join(", ", AvailableDataSources)}]");
        }
        catch
        {
            Log($"Failed to parse auth response: {body}");
            return "Failed to parse auth response";
        }

        return null;
    }

    /// <summary>
    /// Restores a previously saved token without logging in again.
    /// Call GetConnectionsAsync() after this to verify the token is still valid.
    /// </summary>
    public void SetExistingToken(string token, string? dataSource, List<string> availableDataSources)
    {
        Token                = token;
        DataSource           = dataSource;
        AvailableDataSources = availableDataSources;
    }

    /// <summary>
    /// Queries all available data sources and merges the results.
    /// </summary>
    public async Task<List<ConnectionInfo>> GetConnectionsAsync()
    {
        if (Token == null)
            throw new InvalidOperationException("Not authenticated");

        var result = new List<ConnectionInfo>();

        foreach (var ds in AvailableDataSources)
        {
            var url = $"{_baseUrl}/api/session/data/{ds}/connections?token={Uri.EscapeDataString(Token)}";
            try
            {
                var response = await _http.GetAsync(url);
                var body = await response.Content.ReadAsStringAsync();
                Log($"GET {ds}/connections → HTTP {(int)response.StatusCode}\n{body}");

                if (!response.IsSuccessStatusCode) continue;

                var doc = JsonDocument.Parse(body).RootElement;
                foreach (var prop in doc.EnumerateObject())
                {
                    var obj = prop.Value;
                    var id = prop.Name;
                    var name = obj.TryGetProperty("name", out var n) ? n.GetString() ?? id : id;
                    var protocol = obj.TryGetProperty("protocol", out var p) ? p.GetString() ?? "" : "";
                    result.Add(new ConnectionInfo(id, name, protocol, ds));
                }
            }
            catch (Exception ex)
            {
                Log($"Error fetching from {ds}: {ex.Message}");
            }
        }

        return [.. result.OrderBy(c => c.Name)];
    }

    public void Logout()
    {
        Token = null;
        DataSource = null;
        AvailableDataSources = [];
    }

    public void Dispose() => _http.Dispose();

    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GuacClient", "debug.log");

    internal static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:HH:mm:ss}] {message}\n\n");
        }
        catch { }
    }
}
