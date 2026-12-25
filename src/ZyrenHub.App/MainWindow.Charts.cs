using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private static SolidColorBrush AccentBrush() =>
        new((Windows.UI.Color)Application.Current.Resources["SystemAccentColor"]);

    private void ShowActivityChart()
    {
        if (_db is null) return;
        var days = Stats.From(_db.Sessions(), DateTime.Now).Days.Reverse().ToList();
        var heights = Compare.Normalize(days.Select(d => d.Time.TotalMinutes).ToList());
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        for (var i = 0; i < days.Count; i++)
        {
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 4 };
            var bar = new Rectangle { Width = 40, Height = heights[i], RadiusX = 6, RadiusY = 6, Fill = AccentBrush() };
            ToolTipService.SetToolTip(bar, Time(days[i].Time));
            column.Children.Add(bar);
            column.Children.Add(new TextBlock { Text = days[i].Day.ToString("dd.MM"), FontSize = 12 });
            row.Children.Add(column);
        }
        Body.Children.Add(new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = row, Height = 180 });
    }

    private Polyline? _frameLine;
    private Border? _frameCard;

    private void ShowFrameChart()
    {
        var frames = _presentMon.Buffer.Frames().TakeLast(240).ToList();
        if (frames.Count < 2) return;
        if (_frameLine is null || _frameCard is null || !Body.Children.Contains(_frameCard))
        {
            _frameLine = new Polyline { Stroke = AccentBrush(), StrokeThickness = 1, Width = 480, Height = 100 };
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock { Text = "Frametime, ostatnie klatki (wyżej = wolniej)" });
            panel.Children.Add(_frameLine);
            _frameCard = new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = panel };
            Body.Children.Add(_frameCard);
        }
        var points = new PointCollection();
        foreach (var (x, y) in Chart.Points(Compare.Normalize(frames), 240, 480, 100))
            points.Add(new Windows.Foundation.Point(x, y));
        _frameLine.Points = points;
    }
}
