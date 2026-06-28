using System.Windows;

namespace GuacClient;

public partial class TotpDialog : Window
{
    public string Code => CodeBox.Text;

    public TotpDialog() => InitializeComponent();

    private void Verify_Click(object sender, RoutedEventArgs e)
    {
        if (CodeBox.Text.Length == 6)
            DialogResult = true;
    }
}
