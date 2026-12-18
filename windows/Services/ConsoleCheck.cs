using System.Net.Sockets;
using ProxmoxSpiceManager.Models;

namespace ProxmoxSpiceManager.Services;

// Whether remote-viewer will reach the SPICE proxy address Proxmox gave, checked before the
// viewer opens so a failure can be explained instead of its bare "Unable to connect to the
// graphic server". Same checks and wording as console_proxy_problem() in the Linux app.
public static class ConsoleCheck
{
    // The spiceproxy POST body for this cluster: the Host URL's address when the console
    // goes through it (as the Proxmox web UI does), nothing when Proxmox picks its node name.
    public static string? RequestBody(ClusterConfig cluster) =>
        !cluster.ConsoleViaProxmox
        && Uri.TryCreate(cluster.Host, UriKind.Absolute, out var uri) && uri.DnsSafeHost.Length > 0
            ? "proxy=" + Uri.EscapeDataString(uri.DnsSafeHost)
            : null;

    // (host, port) of the proxy URL in Proxmox's answer, e.g. http://pve:3128
    public static (string Host, int Port) ProxyAddress(string proxy)
    {
        var text = proxy.Contains("://") ? proxy : "http://" + proxy;
        if (!Uri.TryCreate(text, UriKind.Absolute, out var uri) || uri.DnsSafeHost.Length == 0)
            return ("", 3128);
        return (uri.DnsSafeHost, uri.IsDefaultPort ? 3128 : uri.Port);
    }

    // null when reachable; otherwise why not. Looks the name up and opens (then closes) a
    // TCP connection; nothing is sent.
    public static async Task<string?> ProblemAsync(string proxy, int timeoutMs = 3000)
    {
        var (host, port) = ProxyAddress(proxy);
        if (host.Length == 0)
            return "Proxmox didn't say which address to use.";

        System.Net.IPAddress[] addresses;
        try
        {
            using var dnsCts = new CancellationTokenSource(timeoutMs);
            addresses = await System.Net.Dns.GetHostAddressesAsync(host, dnsCts.Token);
        }
        catch (Exception ex) when (ex is SocketException or OperationCanceledException or ArgumentException)
        {
            return "This PC can't find that name in DNS.";
        }
        if (addresses.Length == 0)
            return "This PC can't find that name in DNS.";

        string? problem = null;
        foreach (var address in addresses.Take(2)) // at most two tries, so at most 2x the timeout
        {
            using var client = new TcpClient(address.AddressFamily);
            using var cts = new CancellationTokenSource(timeoutMs);
            try
            {
                await client.ConnectAsync(address, port, cts.Token);
                return null;
            }
            catch (OperationCanceledException)
            {
                problem = $"Nothing answered on port {port}: a firewall may be blocking it.";
            }
            catch (SocketException ex) when (ex.SocketErrorCode == SocketError.ConnectionRefused)
            {
                problem = $"The connection to port {port} was refused.";
            }
            catch (SocketException ex)
            {
                problem = $"Can't connect: {ex.Message.TrimEnd('.')}.";
            }
        }
        return problem;
    }
}
