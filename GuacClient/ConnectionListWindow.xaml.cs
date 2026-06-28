using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace GuacClient;

public partial class ConnectionListWindow : Window
{
    private readonly AppState _state;
    private List<ConnectionInfo> _allConnections = [];

    public ConnectionListWindow(AppState state)
    {
        _state = state;
        InitializeComponent();
    }

    public void SetConnections(List<ConnectionInfo> connections)
    {
        _allConnections = connections;
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var q = SearchBox.Text.Trim();
        var filtered = string.IsNullOrEmpty(q)
            ? _allConnections
            : _allConnections.Where(c => c.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        ConnectionList.ItemsSource = filtered;

        if (filtered.Count == 0)
        {
            EmptyText.Text = _allConnections.Count == 0
                ? "No connections returned from server"
                : "No connections match your search";
            EmptyText.Visibility = Visibility.Visible;
        }
        else
        {
            EmptyText.Visibility = Visibility.Collapsed;
        }
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ConnectionList_DoubleClick(object sender, MouseButtonEventArgs e) => OpenSelected();
    private void Connect_Click(object sender, RoutedEventArgs e) => OpenSelected();

    private void OpenSelected()
    {
        if (ConnectionList.SelectedItem is not ConnectionInfo conn) return;
        OpenConnection(conn);
    }

    private void OpenConnection(ConnectionInfo conn)
    {
        if (_state.Token == null) return;
        var serverUrl = _state.ServerUrl;
        var token = _state.Token;

        // Use the data source the connection was fetched from, not the auth default
        var win = new RemoteDesktopWindow(conn, serverUrl, token, conn.DataSource, _state.Username, _state.SessionPassword);
        win.Owner = this;
        win.Show();
    }

    private void Logout_Click(object sender, RoutedEventArgs e)
    {
        _state.Logout();
        DialogResult = false;
        Close();
    }
}
