using System.Windows;

namespace GuacClient;

public partial class App : Application
{
    private readonly AppState _state = new();

    private async void App_Startup(object sender, StartupEventArgs e)
    {
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        _state.LoadCredentials();

        // Try saved token first — skips login (and TOTP) if still valid
        if (!string.IsNullOrEmpty(_state.Token) && !string.IsNullOrEmpty(_state.ServerUrl))
        {
            try
            {
                using var api = new GuacamoleAPI(_state.ServerUrl);
                api.SetExistingToken(_state.Token, _state.DataSource, _state.AvailableDataSources);
                var connections = await api.GetConnectionsAsync();

                // Token still valid — use saved password for RDP pass-through
                _state.SessionPassword = _state.SavedPassword;

                if (await ShowConnectionList(connections))
                    return; // user closed window normally
                // else logged out — fall through to login loop
            }
            catch
            {
                // Token expired or server unreachable — fall through to login
            }
        }

        // Login loop
        while (true)
        {
            var loginWin = new LoginWindow(_state);
            if (loginWin.ShowDialog() != true)
            {
                Shutdown();
                return;
            }

            var connections = loginWin.Connections ?? [];
            if (await ShowConnectionList(connections))
                return;
            // logged out → loop back
        }
    }

    /// <summary>Shows the connection list. Returns true when the app should exit, false on logout.</summary>
    private async Task<bool> ShowConnectionList(List<ConnectionInfo> connections)
    {
        var listWin = new ConnectionListWindow(_state);
        listWin.SetConnections(connections);
        var result = listWin.ShowDialog();
        if (result != false) { Shutdown(); return true; }
        return false;
    }
}
