using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ProxmoxSpiceManager.Services;

namespace ProxmoxSpiceManager.Dialogs;

public partial class ConsoleDisplayDialog : Window
{
    public int Monitor { get; private set; }
    public bool Fullscreen { get; private set; }
    readonly IReadOnlyList<MonitorInfo> _monitors;

    public ConsoleDisplayDialog(int monitor, bool fullscreen, IReadOnlyList<MonitorInfo> monitors)
    {
        InitializeComponent();
        _monitors = monitors;
        Monitor = monitor;
        Fullscreen = fullscreen;
        FullscreenBox.IsChecked = fullscreen;

        AddChoice("Automatic (the viewer decides)", 0);
        for (var n = 1; n <= (monitors.Count > 0 ? monitors.Count : 4); n++)
            AddChoice(ConsoleDisplay.MonitorLabel(n, monitors), n);

        var rows = monitors.Select((m, i) => (ConsoleDisplay.MonitorLabel(i + 1, monitors), m.Width, m.Height, true))
            .Concat(ConsoleDisplay.CommonResolutions.Select(r => ($"{r.Width}×{r.Height} {r.Name}", r.Width, r.Height, false)));
        foreach (var (name, w, h, mine) in rows)
        {
            var row = MemoryTable.RowDefinitions.Count;
            MemoryTable.RowDefinitions.Add(new RowDefinition());
            var label = Cell(name, mine, mono: false);
            var memory = Cell($"{ConsoleDisplay.DisplayMemoryMb(w, h)} MB", mine, mono: true);
            memory.HorizontalAlignment = HorizontalAlignment.Right;
            memory.Margin = new Thickness(24, 0, 0, 0);
            Grid.SetRow(label, row);
            Grid.SetRow(memory, row);
            Grid.SetColumn(memory, 1);
            MemoryTable.Children.Add(label);
            MemoryTable.Children.Add(memory);
        }
    }

    private void AddChoice(string text, int value)
    {
        var radio = new RadioButton
        {
            Content = text, GroupName = "Monitor", IsChecked = value == Monitor, Margin = new Thickness(0, 1, 0, 1),
            Tag = value,
        };
        radio.SetResourceReference(ForegroundProperty, "ThemeText");
        if (value > 0)
            radio.Checked += (_, _) => MonitorOutline.Show(value, _monitors);
        MonitorChoices.Children.Add(radio);
    }

    private static TextBlock Cell(string text, bool bold, bool mono)
    {
        var cell = new TextBlock { Text = text, FontWeight = bold ? FontWeights.Bold : FontWeights.Normal };
        if (mono)
            cell.FontFamily = new FontFamily("Cascadia Code, Consolas");
        cell.SetResourceReference(ForegroundProperty, "ThemeText");
        return cell;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        Monitor = MonitorChoices.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as int? ?? 0;
        Fullscreen = FullscreenBox.IsChecked == true;
        DialogResult = true;
    }
}
