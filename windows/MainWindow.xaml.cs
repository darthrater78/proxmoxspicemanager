using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ProxmoxSpiceManager.Models;
using ProxmoxSpiceManager.Services;

namespace ProxmoxSpiceManager;

public partial class MainWindow : Window
{
    private AppConfig _config;
    private int _selectedClusterIdx = -1;
    private readonly Dictionary<string, (bool? Online, int? VmCount)> _clusterStatus = new();
    private readonly Dictionary<string, AuthInfo> _authCache = new();
    private ObservableCollection<VmDisplayItem> _vmItems = [];
    private ICollectionView? _vmView;
    // Node headings folded away; kept across refreshes and regrouping
    private readonly HashSet<string> _collapsedNodes = new();
    private string? _loadedClusterName;
    private List<string> _offlineNodes = [];  // named in the summary; their VMs aren't listed

    // Single source of truth for the version is <Version> in the csproj.
    // The <Version> from the csproj as written (2026.12.22, 2026.12.22-2), without the "+commit"
    // the SDK appends; the assembly version would drop the zero and the -2
    private static readonly string AppVersion =
        (System.Reflection.CustomAttributeExtensions.GetCustomAttribute<System.Reflection.AssemblyInformationalVersionAttribute>(
            typeof(MainWindow).Assembly)?.InformationalVersion ?? "0.0.0").Split('+')[0];

    public MainWindow()
    {
        InitializeComponent();
        Title = $"Proxmox SPICE Manager v{AppVersion}";
        VersionText.Text = $"Proxmox VE · v{AppVersion}";
        ReleaseNotesLink.ToolTip = $"What's new in v{AppVersion}";
        _config = ConfigService.Load();
        _config.NoteOptions ??= [];
        _config.VmNotes ??= new Dictionary<string, string>();
        ConfigService.MigrateSecrets(_config);

        VmList.ItemsSource = _vmItems;
        _vmView = CollectionViewSource.GetDefaultView(_vmItems);
        _vmView.Filter = VmFilterPredicate;
        if (!VmComparer.Labels.ContainsKey(_config.VmSort)) _config.VmSort = "vmid";
        GroupToggle.IsChecked = _config.GroupByNode;
        VmDisplayItem.ShowIpv6 = _config.ShowIpv6;
        Ipv6Toggle.IsChecked = _config.ShowIpv6;
        ApplySortAndGrouping();

        RefreshClusterList();
        UpdateListState();
        UpdateInspector();

        if (_config.Clusters.Count > 0)
        {
            _selectedClusterIdx = 0;
            RefreshClusterList();
            Loaded += async (_, _) => await RefreshVmsAsync();
        }
    }

    private void SaveConfig()
    {
        _config.Version = "1.0.0";
        ConfigService.Save(_config);
    }

    // ── Appearance ─────────────────────────────────────────────────────────
    private void OnOpenAppearance(object sender, RoutedEventArgs e)
    {
        RefreshAppearanceChoices();
        // Line the flyout up with the sidebar rather than with the small button
        AppearancePopup.HorizontalOffset = -AppearanceBtn.TranslatePoint(new Point(0, 0), this).X;
        AppearancePopup.IsOpen = true;
    }

    private void RefreshAppearanceChoices()
    {
        ThemeChoices.ItemsSource = Themes.All.Values.Select(t => new ThemeChoice
        {
            Name = t.Name,
            Crust = new SolidColorBrush(t.Crust),
            Base = new SolidColorBrush(t.Base),
            Surface = new SolidColorBrush(t.Surface1),
            Text = new SolidColorBrush(t.Subtext0),
            Accent = new SolidColorBrush(Themes.AccentColor(t, ThemeManager.CurrentAccent)),
            IsSelected = t.Name == ThemeManager.Current.Name,
        }).ToList();
        AccentChoices.ItemsSource = Themes.Accents.Keys.Select(a => new AccentChoice
        {
            Name = a,
            Brush = new SolidColorBrush(Themes.AccentColor(ThemeManager.Current, a)),
            IsSelected = a == ThemeManager.CurrentAccent,
        }).ToList();
        AccentName.Text = ThemeManager.CurrentAccent == Themes.DefaultAccent
            ? $"{Themes.DefaultAccent} (default)"
            : ThemeManager.CurrentAccent;
    }

    private void OnThemeChoice(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not ThemeChoice choice) return;
        _config.Theme = choice.Name;
        ApplyAppearance();
    }

    private void OnAccentChoice(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not AccentChoice choice) return;
        _config.Accent = choice.Name;
        ApplyAppearance();
    }

    private void ApplyAppearance()
    {
        ThemeManager.Apply(_config.Theme, _config.Accent);
        SaveConfig();
        RefreshClusterList();
        RefreshAppearanceChoices();
    }

    // ── Cluster List ───────────────────────────────────────────────────────
    private void RefreshClusterList()
    {
        var items = new List<ClusterListItem>();
        for (int i = 0; i < _config.Clusters.Count; i++)
        {
            var c = _config.Clusters[i];
            _clusterStatus.TryGetValue(c.Name, out var status);
            items.Add(new ClusterListItem
            {
                Name = c.Name,
                Index = i,
                IsSelected = i == _selectedClusterIdx,
                Online = status.Online,
                VmCount = status.VmCount,
            });
        }
        ClusterList.ItemsSource = items;
    }

    private void OnClusterClick(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ClusterListItem item) return;
        _selectedClusterIdx = item.Index;
        RefreshClusterList();
        if (e.ClickCount == 2)
            EditCluster();
        else
            _ = RefreshVmsAsync();
    }

    private void OnAddCluster(object sender, RoutedEventArgs e)
    {
        var dlg = new Dialogs.ClusterDialog(_config) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result != null)
        {
            _config.Clusters.Add(dlg.Result);
            if (dlg.PendingSecret != null)
                ConfigService.SaveSecret(dlg.Result, dlg.PendingSecret);
            SaveConfig();
            _selectedClusterIdx = _config.Clusters.Count - 1;
            RefreshClusterList();
            _ = RefreshVmsAsync();
        }
    }

    private void EditCluster()
    {
        if (_selectedClusterIdx < 0 || _selectedClusterIdx >= _config.Clusters.Count) return;
        var cluster = _config.Clusters[_selectedClusterIdx];
        var dlg = new Dialogs.ClusterDialog(_config, cluster) { Owner = this };
        if (dlg.ShowDialog() == true && dlg.Result != null)
        {
            _config.Clusters[_selectedClusterIdx] = dlg.Result;
            if (dlg.PendingSecret != null)
                ConfigService.SaveSecret(dlg.Result, dlg.PendingSecret);
            SaveConfig();
            _authCache.Remove(cluster.Name);
            RefreshClusterList();
            _ = RefreshVmsAsync();
        }
    }

    private void RemoveCluster()
    {
        if (_selectedClusterIdx < 0 || _selectedClusterIdx >= _config.Clusters.Count) return;
        var cluster = _config.Clusters[_selectedClusterIdx];
        if (MessageBox.Show($"Remove cluster '{cluster.Name}'?", "Confirm",
            MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _authCache.Remove(cluster.Name);
        _clusterStatus.Remove(cluster.Name);
        _config.Clusters.RemoveAt(_selectedClusterIdx);
        SaveConfig();

        _selectedClusterIdx = Math.Min(_selectedClusterIdx, _config.Clusters.Count - 1);
        _vmItems.Clear();
        _loadedClusterName = null;
        RefreshClusterList();
        UpdateListState();
        if (_selectedClusterIdx >= 0)
            _ = RefreshVmsAsync();
        else
        {
            ClusterTitle.Text = "No cluster";
            FitHeader();
            StatusLabel.Text = "Add a cluster to get started";
        }
    }

    // ── Auth ───────────────────────────────────────────────────────────────
    // Show a certificate this system doesn't trust and pin it on yes (like SSH's host
    // keys). It was refused in the TLS handshake, so no token or password was sent.
    private bool TrustCertificate(ClusterConfig cluster, string fingerprint, bool changed)
    {
        var host = Uri.TryCreate(cluster.Host, UriKind.Absolute, out var uri) ? uri.Host : cluster.Host;
        const string where = "Compare it with Proxmox: Node → System → Certificates → Fingerprint.";
        var answer = changed
            ? MessageBox.Show(this,
                $"The certificate of {cluster.Name} ({host}) is not the one you trusted.\n\n" +
                "That is expected after the certificate is renewed. It is also what someone " +
                "intercepting the connection would look like.\n\n" +
                $"New SHA-256 fingerprint:\n{fingerprint}\n\n{where}\n\nTrust the new certificate?",
                "Certificate changed", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
            : MessageBox.Show(this,
                $"{host} presents a certificate this computer doesn't trust. Proxmox's own " +
                "certificate is self-signed, so this is normal the first time.\n\n" +
                $"SHA-256 fingerprint:\n{fingerprint}\n\n{where}\n\n" +
                $"Trust it for {cluster.Name}? Nothing has been sent to the server yet.",
                "Trust this certificate?", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.Yes);
        if (answer != MessageBoxResult.Yes)
            return false;
        cluster.TlsFingerprint = fingerprint;
        if (_authCache.TryGetValue(cluster.Name, out var cached))
            cached.TlsFingerprint = fingerprint;
        SaveConfig();
        return true;
    }

    // Proxmox tickets last 2 hours. A cached one is renewed after an hour (the ticket works as
    // the password for that), and one this close to expiring is dropped and the password asked.
    private static readonly TimeSpan TicketRenewAfter = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan TicketMaxAge = TimeSpan.FromMinutes(110);

    private async Task<AuthInfo?> GetAuthAsync(ClusterConfig cluster)
    {
        if (_authCache.TryGetValue(cluster.Name, out var cached))
        {
            var age = DateTime.UtcNow - cached.Issued;
            if (cached.Ticket == null || age < TicketRenewAfter)
                return cached;
            if (age < TicketMaxAge && await PasswordLoginAsync(cluster, cached.Ticket) is { } renewed)
            {
                DebugLogger.Log($"[Auth] Ticket for {cluster.Name} renewed");
                return renewed;
            }
            _authCache.Remove(cluster.Name);
        }

        if (cluster.AuthMethod == "token")
        {
            var secret = ConfigService.GetSecret(cluster);
            if (secret == null)
            {
                StatusLabel.Text = "Token secret not found — re-edit the cluster.";
                return null;
            }
            var auth = new AuthInfo
            {
                TokenId = cluster.TokenId,
                TokenSecret = secret,
                TlsFingerprint = cluster.TlsFingerprint,
            };
            _authCache[cluster.Name] = auth;
            return auth;
        }

        // Password auth — prompt
        var pwDlg = new Dialogs.PasswordDialog(cluster.Username, cluster.Host) { Owner = this };
        if (pwDlg.ShowDialog() != true || pwDlg.Password == null)
            return null;

        var authResult = await PasswordLoginAsync(cluster, pwDlg.Password);
        if (authResult == null)
            StatusLabel.Text = "Authentication failed.";
        return authResult;
    }

    // A ticket for the cluster's user, cached, from a password or the current ticket; or null
    private async Task<AuthInfo?> PasswordLoginAsync(ClusterConfig cluster, string password)
    {
        while (true)
        {
            ProxmoxApi.TakeTlsFailure(cluster.Host);
            var auth = await ProxmoxApi.AuthenticatePasswordAsync(
                cluster.Host, cluster.Username, password, cluster.TlsFingerprint);
            if (auth != null)
            {
                _authCache[cluster.Name] = auth;
                return auth;
            }
            // Refused in the TLS handshake, so the password wasn't sent: confirm, then log in
            if (ProxmoxApi.TakeTlsFailure(cluster.Host) is not { } refused ||
                !TrustCertificate(cluster, refused.Fingerprint, refused.Changed))
                return null;
        }
    }

    // ── VM Refresh ─────────────────────────────────────────────────────────
    private async Task RefreshVmsAsync()
    {
        if (_selectedClusterIdx < 0 || _selectedClusterIdx >= _config.Clusters.Count)
            return;

        var cluster = _config.Clusters[_selectedClusterIdx];
        ClusterTitle.Text = cluster.Name;
        FitHeader();
        if (_loadedClusterName != cluster.Name)
        {
            // Don't leave another cluster's VMs on screen under this cluster's name
            _vmItems.Clear();
            UpdateListState();
        }
        StatusLabel.Text = $"Loading VMs from {cluster.Name}...";
        var totalSw = DebugLogger.StartTimer($"RefreshVmsAsync for {cluster.Name}");

        try
        {
            var auth = await GetAuthAsync(cluster);
            if (auth == null)
            {
                DebugLogger.Log("[Refresh] Auth failed — aborting refresh");
                _clusterStatus[cluster.Name] = (false, null);
                RefreshClusterList();
                return;
            }

            // Phase 1: every VM (cluster/resources) and each node's state, in parallel
            ProxmoxApi.TakeTlsFailure(cluster.Host);  // only this refresh's refusal may prompt
            var phaseSw = DebugLogger.StartTimer("Phase 1: cluster/resources + nodes");
            var resourcesTask = ProxmoxApi.RequestAsync(
                cluster.Host, "/api2/json/cluster/resources?type=vm", auth: auth);
            var nodesTask = ProxmoxApi.RequestAsync(
                cluster.Host, "/api2/json/nodes", auth: auth);
            await Task.WhenAll(resourcesTask, nodesTask);
            DebugLogger.StopTimer(phaseSw, "Phase 1: cluster/resources + nodes");

            var nodesJson = await nodesTask;
            var resourcesJson = await resourcesTask;
            if ((nodesJson == null || resourcesJson == null) && ProxmoxApi.TakeTlsFailure(cluster.Host) is { } refused)
            {
                if (TrustCertificate(cluster, refused.Fingerprint, refused.Changed))
                {
                    await RefreshVmsAsync();
                    return;
                }
                StatusLabel.Text = "Certificate not trusted";
                _clusterStatus[cluster.Name] = (false, null);
                RefreshClusterList();
                return;
            }
            if (nodesJson == null || !nodesJson.Value.TryGetProperty("data", out var nodesData) ||
                resourcesJson == null || !resourcesJson.Value.TryGetProperty("data", out var resData))
            {
                StatusLabel.Text = $"Failed to connect to {cluster.Name}";
                _clusterStatus[cluster.Name] = (false, null);
                RefreshClusterList();
                return;
            }

            // A request for a VM on an offline node waits seconds for Proxmox to give up
            // (595), so those VMs are skipped and the node is named in the summary
            var onlineNodes = new HashSet<string>();
            var offlineNodes = new List<string>();
            foreach (var node in nodesData.EnumerateArray())
            {
                var name = node.TryGetProperty("node", out var nn) ? nn.GetString() ?? "" : "";
                if (name.Length == 0) continue;
                if (node.TryGetProperty("status", out var ns) && ns.GetString() == "online")
                    onlineNodes.Add(name);
                else
                    offlineNodes.Add(name);
            }
            offlineNodes.Sort(StringComparer.Ordinal);

            var vmEntries = new List<(int vmid, string name, string status, string nodeName, string pool)>();
            foreach (var res in resData.EnumerateArray())
            {
                if (!res.TryGetProperty("type", out var rtype) || rtype.GetString() != "qemu" ||
                    !res.TryGetProperty("vmid", out var rvmid) ||
                    !res.TryGetProperty("node", out var rnode) || rnode.GetString() is not string nodeName ||
                    !onlineNodes.Contains(nodeName))
                    continue;
                vmEntries.Add((rvmid.GetInt32(),
                    res.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
                    res.TryGetProperty("status", out var st) ? st.GetString() ?? "" : "",
                    nodeName,
                    res.TryGetProperty("pool", out var rpool) ? rpool.GetString() ?? "" : ""));
            }

            DebugLogger.Log($"[Refresh] Found {vmEntries.Count} VMs on {onlineNodes.Count} online nodes" +
                            (offlineNodes.Count > 0 ? $"; offline: {string.Join(", ", offlineNodes)}" : ""));

            // Phase 3: Fetch config for all VMs in parallel to check for SPICE display
            phaseSw = DebugLogger.StartTimer($"Phase 3: VM configs ({vmEntries.Count} VMs)");
            var configTasks = vmEntries.Select(e =>
                ProxmoxApi.RequestAsync(cluster.Host,
                    $"/api2/json/nodes/{e.nodeName}/qemu/{e.vmid}/config", auth: auth)
            ).ToList();
            var configResults = await Task.WhenAll(configTasks);
            DebugLogger.StopTimer(phaseSw, $"Phase 3: VM configs ({vmEntries.Count} VMs)");

            var spiceVms = new List<(int vmid, string name, string status, string nodeName, string pool, bool hasAgent, string osType, string description)>();
            for (int i = 0; i < vmEntries.Count; i++)
            {
                bool hasSpice = false;
                bool hasAgent = false;
                string osType = "";
                string description = "";
                if (configResults[i]?.TryGetProperty("data", out var cfgData) == true)
                {
                    foreach (var prop in cfgData.EnumerateObject())
                    {
                        if (prop.Name.StartsWith("vga") &&
                            prop.Value.GetString()?.Contains("qxl") == true)
                            hasSpice = true;
                        if (prop.Name == "agent" && AgentEnabled(prop.Value.ToString()))
                            hasAgent = true;
                        if (prop.Name == "ostype")
                            osType = prop.Value.GetString() ?? "";
                        if (prop.Name == "description")
                            description = prop.Value.GetString() ?? "";
                    }
                }
                if (hasSpice) spiceVms.Add((vmEntries[i].vmid, vmEntries[i].name,
                    vmEntries[i].status, vmEntries[i].nodeName, vmEntries[i].pool, hasAgent, osType, description));
            }

            DebugLogger.Log($"[Refresh] {spiceVms.Count} SPICE-enabled VMs found");

            // Phase 4a: Fetch snapshots (fast, required)
            phaseSw = DebugLogger.StartTimer($"Phase 4a: snapshots ({spiceVms.Count})");
            var snapTasks = spiceVms.Select(e =>
                ProxmoxApi.RequestAsync(cluster.Host,
                    $"/api2/json/nodes/{e.nodeName}/qemu/{e.vmid}/snapshot", auth: auth)
            ).ToList();
            var snapResults = await Task.WhenAll(snapTasks);
            DebugLogger.StopTimer(phaseSw, $"Phase 4a: snapshots ({spiceVms.Count})");

            // Build VM list and display immediately — IPs come later
            var vms = new List<VmDisplayItem>();
            for (int i = 0; i < spiceVms.Count; i++)
            {
                var e = spiceVms[i];
                int snapCount = 0;
                if (snapResults[i]?.TryGetProperty("data", out var snapData) == true)
                {
                    snapCount = snapData.EnumerateArray()
                        .Count(s => s.TryGetProperty("name", out var sn) &&
                                    sn.GetString() != "current");
                }

                vms.Add(new VmDisplayItem
                {
                    VmId = e.vmid,
                    Name = e.name,
                    Node = e.nodeName,
                    Pool = e.pool,
                    Status = e.status,
                    SnapCount = snapCount,
                    HasAgent = e.hasAgent,
                    OsType = e.osType,
                    IpNote = e.hasAgent ? "" : "no agent",
                    Notes = LookupVmNote(e.vmid) ?? "",
                    ProxmoxNotes = e.description,
                });
            }

            // Keep the selection across the reload so actions can be followed up
            var keepSelected = GetSelectedVms().Select(v => v.VmId).ToHashSet();
            _vmItems.Clear();
            foreach (var vm in vms.OrderBy(v => v.VmId))
                _vmItems.Add(vm);
            _loadedClusterName = cluster.Name;
            _offlineNodes = offlineNodes;

            _clusterStatus[cluster.Name] = (true, vms.Count);
            RefreshClusterList();
            DebugLogger.StopTimer(totalSw, $"RefreshVmsAsync for {cluster.Name} — {vms.Count} SPICE VMs");
            OnVmsLoaded(keepSelected);

            // Phase 4b: Fetch guest-agent IPs in background — only for running VMs with agent enabled
            var runningVms = _vmItems.Where(v => v.IsRunning && v.HasAgent).ToList();
            if (runningVms.Count > 0)
            {
                DebugLogger.Log($"[Refresh] Fetching IPs for {runningVms.Count} running VMs in background");
                var agentTimeout = TimeSpan.FromSeconds(3);
                int errorCount = 0;
                var ipTasks = runningVms.Select(capturedVm => Task.Run(async () =>
                {
                    try
                    {
                        var ipJson = await ProxmoxApi.RequestAsync(cluster.Host,
                            $"/api2/json/nodes/{capturedVm.Node}/qemu/{capturedVm.VmId}/agent/network-get-interfaces",
                            auth: auth, timeout: agentTimeout);

                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (ipJson == null)
                            {
                                capturedVm.IpNote = "agent error";
                                Interlocked.Increment(ref errorCount);
                            }
                            else
                            {
                                capturedVm.Ips = ParseAgentIps(ipJson);
                                UpdateColumns();
                                if (GetSelectedVms() is [var only] && only == capturedVm) ShowAddresses(only);
                            }
                        });
                    }
                    catch (Exception ex)
                    {
                        DebugLogger.Log($"[Refresh] Background IP fetch for VM {capturedVm.VmId} failed: {ex.Message}");
                        Interlocked.Increment(ref errorCount);
                        await Dispatcher.InvokeAsync(() =>
                        {
                            capturedVm.IpNote = "agent error";
                        });
                    }
                })).ToList();

                _ = Task.WhenAll(ipTasks).ContinueWith(_ =>
                {
                    Dispatcher.InvokeAsync(() =>
                    {
                        if (errorCount > 0)
                            StatusLabel.Text = $"{ClusterSummary()} · {errorCount} agent error(s)";
                    });
                });
            }
        }
        catch (Exception ex)
        {
            DebugLogger.Log($"[Refresh] CRASHED: {ex.GetType().Name}: {ex.Message}");
            StatusLabel.Text = $"Error loading VMs: {ex.Message}";
            _clusterStatus[cluster.Name] = (false, null);
            RefreshClusterList();
        }
    }

    // "1" or "enabled=1,fstrim_cloned_disks=1" in a VM config's agent option
    private static bool AgentEnabled(string value) =>
        value.StartsWith('1') || value.Split(',').Contains("enabled=1");

    // Addresses live on the guest's adapters: loopback, link-local and unspecified
    // left out, IPv4 first, each family in adapter order
    private static List<(string Adapter, string Ip)> ParseAgentIps(JsonElement? ipJson)
    {
        var found = new List<(string Adapter, string Ip)>();
        if (ipJson?.TryGetProperty("data", out var agentData) != true ||
            !agentData.TryGetProperty("result", out var ifaces) ||
            ifaces.ValueKind != JsonValueKind.Array)
            return found;

        foreach (var iface in ifaces.EnumerateArray())
        {
            var adapter = iface.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            if (!iface.TryGetProperty("ip-addresses", out var addrs) || addrs.ValueKind != JsonValueKind.Array)
                continue;
            foreach (var addr in addrs.EnumerateArray())
            {
                if (!addr.TryGetProperty("ip-address", out var ipEl) ||
                    !System.Net.IPAddress.TryParse((ipEl.GetString() ?? "").Split('%')[0], out var ip))
                    continue;
                if (System.Net.IPAddress.IsLoopback(ip) || ip.IsIPv6LinkLocal || IsIpv4LinkLocal(ip) ||
                    ip.Equals(System.Net.IPAddress.Any) || ip.Equals(System.Net.IPAddress.IPv6Any))
                    continue;
                found.Add((adapter, ip.ToString()));
            }
        }
        return found.OrderBy(a => a.Ip.Contains(':')).ToList();
    }

    private static bool IsIpv4LinkLocal(System.Net.IPAddress ip) =>
        ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork &&
        ip.GetAddressBytes() is [169, 254, ..];

    private void OnRefresh(object sender, RoutedEventArgs e) => _ = RefreshVmsAsync();

    // ── List state: counts, filters, summary ──────────────────────────────
    // Called once a cluster's VMs are in _vmItems
    private void OnVmsLoaded(HashSet<int>? keepSelected = null)
    {
        UpdateColumns();
        UpdateListState();
        StatusLabel.Text = ClusterSummary();
        if (keepSelected is { Count: > 0 })
        {
            foreach (var vm in _vmView?.OfType<VmDisplayItem>() ?? [])
                if (keepSelected.Contains(vm.VmId) && IsShown(vm))
                    VmList.SelectedItems.Add(vm);
        }
        if (VmList.SelectedItems.Count == 0)
            VmList.SelectedItem = _vmView?.OfType<VmDisplayItem>().FirstOrDefault(IsShown);
    }

    private string ClusterSummary()
    {
        var nodes = _vmItems.Select(v => v.Node).Distinct().Count();
        var parts = new List<string>
        {
            _vmItems.Count == 1 ? "1 SPICE VM" : $"{_vmItems.Count} SPICE VMs",
            nodes == 1 ? "1 node" : $"{nodes} nodes",
        };
        if (_selectedClusterIdx >= 0 && _selectedClusterIdx < _config.Clusters.Count &&
            Uri.TryCreate(_config.Clusters[_selectedClusterIdx].Host, UriKind.Absolute, out var uri))
            parts.Add(uri.Host);
        if (_offlineNodes.Count > 0)
            parts.Add(_offlineNodes.Count == 1 ? $"1 node offline ({_offlineNodes[0]})"
                : $"{_offlineNodes.Count} nodes offline ({string.Join(", ", _offlineNodes)})");
        return string.Join(" · ", parts);
    }

    private void UpdateListState()
    {
        var running = _vmItems.Count(v => v.IsRunning);
        FilterAll.Content = $"All  {_vmItems.Count}";
        FilterRunning.Content = $"Running  {running}";
        FilterStopped.Content = $"Stopped  {_vmItems.Count - running}";
        Dispatcher.BeginInvoke(FitChips, System.Windows.Threading.DispatcherPriority.Loaded);
        _vmView?.Refresh();
        var visible = _vmView?.OfType<VmDisplayItem>().Any() == true;
        var first = _vmView?.OfType<VmDisplayItem>().FirstOrDefault(IsShown);
        // Keep something selected (the top match after a search), so Enter always has a target
        if (first != null && VmList.SelectedItems.Count == 0)
            VmList.SelectedItem = first;
        EmptyText.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
        EmptyText.Text = _vmItems.Count == 0
            ? (_selectedClusterIdx < 0 ? "Add a cluster to see its VMs" : "No SPICE VMs loaded")
            : "No VMs match the filter";
    }

    private bool VmFilterPredicate(object obj)
    {
        if (obj is not VmDisplayItem vm) return false;
        if (FilterRunning.IsChecked == true && !vm.IsRunning) return false;
        if (FilterStopped.IsChecked == true && vm.IsRunning) return false;

        var q = SearchBox.Text.Trim();
        if (q.Length == 0) return true;
        return new[] { vm.Name, vm.VmId.ToString(), vm.Node, vm.Pool, vm.Notes, vm.ProxmoxNotes, vm.OsLabel }
            .Concat(vm.ShownIps.Select(a => a.Ip))
            .Any(f => f.Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    // ── Grouping and sort ──────────────────────────────────────────────────
    private void ApplySortAndGrouping()
    {
        if (_vmView is not ListCollectionView view) return;
        var grouped = _config.GroupByNode;
        // Regrouping rebuilds the rows and drops the selection; put it back after
        var keep = GetSelectedVms();
        using (view.DeferRefresh())
        {
            view.GroupDescriptions.Clear();
            if (grouped)
                view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(VmDisplayItem.Node)));
            view.CustomSort = new VmComparer(_config.VmSort, _config.VmSortDesc, grouped);
            // IPs arrive after the list and notes change in place: keep their order current
            view.IsLiveSorting = true;
            view.LiveSortingProperties.Clear();
            view.LiveSortingProperties.Add(nameof(VmDisplayItem.IpAddress));
            view.LiveSortingProperties.Add(nameof(VmDisplayItem.NotesColumn));
        }
        VmDisplayItem.ShowNode = !grouped;
        foreach (var vm in _vmItems) vm.RefreshDetail();
        SortText.Text = $"Sort: {VmComparer.Labels[_config.VmSort]} {(_config.VmSortDesc ? "▼" : "▲")}";
        Dispatcher.BeginInvoke(FitChips, System.Windows.Threading.DispatcherPriority.Loaded);
        // Every heading carries a sort mark so it reads as clickable: ↕ dim, ▲/▼ on the sorted one
        foreach (var heading in ColumnHeadings.Children.OfType<Button>())
        {
            var key = (string)heading.Tag;
            var label = key == "snaps" ? "SNAPS" : VmComparer.Labels[key].ToUpperInvariant();
            var sorted = key == _config.VmSort;
            heading.Content = $"{label}  {(sorted ? (_config.VmSortDesc ? "▼" : "▲") : "↕")}";
            heading.SetResourceReference(ForegroundProperty, sorted ? "ThemeAccent" : "ThemeSubtext0");
        }
        foreach (var vm in keep.Where(IsShown))
            if (!VmList.SelectedItems.Contains(vm)) VmList.SelectedItems.Add(vm);
        if (VmList.SelectedItem != null) VmList.ScrollIntoView(VmList.SelectedItem);
    }

    // ── Narrow windows ─────────────────────────────────────────────────────
    private const double SearchWidth = 210, MinSearchWidth = 140;

    private void OnHeaderResized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitHeader();
    }

    // The search box gives up width (down to 140), then Refresh its label, before
    // the title does; a title that still doesn't fit is trimmed with an ellipsis.
    private void FitHeader()
    {
        if (HeaderPanel.ActualWidth <= 0) return;
        ClusterTitle.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var title = ClusterTitle.DesiredSize.Width;
        RefreshLabel.Visibility = Visibility.Visible;
        HeaderTools.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var other = HeaderTools.DesiredSize.Width - SearchBorder.Width;
        var labelWidth = RefreshLabel.DesiredSize.Width + RefreshLabel.Margin.Left + RefreshLabel.Margin.Right;
        var spare = HeaderPanel.ActualWidth - other - title - 16;
        if (spare < MinSearchWidth)
        {
            RefreshLabel.Visibility = Visibility.Collapsed;
            spare += labelWidth;
        }
        SearchBorder.Width = Math.Clamp(spare, MinSearchWidth, SearchWidth);
    }

    private void OnChipRowResized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitChips();
    }

    // Filters on the left, view options on the right; the options move to a
    // second row when both don't fit
    private void FitChips()
    {
        if (ChipRow.ActualWidth <= 0) return;
        var infinite = new Size(double.PositiveInfinity, double.PositiveInfinity);
        Filters.Measure(infinite);
        ViewOptions.Measure(infinite);
        var wrap = Filters.DesiredSize.Width + ViewOptions.DesiredSize.Width + 12 > ChipRow.ActualWidth;
        DockPanel.SetDock(ViewOptions, wrap ? Dock.Bottom : Dock.Right);
        ViewOptions.HorizontalAlignment = wrap ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
        ViewOptions.Margin = new Thickness(0, wrap ? 6 : 0, 0, 0);
    }

    // ── Columns ────────────────────────────────────────────────────────────
    // Row parts besides name, address, notes and snapshots: OS badge, status,
    // button, the row's padding and room for the scrollbar
    private const double FixedRowWidth = 42 + 86 + 98 + 20 + 8 + 18;
    private const double SnapsWidth = 62, MinAddressWidth = 118, MinNameWidth = 120, MinNotesWidth = 60;

    private void OnVmListResized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) UpdateColumns();
    }

    // Too narrow for every column: notes go first, then snapshots, then the
    // address, as on Linux. A wider window shows more of each VM's addresses,
    // up to all of them. Every row shares the widths, so the columns line up.
    private void UpdateColumns()
    {
        bool notes = true, snaps = true, address = true;
        double Need() => FixedRowWidth + MinNameWidth + (snaps ? SnapsWidth : 0)
            + (address ? MinAddressWidth : 0) + (notes ? MinNotesWidth : 0);
        var width = VmList.ActualWidth;
        if (Need() > width) notes = false;
        if (Need() > width) snaps = false;
        if (Need() > width) address = false;

        Resources["NotesColumnWidth"] = notes ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
        Resources["NotesMinWidth"] = notes ? MinNotesWidth : 0.0;
        Resources["NotesVisibility"] = notes ? Visibility.Visible : Visibility.Collapsed;
        Resources["SnapsColumnWidth"] = new GridLength(snaps ? SnapsWidth : 0);
        Resources["SnapsVisibility"] = snaps ? Visibility.Visible : Visibility.Collapsed;
        Resources["AddressVisibility"] = address ? Visibility.Visible : Visibility.Collapsed;
        if (!address)
        {
            Resources["AddressColumnWidth"] = new GridLength(0);
            return;
        }

        var typeface = new Typeface((FontFamily)FindResource("Mono"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
        var pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var needed = _vmItems.Select(vm => new FormattedText(string.Join(", ", vm.AddressParts),
                System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight, typeface, 12,
                Brushes.Black, pixelsPerDip).WidthIncludingTrailingWhitespace)
            .DefaultIfEmpty(0).Max() + 26;
        var free = width - Need();
        var extra = Math.Max(0, Math.Min(needed - MinAddressWidth, free * 0.5));
        Resources["AddressColumnWidth"] = new GridLength(MinAddressWidth + extra);
    }

    // Inspector: each adapter's name, dimmed, over its addresses
    private void ShowAddresses(VmDisplayItem vm)
    {
        DetailAddresses.Children.Clear();
        TextBlock Line(string text, bool address)
        {
            var tb = new TextBlock { Text = text, FontSize = address ? 12 : 11 };
            if (address) tb.FontFamily = (FontFamily)FindResource("Mono");
            tb.SetResourceReference(TextBlock.ForegroundProperty, address ? "ThemeText" : "ThemeSubtext0");
            return tb;
        }
        var groups = vm.ShownIps.GroupBy(a => a.Adapter.Length > 0 ? a.Adapter : "Adapter").ToList();
        if (groups.Count == 0)
        {
            var reason = Line(vm.AddressParts[0], false);
            reason.FontSize = 12;
            reason.SetResourceReference(TextBlock.ForegroundProperty, "ThemeText");
            DetailAddresses.Children.Add(reason);
        }
        foreach (var (group, i) in groups.Select((g, i) => (g, i)))
        {
            var name = Line(group.Key, false);
            name.Margin = new Thickness(0, i > 0 ? 6 : 0, 0, 1);
            DetailAddresses.Children.Add(name);
            foreach (var a in group) DetailAddresses.Children.Add(Line(a.Ip, true));
        }
    }

    // A VM inside a folded node is off screen, so keys shouldn't act on it
    private bool IsShown(VmDisplayItem vm) => !_config.GroupByNode || !_collapsedNodes.Contains(vm.Node);

    // Regrouping rebuilds the headings: restore each one's folded state
    private void OnNodeHeaderLoaded(object sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { DataContext: CollectionViewGroup group } head)
            head.IsChecked = !_collapsedNodes.Contains(group.Name?.ToString() ?? "");
    }

    private void OnNodeHeaderToggled(object sender, RoutedEventArgs e)
    {
        if (sender is not ToggleButton { DataContext: CollectionViewGroup group } head) return;
        var node = group.Name?.ToString() ?? "";
        if (head.IsChecked == true)
        {
            _collapsedNodes.Remove(node);
            return;
        }
        if (!_collapsedNodes.Add(node)) return;
        foreach (var vm in VmList.SelectedItems.OfType<VmDisplayItem>().Where(v => v.Node == node).ToList())
            VmList.SelectedItems.Remove(vm);
        if (VmList.SelectedItems.Count == 0 &&
            _vmView?.OfType<VmDisplayItem>().FirstOrDefault(IsShown) is { } first)
            VmList.SelectedItem = first;
    }

    private void OnGroupToggle(object sender, RoutedEventArgs e)
    {
        _config.GroupByNode = GroupToggle.IsChecked == true;
        SaveConfig();
        ApplySortAndGrouping();
    }

    private void OnHeadingClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key }) SortBy(key);
    }

    private void OnSortMenu(object sender, RoutedEventArgs e)
    {
        // Picking the current key again reverses the order, like a column heading
        var entries = VmComparer.Labels.Select(kv => (MenuEntry?)new MenuEntry(
            kv.Key == _config.VmSort ? $"✓  {kv.Value}  {(_config.VmSortDesc ? "▼" : "▲")}" : $"     {kv.Value}",
            () => SortBy(kv.Key)));
        ShowMenu(SortBtn, PlacementMode.Bottom, entries);
    }

    private void SortBy(string key)
    {
        if (key == _config.VmSort)
            _config.VmSortDesc = !_config.VmSortDesc;
        else
            (_config.VmSort, _config.VmSortDesc) = (key, false);
        SaveConfig();
        ApplySortAndGrouping();
    }

    private void OnFilterChanged(object sender, RoutedEventArgs e)
    {
        if (IsLoaded) UpdateListState();
    }

    private void OnSearchChanged(object sender, TextChangedEventArgs e)
    {
        UpdateSearchHint();
        UpdateListState();
    }

    private void OnSearchFocus(object sender, KeyboardFocusChangedEventArgs e) => UpdateSearchHint();

    private void UpdateSearchHint()
    {
        var empty = SearchBox.Text.Length == 0;
        SearchHint.Visibility = empty && !SearchBox.IsKeyboardFocused ? Visibility.Visible : Visibility.Collapsed;
        SearchKey.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
    }

    // ── Keyboard ───────────────────────────────────────────────────────────
    private void OnWindowKeyDown(object sender, KeyEventArgs e)
    {
        var mods = Keyboard.Modifiers;
        if (e.Key == Key.F5)
        {
            _ = RefreshVmsAsync();
            e.Handled = true;
            return;
        }

        if (Keyboard.FocusedElement is TextBox box)
        {
            if (box == SearchBox && e.Key is Key.Escape or Key.Enter or Key.Down)
            {
                if (e.Key == Key.Escape) SearchBox.Clear();
                FocusList();
                e.Handled = true;
            }
            return;
        }

        switch (e.Key)
        {
            case Key.Oem2 or Key.Divide when mods == ModifierKeys.None:
                SearchBox.Focus();
                break;
            case Key.Enter when mods == ModifierKeys.None:
                _ = LaunchAsync(GetSelectedVms());
                break;
            case Key.S when mods == ModifierKeys.None:
                OnStartVm(this, e);
                break;
            case Key.S when mods == ModifierKeys.Shift:
                OnShutdownVm(this, e);
                break;
            case Key.R when mods == ModifierKeys.None:
                OnRebootVm(this, e);
                break;
            case Key.P when mods == ModifierKeys.None:
                OnSnapshots(this, e);
                break;
            case Key.OemPeriod when mods == ModifierKeys.Control:
                OnForceStopVm(this, e);
                break;
            case Key.A when mods == ModifierKeys.Control:
                // Only what's on screen, not the VMs inside folded nodes
                VmList.SelectedItems.Clear();
                foreach (var vm in _vmView?.OfType<VmDisplayItem>().Where(IsShown) ?? [])
                    VmList.SelectedItems.Add(vm);
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    private void FocusList()
    {
        if (VmList.SelectedItem == null)
            VmList.SelectedItem = _vmView?.OfType<VmDisplayItem>().FirstOrDefault(IsShown);
        if (VmList.SelectedItem != null &&
            VmList.ItemContainerGenerator.ContainerFromItem(VmList.SelectedItem) is ListBoxItem item)
            item.Focus();
        else
            VmList.Focus();
    }

    // ── Selection and inspector ────────────────────────────────────────────
    private List<VmDisplayItem> GetSelectedVms()
    {
        var selected = VmList.SelectedItems.OfType<VmDisplayItem>().ToHashSet();
        // In list order, not click order
        return (_vmView?.OfType<VmDisplayItem>() ?? _vmItems).Where(selected.Contains).ToList();
    }

    private void OnVmSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateInspector();

    private void UpdateInspector()
    {
        // Save an edit in progress to the VM it was typed for, before the panel moves on
        CommitNote();
        var vms = GetSelectedVms();
        InspectorEmpty.Visibility = vms.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        InspectorPanel.Visibility = vms.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (vms.Count == 0) return;

        var running = vms.Count(v => v.IsRunning);
        var single = vms.Count == 1 ? vms[0] : null;
        InspectorDetails.Visibility = single != null ? Visibility.Visible : Visibility.Collapsed;
        SnapshotsBtn.IsEnabled = single != null;
        RollbackBtn.IsEnabled = single is { SnapCount: > 0 };
        OpenConsoleBtn.IsEnabled = running > 0;

        if (single != null)
            ShowSingleVm(single);
        else
            ShowVmSelection(vms.Count, running);
    }

    // The inspector for one selected VM: its details, notes and console choices
    private void ShowSingleVm(VmDisplayItem single)
    {
        InspectorCaption.Text = "Selected";
        InspectorName.Text = single.Name;
        InspectorOs.Text = single.OsLabel;
        InspectorSep.Text = " · ";
        InspectorState.Text = single.StatusText;
        // A resource reference, so it follows theme changes
        InspectorState.SetResourceReference(TextElement.ForegroundProperty, single.IsRunning ? "ThemeGreen" : "ThemeOverlay1");
        OpenConsoleText.Text = "Open SPICE console";
        DetailId.Text = single.VmId.ToString();
        ShowAddresses(single);
        var pveNotes = string.Join("\n", single.ProxmoxNoteLines.Take(4));
        DetailPveNotes.Text = pveNotes;
        DetailPveNotes.Visibility = DetailPveNotesLabel.Visibility =
            pveNotes.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        DetailNode.Text = single.Node;
        DetailPool.Text = single.PoolOrDash;
        NotesBox.Text = single.Notes;
        NotesBox.Tag = single;
        ShowConsoleChoices(single.VmId);
    }

    // The inspector for several selected VMs: counts only, no details
    private void ShowVmSelection(int count, int running)
    {
        InspectorCaption.Text = "Selection";
        InspectorName.Text = $"{count} VMs";
        InspectorOs.Text = $"{running} running";
        InspectorSep.Text = " · ";
        InspectorState.Text = $"{count - running} stopped";
        InspectorState.SetResourceReference(TextElement.ForegroundProperty, "ThemeSubtext0");
        OpenConsoleText.Text = running == 1 ? "Open 1 console" : $"Open {running} consoles";
        NotesBox.Tag = null;
    }

    private void OnVmDoubleClick(object sender, MouseButtonEventArgs e)
    {
        // Only a double-click on a row itself, not on its buttons or the empty space below
        if (e.OriginalSource is not DependencyObject src ||
            ItemsControl.ContainerFromElement(VmList, src) is not ListBoxItem { DataContext: VmDisplayItem vm } ||
            FindParent<ButtonBase>(src) != null)
            return;
        _ = LaunchAsync([vm]);
    }

    private static T? FindParent<T>(DependencyObject child) where T : DependencyObject
    {
        for (var node = child; node != null; node = VisualTreeHelper.GetParent(node))
            if (node is T t) return t;
        return null;
    }

    private void OnRowConnect(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not VmDisplayItem vm) return;
        VmList.SelectedItem = vm;
        _ = LaunchAsync([vm]);
    }

    private void OnRowStart(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.DataContext is not VmDisplayItem vm) return;
        VmList.SelectedItem = vm;
        _ = VmActionAsync([vm], "start", null);
    }

    // ── VM Actions ─────────────────────────────────────────────────────────
    // confirmMsg null: act without asking (starting a VM loses nothing)
    private async Task VmActionAsync(List<VmDisplayItem> vms, string action, string? confirmMsg)
    {
        if (vms.Count == 0)
        {
            MessageBox.Show("Select one or more VMs first.", "No Selection",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (confirmMsg != null && MessageBox.Show(confirmMsg, "Confirm", MessageBoxButton.YesNo,
            MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        // Start acts on stopped VMs, the others on running ones
        var valid = vms.Where(v => action == "start" ? !v.IsRunning : v.IsRunning).ToList();
        if (valid.Count == 0)
        {
            MessageBox.Show("All selected VMs are already in the target state.", "No Action",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_selectedClusterIdx < 0) return;
        var cluster = _config.Clusters[_selectedClusterIdx];
        var auth = await GetAuthAsync(cluster);
        if (auth == null) return;

        var errors = new List<string>();
        var started = new List<(VmDisplayItem Vm, JsonElement? Task)>();
        foreach (var vm in valid)
        {
            var endpoint = $"/api2/json/nodes/{vm.Node}/qemu/{vm.VmId}/status/{action}";
            var result = await ProxmoxApi.RequestAsync(cluster.Host, endpoint, "POST", auth);
            if (result == null)
                errors.Add($"{vm.Name}: the request failed (see the debug log)");
            else
                started.Add((vm, result));
        }

        // Refresh once Proxmox has finished, not after a guess
        StatusLabel.Text = $"{action} sent to {Names(valid)}. Waiting for Proxmox...";
        var outcomes = await Task.WhenAll(started.Select(async s =>
            (s.Vm, Error: await ProxmoxApi.WaitForTaskAsync(cluster.Host, auth, s.Task))));
        errors.AddRange(outcomes.Where(o => o.Error != null).Select(o => $"{o.Vm.Name}: {o.Error}"));
        await RefreshVmsAsync();
        if (errors.Count > 0)
        {
            StatusLabel.Text = "Some actions failed";
            MessageBox.Show(string.Join("\n", errors), "Errors", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private static string Names(List<VmDisplayItem> vms) =>
        vms.Count == 1 ? vms[0].Name : $"{vms.Count} VMs";

    private void OnStartVm(object sender, RoutedEventArgs e)
        => _ = VmActionAsync(GetSelectedVms(), "start", null);

    private void OnShutdownVm(object sender, RoutedEventArgs e)
    {
        var vms = GetSelectedVms();
        _ = VmActionAsync(vms, "shutdown", $"Send ACPI shutdown to {Names(vms)}?");
    }

    private void OnRebootVm(object sender, RoutedEventArgs e)
    {
        var vms = GetSelectedVms();
        _ = VmActionAsync(vms, "reboot", $"Reboot {Names(vms)}?");
    }

    private void OnForceStopVm(object sender, RoutedEventArgs e)
    {
        var vms = GetSelectedVms();
        _ = VmActionAsync(vms, "stop", $"Force stop {Names(vms)}?\nUnsaved data will be lost.");
    }

    // ── SPICE Launch ───────────────────────────────────────────────────────
    private void OnLaunchSpice(object sender, RoutedEventArgs e) => _ = LaunchAsync(GetSelectedVms());

    private async Task LaunchAsync(List<VmDisplayItem> vms)
    {
        if (vms.Count == 0)
        {
            MessageBox.Show("Select a VM to launch.", "No Selection",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var running = vms.Where(v => v.IsRunning).ToList();
        if (running.Count == 0)
        {
            StatusLabel.Text = vms.Count == 1
                ? $"{vms[0].Name} is not running. Start it first (S)."
                : "None of the selected VMs are running.";
            return;
        }

        var viewer = ViewerService.FindRemoteViewer();
        if (viewer == null)
        {
            MessageBox.Show("remote-viewer.exe not found.\nInstall virt-viewer from spice-space.org.",
                "Missing Dependency", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (_selectedClusterIdx < 0) return;
        var cluster = _config.Clusters[_selectedClusterIdx];
        var auth = await GetAuthAsync(cluster);
        if (auth == null) return;

        foreach (var vm in running)
            await LaunchOneAsync(cluster, auth, vm, viewer);
    }

    // Open one VM's console. check: test the console address first, and explain (with a way
    // out) when this PC can't reach it, instead of remote-viewer's bare "Unable to connect to
    // the graphic server". Same flow as _launch_one in the Linux app.
    private async Task LaunchOneAsync(ClusterConfig cluster, AuthInfo auth, VmDisplayItem vm, string viewer,
        bool check = true)
    {
        if (await RequestSpiceDataAsync(cluster, auth, vm) is not JsonElement data)
            return;

        var proxy = data.TryGetProperty("proxy", out var p) && p.ValueKind == JsonValueKind.String
            ? p.GetString() ?? "" : "";
        if (check && !await ConsoleReachableAsync(cluster, auth, vm, viewer, proxy))
            return;
        if (!check)
            DebugLogger.Log($"[SPICE] Console address {(proxy.Length > 0 ? proxy : "(none)")}: not checked");

        await PrepareConsoleDisplayAsync(cluster, auth, vm);
        var vvPath = ViewerService.WriteVvFile(VvContent(data, VmFullscreen(vm.VmId, $"{cluster.Name}:{vm.VmId}")));

        ViewerService.LaunchSpice(viewer, vvPath);
        StatusLabel.Text = $"Launched SPICE session for {vm.Name}";
    }

    // Proxmox's spiceproxy answer for one VM (the connection details), or null after saying why not
    private async Task<JsonElement?> RequestSpiceDataAsync(ClusterConfig cluster, AuthInfo auth, VmDisplayItem vm)
    {
        StatusLabel.Text = $"Requesting SPICE proxy for {vm.Name}...";
        DebugLogger.Log($"[SPICE] Launching VM {vm.VmId} ({vm.Name}) on {cluster.Name}, " +
            $"console via {(cluster.ConsoleViaProxmox ? "proxmox" : "host")}");

        var proxyJson = await ProxmoxApi.RequestAsync(
            cluster.Host,
            $"/api2/json/nodes/{vm.Node}/qemu/{vm.VmId}/spiceproxy",
            "POST", auth, ConsoleCheck.RequestBody(cluster));

        if (proxyJson?.TryGetProperty("data", out var data) != true || data.ValueKind != JsonValueKind.Object)
        {
            StatusLabel.Text = $"Failed to get SPICE proxy for VM {vm.VmId}";
            return null;
        }
        return data;
    }

    // Test the console address; when this PC can't reach it, hand over to the explain-and-choose
    // flow (which may launch again itself) and return false
    private async Task<bool> ConsoleReachableAsync(ClusterConfig cluster, AuthInfo auth, VmDisplayItem vm,
        string viewer, string proxy)
    {
        StatusLabel.Text = $"Checking the console address for {vm.Name}...";
        var problem = await ConsoleCheck.ProblemAsync(proxy);
        DebugLogger.Log($"[SPICE] Console address {(proxy.Length > 0 ? proxy : "(none)")}: {problem ?? "reachable"}");
        if (problem == null)
            return true;
        await ConsoleUnreachableAsync(cluster, auth, vm, viewer, proxy, problem);
        return false;
    }

    // The console address failed its check: explain, then switch, try anyway or stop
    private async Task ConsoleUnreachableAsync(ClusterConfig cluster, AuthInfo auth, VmDisplayItem vm, string viewer,
        string proxy, string problem)
    {
        StatusLabel.Text = $"Can't reach the console address for {vm.Name}";
        var dlg = new Dialogs.ConsoleUnreachableDialog(cluster, proxy, problem) { Owner = this };
        dlg.ShowDialog();
        switch (dlg.Choice)
        {
            case Dialogs.ConsoleChoice.Switch:
                cluster.ConsoleAddress = cluster.ConsoleViaProxmox ? "host" : "proxmox";
                SaveConfig();
                DebugLogger.Log($"[SPICE] {cluster.Name}: console via {cluster.ConsoleAddress} (chosen after a failed check)");
                await LaunchOneAsync(cluster, auth, vm, viewer);
                break;
            case Dialogs.ConsoleChoice.Anyway:
                await LaunchOneAsync(cluster, auth, vm, viewer, check: false);
                break;
            default:
                StatusLabel.Text = "Console not opened";
                break;
        }
    }

    // A remote-viewer connection file from Proxmox's spiceproxy answer
    private static string VvContent(JsonElement data, bool fullscreen)
    {
        var vv = new System.Text.StringBuilder("[virt-viewer]\n");
        foreach (var prop in data.EnumerateObject())
        {
            var value = prop.Value.ValueKind == JsonValueKind.Number
                ? prop.Value.GetRawText()
                : prop.Value.GetString() ?? "";
            vv.Append($"{prop.Name.Replace("_", "-")}={value}\n");
        }
        vv.Append("delete-this-file=1\n");
        if (fullscreen)
            vv.Append("fullscreen=1\n");
        return vv.ToString();
    }

    // ── Snapshots ──────────────────────────────────────────────────────────
    private async void OnSnapshots(object sender, RoutedEventArgs e)
    {
        var vms = GetSelectedVms();
        if (vms.Count != 1)
        {
            MessageBox.Show("Select exactly one VM.", "Snapshots",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (_selectedClusterIdx < 0) return;
        var cluster = _config.Clusters[_selectedClusterIdx];
        var auth = await GetAuthAsync(cluster);
        if (auth == null) return;

        var dlg = new Dialogs.SnapshotDialog(vms[0], cluster, auth) { Owner = this };
        dlg.ShowDialog();
        _ = RefreshVmsAsync();
    }

    private async void OnQuickRollback(object sender, RoutedEventArgs e)
    {
        var vms = GetSelectedVms();
        if (vms.Count != 1)
        {
            MessageBox.Show("Select exactly one VM.", "Quick Rollback",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (_selectedClusterIdx < 0) return;
        var cluster = _config.Clusters[_selectedClusterIdx];
        var auth = await GetAuthAsync(cluster);
        if (auth == null) return;

        var vm = vms[0];
        var snapJson = await ProxmoxApi.RequestAsync(
            cluster.Host,
            $"/api2/json/nodes/{vm.Node}/qemu/{vm.VmId}/snapshot",
            auth: auth);

        if (snapJson?.TryGetProperty("data", out var snapData) != true)
        {
            MessageBox.Show("Failed to load snapshots.", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
            return;
        }

        var latest = snapData.EnumerateArray()
            .Where(s => s.TryGetProperty("name", out var n) && n.GetString() != "current")
            .OrderByDescending(s => s.TryGetProperty("snaptime", out var t) ? t.GetInt64() : 0)
            .FirstOrDefault();

        if (latest.ValueKind == JsonValueKind.Undefined)
        {
            MessageBox.Show("No snapshots found.", "Quick Rollback",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var snapName = latest.GetProperty("name").GetString()!;
        if (MessageBox.Show($"Rollback VM {vm.VmId} to '{snapName}'?\nCurrent state will be lost.",
            "Confirm Rollback", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;

        StatusLabel.Text = $"Rolling back to '{snapName}'...";
        var result = await ProxmoxApi.RequestAsync(
            cluster.Host,
            $"/api2/json/nodes/{vm.Node}/qemu/{vm.VmId}/snapshot/{Uri.EscapeDataString(snapName)}/rollback",
            "POST", auth);
        var error = result == null ? "the request failed (see the debug log)"
            : await ProxmoxApi.WaitForTaskAsync(cluster.Host, auth, result);

        await RefreshVmsAsync();
        StatusLabel.Text = error == null ? $"Rolled back to '{snapName}'" : "Rollback failed";
        if (error != null)
            MessageBox.Show(error, "Rollback Failed", MessageBoxButton.OK, MessageBoxImage.Error);
    }

    // ── Settings menu ──────────────────────────────────────────────────────
    private void OnOpenSettings(object sender, RoutedEventArgs e)
    {
        var hasCluster = _selectedClusterIdx >= 0 && _selectedClusterIdx < _config.Clusters.Count;
        var clusterName = hasCluster ? _config.Clusters[_selectedClusterIdx].Name : "cluster";
        ShowMenu(SettingsBtn, PlacementMode.Top,
        [
            new($"Edit {clusterName}…", EditCluster, hasCluster),
            new($"Remove {clusterName}…", RemoveCluster, hasCluster),
            null,
            new("Console display…", OpenConsoleDisplay),
            null,
            new("Import clusters…", ImportConfig),
            new("Export clusters…", ExportConfig),
            null,
            new(DebugLogger.Enabled ? "Debug log: on" : "Debug log: off", ToggleDebugLog),
            new("Open debug log", OpenLogFile, DebugLogger.Enabled),
            new("Open log folder", OpenLogFolder),
            new("Clear debug log", ClearLogFile, DebugLogger.HasLog),
            new("Check prerequisites", CheckPrereqs),
            new("Create Start Menu shortcut", CreateShortcut),
        ]);
    }

    private const string RepoUrl = "https://github.com/darthrater78/proxmoxspicemanager";

    private void OnOpenGitHub(object sender, RoutedEventArgs e) => OpenUrl(RepoUrl);

    private void OnOpenReleaseNotes(object sender, RoutedEventArgs e) =>
        OpenUrl($"{RepoUrl}/releases/tag/v{AppVersion}");

    private record MenuEntry(string Label, Action Run, bool Enabled = true);

    // A themed popup menu of flat buttons; null entries are separators
    private void ShowMenu(UIElement target, PlacementMode placement, IEnumerable<MenuEntry?> entries)
    {
        var popup = new Popup
        {
            PlacementTarget = target,
            Placement = placement,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
        };
        var panel = new StackPanel { MinWidth = 220 };
        foreach (var entry in entries)
        {
            if (entry == null)
            {
                panel.Children.Add(new Border
                {
                    Height = 1,
                    Margin = new Thickness(4, 5, 4, 5),
                    Background = (Brush)FindResource("ThemeSurface1"),
                });
                continue;
            }
            var button = new Button
            {
                Style = (Style)FindResource("NavButton"),
                Content = new TextBlock { Text = entry.Label },
                IsEnabled = entry.Enabled,
            };
            button.Click += (_, _) =>
            {
                popup.IsOpen = false;
                entry.Run();
            };
            panel.Children.Add(button);
        }
        popup.Child = new Border
        {
            Style = (Style)FindResource("PopupCard"),
            Padding = new Thickness(6),
            Child = panel,
        };
        popup.IsOpen = true;
    }

    private static void OpenUrl(string url)
        => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });

    // ── Import / Export ────────────────────────────────────────────────────
    private void ImportConfig()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON files|*.json",
            Title = "Import Cluster Configuration",
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var json = File.ReadAllText(dlg.FileName);
            var imported = JsonSerializer.Deserialize<AppConfig>(json);
            if (imported?.Clusters == null || imported.Clusters.Count == 0)
            {
                MessageBox.Show("No clusters found in file.", "Import",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var existingNames = _config.Clusters.Select(c => c.Name).ToHashSet();
            var needSecret = new List<string>();
            foreach (var cluster in imported.Clusters)
            {
                if (existingNames.Contains(cluster.Name))
                    cluster.Name += " (Imported)";
                // Encrypt the secret with DPAPI here; the plaintext never reaches connections.json
                var secret = ConfigService.ImportedSecret(cluster);
                cluster.TokenSecret = null;
                cluster.TokenSecretEnc = null;
                if (secret != null)
                    ConfigService.SaveSecret(cluster, secret);
                else if (cluster.AuthMethod == "token")
                    needSecret.Add(cluster.Name);
                _config.Clusters.Add(cluster);
            }

            SaveConfig();
            RefreshClusterList();
            StatusLabel.Text = $"Imported {imported.Clusters.Count} cluster(s)";
            if (needSecret.Count > 0)
                MessageBox.Show("The file has no usable token secret for:\n\n" + string.Join("\n", needSecret) +
                    "\n\nEdit each of them and enter the secret again.", "Import",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Import failed: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void ExportConfig()
    {
        if (_config.Clusters.Count == 0)
        {
            MessageBox.Show("No clusters to export.", "Export",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            "Warning: exported file will contain plaintext secrets.\nContinue?",
            "Export", MessageBoxButton.YesNo, MessageBoxImage.Warning);
        if (result != MessageBoxResult.Yes) return;

        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON files|*.json",
            FileName = "proxmox-spice-export.json",
            Title = "Export Cluster Configuration",
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            // The format both apps read: the secret in plaintext as token_secret, no DPAPI blob
            var export = new AppConfig { Version = AppVersion, Clusters = [] };
            foreach (var cluster in _config.Clusters)
            {
                var copy = JsonSerializer.Deserialize<ClusterConfig>(
                    JsonSerializer.Serialize(cluster))!;
                copy.TokenSecretEnc = null;
                copy.TokenSecret = ConfigService.GetSecret(cluster);
                export.Clusters.Add(copy);
            }

            var json = JsonSerializer.Serialize(export, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(dlg.FileName, json);
            StatusLabel.Text = "Configuration exported";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Export failed: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    // ── Debug Logging ─────────────────────────────────────────────────────
    private void OnIpv6Toggle(object sender, RoutedEventArgs e) => ToggleIpv6();

    private void ToggleIpv6()
    {
        _config.ShowIpv6 = !_config.ShowIpv6;
        Ipv6Toggle.IsChecked = _config.ShowIpv6;
        VmDisplayItem.ShowIpv6 = _config.ShowIpv6;
        SaveConfig();
        foreach (var vm in _vmItems) vm.RefreshAddress();
        UpdateColumns();
        UpdateListState();
        ApplySortAndGrouping();
        UpdateInspector();
    }

    private void ToggleDebugLog()
    {
        bool newState = !DebugLogger.Enabled;
        DebugLogger.SetEnabled(newState);
        StatusLabel.Text = newState
            ? $"Debug logging enabled — {DebugLogger.LogFilePath}"
            : "Debug logging disabled";
    }

    // Explorer opens the folder, with the log selected when there is one
    private void OpenLogFolder()
    {
        var path = DebugLogger.LogFilePath;
        var folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        var explorer = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        explorer.ArgumentList.Add(File.Exists(path) ? $"/select,{path}" : folder);
        Process.Start(explorer);
    }

    private void ClearLogFile()
    {
        try
        {
            DebugLogger.Clear();
            StatusLabel.Text = "Debug log cleared";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            StatusLabel.Text = $"Couldn't clear the debug log: {ex.Message}";
        }
    }

    private void OpenLogFile()
    {
        var path = DebugLogger.LogFilePath;
        if (File.Exists(path))
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        else
            MessageBox.Show("No log file found yet. Trigger a refresh to generate log entries.",
                "No Log", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private void CheckPrereqs()
    {
        var viewer = ViewerService.FindRemoteViewer();
        if (viewer != null)
            MessageBox.Show("All prerequisites are installed.", "All Good",
                MessageBoxButton.OK, MessageBoxImage.Information);
        else
            MessageBox.Show("remote-viewer.exe not found.\nDownload virt-viewer from spice-space.org.",
                "Missing Dependency", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    // ── Notes ──────────────────────────────────────────────────────────────
    private string VmNoteKey(int vmid)
    {
        if (_selectedClusterIdx >= 0 && _selectedClusterIdx < _config.Clusters.Count)
            return $"{_config.Clusters[_selectedClusterIdx].Name}:{vmid}";
        return vmid.ToString();
    }

    private string? LookupVmNote(int vmid)
    {
        _config.VmNotes ??= new Dictionary<string, string>();
        var compositeKey = VmNoteKey(vmid);
        if (_config.VmNotes.TryGetValue(compositeKey, out var note))
            return note;
        // Backward compat: fall back to plain vmid key
        if (_config.VmNotes.TryGetValue(vmid.ToString(), out var legacyNote))
            return legacyNote;
        return null;
    }

    private void SaveVmNote(VmDisplayItem vm)
    {
        _config.VmNotes ??= new Dictionary<string, string>();
        var key = VmNoteKey(vm.VmId);
        // Remove legacy plain-vmid key if present
        _config.VmNotes.Remove(vm.VmId.ToString());
        if (string.IsNullOrWhiteSpace(vm.Notes))
            _config.VmNotes.Remove(key);
        else
            _config.VmNotes[key] = vm.Notes;

        if (!string.IsNullOrWhiteSpace(vm.Notes))
        {
            _config.NoteOptions ??= [];
            if (!_config.NoteOptions.Contains(vm.Notes))
                _config.NoteOptions.Add(vm.Notes);
        }

        SaveConfig();
    }

    private void OnNotesBoxCommit(object sender, KeyboardFocusChangedEventArgs e) => CommitNote();

    private void OnNotesBoxKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            CommitNote();
            FocusList();
            e.Handled = true;
        }
        else if (e.Key == Key.Escape)
        {
            if (NotesBox.Tag is VmDisplayItem vm) NotesBox.Text = vm.Notes;
            FocusList();
            e.Handled = true;
        }
    }

    private void CommitNote()
    {
        if (NotesBox.Tag is not VmDisplayItem vm) return;
        var text = NotesBox.Text.Trim();
        if (vm.Notes == text) return;
        vm.Notes = text;
        SaveVmNote(vm);
    }

    // ── Console display ────────────────────────────────────────────────────
    private List<MonitorInfo>? _monitors;

    private List<MonitorInfo> Monitors(bool refresh = false)
    {
        if (refresh || _monitors == null)
            _monitors = ConsoleDisplay.ListMonitors();
        return _monitors;
    }

    private string MonitorName(int number) =>
        number == 0 ? "Automatic" : ConsoleDisplay.MonitorLabel(number, Monitors());

    // This VM's own full-screen monitor (0 = Automatic), or null to use the app's
    // key: the VM's "cluster:vmid", when it is not the selected cluster's (a launch in progress)
    private int? VmMonitor(int vmid, string? key = null) =>
        _config.VmMonitors != null && _config.VmMonitors.TryGetValue(key ?? VmNoteKey(vmid), out var n) && n >= 0 ? n : null;

    private string MonitorChoiceText(int vmid)
    {
        if (VmMonitor(vmid) is int own)
            return MonitorName(own);
        return _config.ConsoleMonitor > 0 ? $"App default ({MonitorName(_config.ConsoleMonitor)})" : "App default";
    }

    private void OnMonitorMenu(object sender, RoutedEventArgs e)
    {
        if (NotesBox.Tag is not VmDisplayItem vm) return;
        var monitors = Monitors(refresh: true);
        var app = _config.ConsoleMonitor;
        var entries = new List<MenuEntry?>
        {
            new(app > 0 ? $"App default ({MonitorName(app)})" : "App default", () => SetVmMonitor(vm, null)),
            new("Automatic", () => SetVmMonitor(vm, 0)),
            null,
        };
        for (var n = 1; n <= (monitors.Count > 0 ? monitors.Count : 4); n++)
        {
            var number = n;
            entries.Add(new(ConsoleDisplay.MonitorLabel(n, monitors), () => SetVmMonitor(vm, number)));
        }
        ShowMenu(MonitorBtn, PlacementMode.Bottom, entries);
    }

    private void SetVmMonitor(VmDisplayItem vm, int? number)
    {
        _config.VmMonitors ??= [];
        if (number is int n)
            _config.VmMonitors[VmNoteKey(vm.VmId)] = n;
        else
            _config.VmMonitors.Remove(VmNoteKey(vm.VmId));
        SaveConfig();
        ShowConsoleChoices(vm.VmId);
        if ((number ?? _config.ConsoleMonitor) is > 0 and var shown)
            MonitorOutline.Show(shown, Monitors());
    }

    private void OpenConsoleDisplay()
    {
        var dlg = new Dialogs.ConsoleDisplayDialog(_config.ConsoleMonitor, _config.ConsoleFullscreen, Monitors(refresh: true))
            { Owner = this };
        if (dlg.ShowDialog() != true) return;
        _config.ConsoleMonitor = dlg.Monitor;
        _config.ConsoleFullscreen = dlg.Fullscreen;
        SaveConfig();
        if (NotesBox.Tag is VmDisplayItem vm)
            ShowConsoleChoices(vm.VmId);
    }

    // This VM's full screen: its own choice, else the app's (Settings → Console display)
    private bool VmFullscreen(int vmid, string? key = null) =>
        _config.VmFullscreen != null && _config.VmFullscreen.TryGetValue(key ?? VmNoteKey(vmid), out var on)
            ? on : _config.ConsoleFullscreen;

    // The inspector's full-screen box: kept for this VM only while it differs from the app's
    private void OnInspectorFullscreen(object sender, RoutedEventArgs e)
    {
        if (NotesBox.Tag is not VmDisplayItem vm)
            return;
        var on = FullscreenBox.IsChecked == true;
        _config.VmFullscreen ??= [];
        if (on == _config.ConsoleFullscreen)
            _config.VmFullscreen.Remove(VmNoteKey(vm.VmId));
        else
            _config.VmFullscreen[VmNoteKey(vm.VmId)] = on;
        SaveConfig();
    }

    // The inspector's console rows: monitor, full screen, and the display memory for the
    // monitor this VM opens on (its own choice, else the app's, else the main one)
    private void ShowConsoleChoices(int vmid)
    {
        MonitorText.Text = MonitorChoiceText(vmid);
        FullscreenBox.IsChecked = VmFullscreen(vmid);
        var monitors = Monitors();
        if (monitors.Count == 0)
        {
            MemoryHint.Visibility = Visibility.Collapsed;
            return;
        }
        var number = VmMonitor(vmid) ?? _config.ConsoleMonitor;
        var m = monitors[number >= 1 && number <= monitors.Count ? number - 1 : 0];
        MemoryHint.Text = $"Display memory for {m.Width}×{m.Height}: {ConsoleDisplay.DisplayMemoryMb(m.Width, m.Height)} MB " +
            "(Proxmox → Hardware → Display)";
        MemoryHint.Visibility = Visibility.Visible;
    }

    // Just before the viewer starts: put the monitor choice where remote-viewer reads it
    private async Task PrepareConsoleDisplayAsync(ClusterConfig cluster, AuthInfo auth, VmDisplayItem vm)
    {
        var key = $"{cluster.Name}:{vm.VmId}";
        var appMonitor = _config.ConsoleMonitor;
        var monitor = VmMonitor(vm.VmId, key) ?? appMonitor;
        string? uuid = null;
        if (monitor > 0)
        {
            var conf = await ProxmoxApi.RequestAsync(cluster.Host, $"/api2/json/nodes/{vm.Node}/qemu/{vm.VmId}/config",
                "GET", auth);
            if (conf?.TryGetProperty("data", out var data) == true)
                uuid = ConsoleDisplay.VmUuid(data);
        }
        try
        {
            ConsoleDisplay.Apply(appMonitor, monitor, uuid);
            if (monitor > 0 && VmFullscreen(vm.VmId, key))
                MonitorOutline.Show(monitor, Monitors(refresh: true));
            DebugLogger.Log($"[SPICE] Monitor: app {(appMonitor > 0 ? appMonitor : "automatic")}, this VM " +
                $"{(monitor > 0 ? monitor : "automatic")}, uuid {uuid ?? "unknown"}");
            if (DebugLogger.Enabled)
            {
                var found = Monitors(refresh: true).Select((m, i) =>
                    $"{i + 1}={m.Device} {m.Width}x{m.Height}{(m.Primary ? " main" : "")}");
                DebugLogger.Log($"[SPICE] Monitors found: {string.Join(", ", found)}");
                DebugLogger.Log($"[SPICE] {ConsoleDisplay.SettingsPath}: " +
                    (File.Exists(ConsoleDisplay.SettingsPath)
                        ? string.Join(" | ", File.ReadAllLines(ConsoleDisplay.SettingsPath).Where(l => l.Trim().Length > 0))
                        : "missing"));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            DebugLogger.Log($"[SPICE] Couldn't write remote-viewer's settings: {ex.Message}");
        }
    }

    private void OnNotesMenu(object sender, RoutedEventArgs e)
    {
        var entries = new List<MenuEntry?>();
        foreach (var option in _config.NoteOptions ?? [])
            entries.Add(new(option, () => SetNote(option)));
        if (entries.Count > 0) entries.Add(null);
        entries.Add(new("Clear note", () => SetNote(""), NotesBox.Text.Length > 0));
        entries.Add(new("Edit saved notes…", ManageNotes));
        ShowMenu(NotesMenuBtn, PlacementMode.Bottom, entries);
    }

    private void SetNote(string text)
    {
        NotesBox.Text = text;
        CommitNote();
    }

    private void ManageNotes()
    {
        _config.NoteOptions ??= [];
        var dlg = new Dialogs.ManageNotesDialog(_config.NoteOptions) { Owner = this };
        if (dlg.ShowDialog() == true)
        {
            _config.NoteOptions = dlg.GetOptions();
            SaveConfig();
        }
    }

    private void CreateShortcut()
    {
        try
        {
            var startMenu = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "Microsoft", "Windows", "Start Menu", "Programs");
            Directory.CreateDirectory(startMenu);

            var shortcutPath = Path.Combine(startMenu, "Proxmox SPICE Manager.lnk");
            var exePath = Environment.ProcessPath ?? Process.GetCurrentProcess().MainModule?.FileName ?? "";

            var psScript = $@"
$sc = '{shortcutPath.Replace("'", "''")}'
$exe = '{exePath.Replace("'", "''")}'
$ws = New-Object -ComObject WScript.Shell
$s = $ws.CreateShortcut($sc)
$s.TargetPath = $exe
$s.WorkingDirectory = '{Path.GetDirectoryName(exePath)?.Replace("'", "''")}'
$s.Description = 'Proxmox SPICE Connection Manager'
$s.Save()";

            var encoded = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(psScript));
            Process.Start(new ProcessStartInfo
            {
                FileName = Path.Combine(Environment.SystemDirectory,
                    "WindowsPowerShell", "v1.0", "powershell.exe"),
                Arguments = $"-EncodedCommand {encoded}",
                CreateNoWindow = true,
                UseShellExecute = false,
            })?.WaitForExit(10000);

            MessageBox.Show("Shortcut created in Start Menu.", "Done",
                MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to create shortcut: {ex.Message}", "Error",
                MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }
}
