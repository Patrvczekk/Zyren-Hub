using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Path = Microsoft.UI.Xaml.Shapes.Path;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private const int HistoryLength = 60;
    private sealed record Tile(TextBlock Title, TextBlock Big, TextBlock Badge, StackPanel Rows, LiveChart Chart, List<double> History, ProgressBar Bar);
    private readonly Dictionary<string, Tile> _tiles = new();
    private StackPanel? _root, _shelf;
    private Grid? _grid;
    private TextBlock? _recent, _warn;
    private string? _cpuName;
    private double? _ramUsed, _ramFree;
    private string _shelfKey = "";

    private void ShowDashboard(Snapshot s)
    {
        if (_root is null) BuildDashboard();
        if (_page == "dashboard" && !Body.Children.Contains(_root)) Body.Children.Add(_root);
        _warn!.Visibility = s.CpuTemp.Value is null ? Visibility.Visible : Visibility.Collapsed;

        string Temp(Reading r) => Personalization.Temperature(r, _settings.Fahrenheit);
        string Gb(double? v) => v is double g ? $"{g:0.0} GB" : "brak";
        ShowTile("cpu", _cpuName ?? "Procesor", s.CpuLoad, [("Temperatura", Temp(s.CpuTemp)), ("Wątki", $"{Environment.ProcessorCount}")]);
        ShowTile("ram", "Pamięć RAM", s.RamLoad, [("W użyciu", Gb(_ramUsed)), ("Wolne", Gb(_ramFree))]);
        var gpu = new List<(string, string)> { ("Temperatura", Temp(s.GpuTemp)) };
        if (!_settings.HiddenTiles.Contains("vram")) gpu.Add(("VRAM", $"{s.VramUsed} z {s.VramTotal}"));
        ShowTile("gpu", s.GpuName ?? "Karta graficzna", s.GpuLoad, gpu);
        _recent!.Text = GameSummary().Split('\n')[0];
        FillShelf();
        FillContinue();
        FillWeek();
        UpdateDock();
    }

    private static Border Card(UIElement child)
    {
        var card = new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = child };
        Lift(card, 0, -5);
        return card;
    }

    private static TextBlock Label(string text, double size = 14, double opacity = 1) =>
        new() { Text = text, FontSize = size, Opacity = opacity, TextWrapping = TextWrapping.Wrap };

    private static void Place(Grid grid, FrameworkElement element, int column, int row = 0, int span = 1)
    {
        Grid.SetColumn(element, column); Grid.SetRow(element, row); Grid.SetColumnSpan(element, span);
        grid.Children.Add(element);
    }

    private void BuildDashboard()
    {
        _tiles.Clear();
        _shelfKey = "";
        _root = new StackPanel { Spacing = 16 };
        _warn = Label("Brak temperatury CPU. Uruchom aplikację jako administrator w zakładce Sprzęt.", 13, 0.6);
        _root.Children.Add(_warn);
        _continue = new Grid { Visibility = Visibility.Collapsed };
        _continueKey = "";
        _root.Children.Add(_continue);
        _grid = new Grid { ColumnSpacing = 16 };
        for (var i = 0; i < 3; i++) _grid.ColumnDefinitions.Add(new ColumnDefinition());
        _root.Children.Add(_grid);

        _week = new Grid { Visibility = Visibility.Collapsed };
        _weekKey = "";
        _root.Children.Add(_week);

        var games = new StackPanel { Spacing = 14 };
        games.Children.Add(Label("TWOJE GRY", 13, 0.6));
        _recent = Label("", 22);
        games.Children.Add(_recent);
        _shelf = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Padding = new Thickness(0, 8, 0, 8) };
        games.Children.Add(new ScrollViewer
        {
            Content = _shelf, HorizontalScrollMode = ScrollMode.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollMode = ScrollMode.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        });
        _root.Children.Add(new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = games });
    }

    // półka z okładkami; budowana od nowa tylko po zmianie listy gier
    private void FillShelf()
    {
        var games = _games.Where(g => !_settings.HiddenGames.Contains(g.Id)).Take(12).ToList();
        var key = string.Join("|", games.Select(g => g.Id));
        if (key == _shelfKey) return;
        _shelfKey = key;
        _shelf!.Children.Clear();
        foreach (var game in games)
        {
            var art = Art(game, 128, 184);
            var tile = new Button { Content = art, Padding = new Thickness(0), CornerRadius = new CornerRadius(16) };
            ToolTipService.SetToolTip(tile, game.Name);
            tile.Click += (_, _) => { Navigate("library"); ShowGame(game); };
            Lift(tile, 0, -6);
            _shelf.Children.Add(tile);
        }
    }

    private void ShowTile(string key, string title, Reading load, IReadOnlyList<(string Name, string Value)> extra)
    {
        if (_settings.HiddenTiles.Contains(key)) return;
        if (!_tiles.TryGetValue(key, out var tile))
        {
            var c = key == "cpu" ? Windows.UI.Color.FromArgb(255, 155, 123, 247)
                : key == "ram" ? Windows.UI.Color.FromArgb(255, 110, 168, 255) : Windows.UI.Color.FromArgb(255, 217, 122, 240);
            var accent = new SolidColorBrush(c);
            tile = new(Label("", 15), Label("", 40), Label("", 12), new StackPanel(),
                new LiveChart(c), new List<double>(), new ProgressBar { Maximum = 100, Height = 3, MinHeight = 3 });
            tile.Big.FontSize = 46;
            tile.Title.MaxLines = 1;
            tile.Title.TextTrimming = TextTrimming.CharacterEllipsis;
            tile.Title.TextWrapping = TextWrapping.NoWrap;

            var panel = new StackPanel { Spacing = 10 };
            var icon = IconTile(key == "cpu" ? "\uE950" : key == "ram" ? "\uE964" : "\uE7F4");
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(icon);
            panel.Children.Add(tile.Big);
            panel.Children.Add(Label(key == "cpu" ? "Użycie CPU" : key == "ram" ? "Użycie RAM" : "Użycie GPU", 13, 0.8));
            panel.Children.Add(new Border { Height = 1, Background = Brush(30, 185, 196, 255), Margin = new Thickness(0, 6, 0, 0) });
            panel.Children.Add(tile.Title);
            tile.Title.FontSize = 12;
            tile.Title.Opacity = 0.6;
            panel.Children.Add(tile.Bar);
            panel.Children.Add(tile.Chart.View);
            panel.Children.Add(tile.Rows);
            var card = Card(panel);
            Appear(card, _tiles.Count);
            Place(_grid!, card, key == "cpu" ? 0 : key == "ram" ? 1 : 2);
            _tiles[key] = tile;
        }

        double? percent = load.Value is double value && double.IsFinite(value) ? Math.Clamp(value, 0, 100) : null;
        // brak odczytu czyści wykres, żeby nie łączyć linią przerwy w danych
        if (percent is double p) tile.History.Add(p); else tile.History.Clear();
        if (tile.History.Count > HistoryLength) tile.History.RemoveAt(0);

        tile.Title.Text = title;
        CountTo(tile.Big, percent, load.ToString()!);
        tile.Bar.Value = percent ?? 0;
        tile.Big.Foreground = percent >= 85 ? Brush(255, 255, 107, 129) : Brush(255, 235, 238, 255);
        tile.Badge.Text = percent is double used ? $"▲ {100 - used:0} % zapasu" : "brak odczytu";

        var rows = extra.ToList();
        tile.Rows.Children.Clear();
        foreach (var (name, text) in rows)
        {
            var row = new Grid { Padding = new Thickness(0, 7, 0, 7), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Brush(22, 185, 164, 255) };
            row.Children.Add(Label(name, 12, 0.55));
            var right = Label(text, 12);
            right.HorizontalAlignment = HorizontalAlignment.Right;
            row.Children.Add(right);
            tile.Rows.Children.Add(row);
        }

        tile.Chart.Push(percent);
    }
}
