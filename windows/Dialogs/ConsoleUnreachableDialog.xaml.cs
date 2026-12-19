using System.Windows;
using ProxmoxSpiceManager.Models;
using ProxmoxSpiceManager.Services;

namespace ProxmoxSpiceManager.Dialogs;

public enum ConsoleChoice { Cancel, Switch, Anyway }

public partial class ConsoleUnreachableDialog : Window
{
    public ConsoleChoice Choice { get; private set; } = ConsoleChoice.Cancel;

    public ConsoleUnreachableDialog(ClusterConfig cluster, string proxy, string problem)
    {
        InitializeComponent();
        var (host, port) = ConsoleCheck.ProxyAddress(proxy);
        var server = Uri.TryCreate(cluster.Host, UriKind.Absolute, out var uri) ? uri.DnsSafeHost : cluster.Host;

        AddressText.Text = $"{host}:{port}";
        ProblemText.Text = problem;
        if (cluster.ConsoleViaProxmox)
        {
            AdviceText.Text = $"This is the node's own name, from its hostname setting in Proxmox. Make sure " +
                $"{host} has an entry in your DNS server, or in this PC's hosts file, pointing " +
                $"at the Proxmox server. Or connect through the address this app uses, {server}, instead.";
            SwitchBtn.Content = "Use server address";
        }
        else
        {
            AdviceText.Text = $"This is the server address from {cluster.Name}'s settings. Check that " +
                $"port {port} is open between this PC and the server: Proxmox's SPICE proxy " +
                "listens there. Or try Proxmox's own node name instead.";
            SwitchBtn.Content = "Use Proxmox's node name";
        }
    }

    private void OnSwitch(object sender, RoutedEventArgs e)
    {
        Choice = ConsoleChoice.Switch;
        DialogResult = true;
    }

    private void OnAnyway(object sender, RoutedEventArgs e)
    {
        Choice = ConsoleChoice.Anyway;
        DialogResult = true;
    }
}
