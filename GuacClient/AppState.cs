using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GuacClient;

public class AppState : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    private static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "GuacClient", "settings.json");

    private string _serverUrl     = "";
    private string _username      = "";
    private string _savedPassword = "";
    private string? _token;
    private string? _dataSource;

    public string ServerUrl
    {
        get => _serverUrl;
        set { _serverUrl = value; OnPropertyChanged(); }
    }

    public string Username
    {
        get => _username;
        set { _username = value; OnPropertyChanged(); }
    }

    public string SavedPassword   => _savedPassword;
    public string SessionPassword { get; set; } = "";

    public string? Token
    {
        get => _token;
        set { _token = value; OnPropertyChanged(); OnPropertyChanged(nameof(IsLoggedIn)); }
    }

    public string? DataSource
    {
        get => _dataSource;
        set { _dataSource = value; OnPropertyChanged(); }
    }

    public List<string> AvailableDataSources { get; set; } = [];

    public bool IsLoggedIn => _token != null;

    public void SaveCredentials(string password, string token, string dataSource, List<string> availableDataSources)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            var data = JsonSerializer.Serialize(new
            {
                ServerUrl            = _serverUrl,
                Username             = _username,
                Password             = Encrypt(password),
                Token                = Encrypt(token),
                DataSource           = dataSource,
                AvailableDataSources = availableDataSources,
            });
            File.WriteAllText(SettingsPath, data);
        }
        catch { }
    }

    public void LoadCredentials()
    {
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath)).RootElement;
            if (doc.TryGetProperty("ServerUrl",  out var s)) ServerUrl      = s.GetString() ?? "";
            if (doc.TryGetProperty("Username",   out var u)) Username       = u.GetString() ?? "";
            if (doc.TryGetProperty("Password",   out var p)) _savedPassword = Decrypt(p.GetString() ?? "");
            if (doc.TryGetProperty("Token",      out var t)) _token         = Decrypt(t.GetString() ?? "");
            if (doc.TryGetProperty("DataSource", out var d)) _dataSource    = d.GetString();
            if (doc.TryGetProperty("AvailableDataSources", out var ads))
                AvailableDataSources = [.. ads.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0)];
        }
        catch { }
    }

    public void Logout()
    {
        Token = null;
        DataSource = null;
        AvailableDataSources = [];
        // Clear saved token so next launch shows login
        try
        {
            if (!File.Exists(SettingsPath)) return;
            var doc  = JsonDocument.Parse(File.ReadAllText(SettingsPath)).RootElement;
            var data = JsonSerializer.Serialize(new
            {
                ServerUrl = _serverUrl,
                Username  = _username,
                Password  = doc.TryGetProperty("Password", out var p) ? p.GetString() : "",
                Token     = "",
                DataSource           = (string?)null,
                AvailableDataSources = Array.Empty<string>(),
            });
            File.WriteAllText(SettingsPath, data);
        }
        catch { }
    }

    private static string Encrypt(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        var encrypted = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(value), null, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(encrypted);
    }

    private static string Decrypt(string value)
    {
        if (string.IsNullOrEmpty(value)) return "";
        try
        {
            var bytes = ProtectedData.Unprotect(
                Convert.FromBase64String(value), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch { return ""; }
    }
}
