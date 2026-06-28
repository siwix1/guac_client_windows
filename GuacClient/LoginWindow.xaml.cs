using System.Windows;

namespace GuacClient;

public partial class LoginWindow : Window
{
    private readonly AppState _state;

    public List<ConnectionInfo>? Connections { get; private set; }

    public LoginWindow(AppState state)
    {
        _state = state;
        InitializeComponent();
        DataContext = _state;

        // Pre-fill saved password
        if (!string.IsNullOrEmpty(_state.SavedPassword))
            PasswordBox.Password = _state.SavedPassword;

        UsernameBox.Focus();
    }

    private async void LoginButton_Click(object sender, RoutedEventArgs e)
    {
        ErrorText.Visibility = Visibility.Collapsed;
        var password = PasswordBox.Password;

        if (string.IsNullOrWhiteSpace(_state.ServerUrl) ||
            string.IsNullOrWhiteSpace(_state.Username)  ||
            string.IsNullOrEmpty(password))
        {
            ShowError("Please fill in all fields.");
            return;
        }

        IsEnabled = false;
        using var api = new GuacamoleAPI(_state.ServerUrl);
        try
        {
            var error = await api.LoginAsync(_state.Username, password);

            if (error == "totp_required")
            {
                var totp = PromptTotp();
                if (totp == null) { IsEnabled = true; return; }
                error = await api.LoginAsync(_state.Username, password, totp);
            }

            if (error != null) { ShowError(error); return; }

            _state.Token                 = api.Token;
            _state.DataSource            = api.DataSource;
            _state.AvailableDataSources  = api.AvailableDataSources;
            _state.SessionPassword       = password;
            _state.SaveCredentials(password, api.Token!, api.DataSource!, api.AvailableDataSources);

            Connections = await api.GetConnectionsAsync();
            DialogResult = true;
        }
        catch (Exception ex)
        {
            ShowError(ex.Message);
        }
        finally
        {
            IsEnabled = true;
        }
    }

    private static string? PromptTotp()
    {
        var dlg = new TotpDialog { Owner = Application.Current.MainWindow };
        return dlg.ShowDialog() == true ? dlg.Code : null;
    }

    private void ShowError(string message)
    {
        ErrorText.Text = message;
        ErrorText.Visibility = Visibility.Visible;
    }
}
