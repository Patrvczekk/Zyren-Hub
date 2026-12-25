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
    private sealed record Tile(TextBlock Title, TextBlock Big, TextBlock Rows, Path Ring, Polyline Line, Polygon Area, List<double> History);
    private readonly Dictionary<string, Tile> _tiles = new();
    private Grid? _grid;
    private TextBlock? _disks, _recent;
    private string? _cpuName;

    private void ShowDashboard(Snapshot s)
    {
        var ok = s.CpuTemp.Value is not null;
        Set("status", "Stan", ok ? "" : "Brak temperatury CPU. Może być potrzebny sterownik PawnIO i uruchomienie jako administrator.");
        ((FrameworkElement)((FrameworkElement)_values["status"].Parent).Parent).Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
        if (_grid is null || !Body.Children.Contains(_grid)) BuildDashboard();

        string Temp(Reading r) => Personalization.Temperature(r, _settings.Fahrenheit);
        ShowTile("cpu", _cpuName ?? "Procesor", s.CpuLoad, $"Temperatura: {Temp(s.CpuTemp)}\nWątki: {Environment.ProcessorCount}");
        ShowTile("ram", "Pamięć RAM", s.RamLoad, "");
        var vram = _settings.HiddenTiles.Contains("vram") ? "" : $"\nVRAM: {s.VramUsed} z {s.VramTotal}";
        ShowTile("gpu", s.GpuName ?? "Karta graficzna", s.GpuLoad, $"Temperatura: {Temp(s.GpuTemp)}{vram}");
        _disks!.Text = s.Disks.Count == 0 ? "Brak odczytu." : string.Join("\n", s.Disks.Select(d => $"{d.Name}: {d.Used}"));
        _recent!.Text = GameSummary();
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
        _grid = new Grid { ColumnSpacing = 16, RowSpacing = 16 };
        for (var i = 0; i < 4; i++) _grid.ColumnDefinitions.Add(new ColumnDefinition());
        for (var i = 0; i < 2; i++) _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var hero = new StackPanel { Spacing = 14 };
        hero.Children.Add(Icon("booster"));
        hero.Children.Add(Label("Game Booster", 22));
        hero.Children.Add(Label("Przygotuj komputer przed grą.", 14, 0.7));
        var open = new Button { Content = "Otwórz Booster", Style = (Style)Application.Current.Resources["AccentButtonStyle"], CornerRadius = new CornerRadius(18), HorizontalAlignment = HorizontalAlignment.Stretch };
        open.Click += (_, _) => Navigate("booster");
        hero.Children.Add(open);
        Place(_grid, Card(hero), 3);

        _disks = Label("", 14, 0.8);
        var disks = new StackPanel { Spacing = 12 };
        disks.Children.Add(Label("Dyski", 18));
        disks.Children.Add(_disks);
        Place(_grid, Card(disks), 0, 1, 2);

        _recent = Label("", 14, 0.8);
        var games = new StackPanel { Spacing = 12 };
        games.Children.Add(Label("Twoje gry", 18));
        games.Children.Add(_recent);
        var library = new Button { Content = "Otwórz bibliotekę" };
        library.Click += (_, _) => Navigate("library");
        games.Children.Add(library);
        Place(_grid, Card(games), 2, 1, 2);
        Body.Children.Add(_grid);
    }

    private void ShowTile(string key, string title, Reading load, string extra)
    {
        if (_settings.HiddenTiles.Contains(key)) return;
        if (!_tiles.TryGetValue(key, out var tile))
        {
            var c = AccentColor;
            var accent = new SolidColorBrush(c);
            tile = new(Label(""), Label("", 24), Label("", 13, 0.75),
                new Path { Stroke = accent, StrokeThickness = 10, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round },
                new Polyline { Stroke = accent, StrokeThickness = 2 },
                new Polygon { Fill = Brush(45, c.R, c.G, c.B) }, new List<double>());
            var ring = new Grid { Width = 120, Height = 120, HorizontalAlignment = HorizontalAlignment.Center };
            ring.Children.Add(new Ellipse { Stroke = Brush(30, 160, 150, 190), StrokeThickness = 10 });
            ring.Children.Add(tile.Ring);
            tile.Big.HorizontalAlignment = HorizontalAlignment.Center;
            tile.Big.VerticalAlignment = VerticalAlignment.Center;
            ring.Children.Add(tile.Big);
            var chart = new Canvas { Width = 200, Height = 52 };
            chart.Children.Add(tile.Area);
            chart.Children.Add(tile.Line);
            var panel = new StackPanel { Spacing = 14 };
            panel.Children.Add(Icon(key == "cpu" ? "hardware" : key == "gpu" ? "overlay" : "statistics"));
            tile.Title.MaxLines = 2;
            tile.Title.MinHeight = 40;
            panel.Children.Add(tile.Title);
            panel.Children.Add(ring);
            tile.Rows.MinHeight = 76;
            panel.Children.Add(tile.Rows);
            panel.Children.Add(new Viewbox { Child = chart, Stretch = Stretch.Uniform });
            Place(_grid!, Card(panel), key == "cpu" ? 0 : key == "ram" ? 1 : 2);
            _tiles[key] = tile;
        }

        double? percent = load.Value is double value && double.IsFinite(value) ? Math.Clamp(value, 0, 100) : null;
        // brak odczytu czyści wykres, żeby nie łączyć linią przerwy w danych
        if (percent is double p) tile.History.Add(p); else tile.History.Clear();
        if (tile.History.Count > HistoryLength) tile.History.RemoveAt(0);

        tile.Title.Text = title;
        tile.Big.Text = load.ToString();
        var stats = tile.History.Count == 0 ? "" : $"Średnio: {tile.History.Average():0} %\nSzczyt: {tile.History.Max():0} %";
        tile.Rows.Text = extra == "" ? stats : $"{extra}\n{stats}";
        tile.Ring.Data = Arc(percent ?? 0);

        var line = new PointCollection();
        var area = new PointCollection();
        foreach (var (x, y) in Chart.Points(tile.History, HistoryLength, 200, 50))
        {
            line.Add(new Windows.Foundation.Point(x, y + 1));
            area.Add(new Windows.Foundation.Point(x, y + 1));
        }
        if (line.Count > 0)
        {
            area.Add(new Windows.Foundation.Point(line[line.Count - 1].X, 52));
            area.Add(new Windows.Foundation.Point(line[0].X, 52));
        }
        tile.Line.Points = line;
        tile.Area.Points = area;
    }

    // łuk wskaźnika w kole 120 x 120, od godziny dwunastej
    private static Geometry Arc(double percent)
    {
        var figure = new PathFigure { StartPoint = new Windows.Foundation.Point(60, 5) };
        var angle = Math.Min(percent, 99.9) / 100 * 2 * Math.PI;
        if (percent > 0)
            figure.Segments.Add(new ArcSegment
            {
                Point = new Windows.Foundation.Point(60 + 55 * Math.Sin(angle), 60 - 55 * Math.Cos(angle)),
                Size = new Windows.Foundation.Size(55, 55),
                IsLargeArc = percent > 50,
                SweepDirection = SweepDirection.Clockwise
            });
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
