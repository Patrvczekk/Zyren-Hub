using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private const int HistoryLength = 60;
    private sealed record Tile(TextBlock Title, TextBlock Big, TextBlock Small, Polyline Line, List<double> History);
    private readonly Dictionary<string, Tile> _tiles = new();
    private VariableSizedWrapGrid? _grid;

    private void ShowDashboard(Snapshot s)
    {
        Set("status", "Stan", s.CpuTemp.Value is null
            ? "Brak temperatury CPU. Może być potrzebny sterownik PawnIO i uruchomienie jako administrator."
            : "Czujniki działają.");

        if (_grid is null || !Body.Children.Contains(_grid))
        {
            _tiles.Clear();
            _grid = new VariableSizedWrapGrid { Orientation = Orientation.Horizontal, ItemWidth = 296, ItemHeight = 208 };
            Body.Children.Add(_grid);
        }

        ShowTile("cpu", "Procesor", s.CpuLoad.ToString(), $"Temperatura: {Personalization.Temperature(s.CpuTemp, _settings.Fahrenheit)}", s.CpuLoad.Value);
        ShowTile("gpu", s.GpuName ?? "Karta graficzna", s.GpuLoad.ToString(), $"Temperatura: {Personalization.Temperature(s.GpuTemp, _settings.Fahrenheit)}", s.GpuLoad.Value);
        ShowTile("ram", "Pamięć RAM", s.RamLoad.ToString(), "Zajęta pamięć", s.RamLoad.Value);
        ShowTile("vram", "VRAM", s.VramUsed.ToString(), $"Razem: {s.VramTotal}", s.VramUsed.Value / s.VramTotal.Value * 100);
        for (var i = 0; i < s.Disks.Count; i++) Set($"disk{i}", s.Disks[i].Name, s.Disks[i].Used.ToString());
        Set("games", "Gry i czas rozgrywki", GameSummary());
    }

    private void ShowTile(string key, string title, string big, string small, double? percent)
    {
        if (_settings.HiddenTiles.Contains(key)) return;
        if (!_tiles.TryGetValue(key, out var tile))
        {
            var muted = (Brush)Application.Current.Resources["TextMutedBrush"];
            var accent = new SolidColorBrush((Windows.UI.Color)Application.Current.Resources["SystemAccentColor"]);
            tile = new(
                new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { FontSize = 40, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
                new TextBlock { Foreground = muted },
                new Polyline { Stroke = accent, StrokeThickness = 2, Height = 48, Width = 232 },
                new List<double>());
            var panel = new StackPanel { Spacing = 4 };
            foreach (var part in new UIElement[] { tile.Title, tile.Big, tile.Small, tile.Line }) panel.Children.Add(part);
            _grid!.Children.Add(new Border
            {
                Style = (Style)Application.Current.Resources["GlassCard"],
                Margin = new Thickness(0, 0, 16, 16), Child = panel
            });
            _tiles[key] = tile;
        }
        tile.Title.Text = title;
        tile.Big.Text = big;
        tile.Small.Text = small;

        // brak odczytu czyści wykres, żeby nie łączyć linią przerwy w danych
        if (percent is double value && double.IsFinite(value)) tile.History.Add(value);
        else tile.History.Clear();
        if (tile.History.Count > HistoryLength) tile.History.RemoveAt(0);
        var points = new PointCollection();
        foreach (var (x, y) in Chart.Points(tile.History, HistoryLength, 232, 46))
            points.Add(new Windows.Foundation.Point(x, y + 1));
        tile.Line.Points = points;
    }
}
