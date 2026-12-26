using System.Diagnostics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;
using Windows.Foundation;
using Path = Microsoft.UI.Xaml.Shapes.Path;

namespace ZyrenHub.App;

// wykres przesuwający się płynnie między kolejnymi odczytami
internal sealed class LiveChart
{
    private const double W = 300, H = 70;
    private const int Count = 40;
    private const double Step = W / (Count - 2);
    private readonly List<double> _data = new();
    private readonly Path _line, _area;
    private readonly TranslateTransform _shift = new(), _dotShift = new();
    private readonly Ellipse _dot;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Storyboard? _story;

    public Viewbox View { get; }

    public LiveChart(Windows.UI.Color color)
    {
        _line = new Path { Stroke = new SolidColorBrush(color), StrokeThickness = 2.5 };
        _area = new Path { Fill = new SolidColorBrush(Windows.UI.Color.FromArgb(40, color.R, color.G, color.B)) };
        var moving = new Canvas { RenderTransform = _shift };
        moving.Children.Add(_area);
        moving.Children.Add(_line);
        var window = new Canvas { Width = W, Height = H, Clip = new RectangleGeometry { Rect = new Rect(0, -4, W, H + 8) } };
        window.Children.Add(moving);
        _dot = new Ellipse { Width = 9, Height = 9, Fill = new SolidColorBrush(Microsoft.UI.Colors.White), RenderTransform = _dotShift, Visibility = Visibility.Collapsed };
        Canvas.SetLeft(_dot, W - 4.5);
        Canvas.SetTop(_dot, -4.5);
        var root = new Canvas { Width = W + 6, Height = H + 8 };
        root.Children.Add(window);
        root.Children.Add(_dot);
        View = new Viewbox { Child = root };
    }

    public void Push(double? value)
    {
        var seconds = Math.Clamp(_clock.Elapsed.TotalSeconds, 0.5, 5);
        _clock.Restart();
        _story?.Stop();
        if (value is double v) _data.Add(v); else _data.Clear();
        if (_data.Count > Count) _data.RemoveAt(0);
        _dot.Visibility = _data.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_data.Count < 2) { _line.Data = null; _area.Data = null; return; }

        var p = _data.Select((y, i) => new Point(W + Step - (_data.Count - 1 - i) * Step, H - y / 100 * H)).ToList();
        _line.Data = Curve(p, false);
        _area.Data = Curve(p, true);

        // poza ekranem tylko zapisujemy położenie, bez animacji
        if (!View.IsLoaded) { _shift.X = -Step; _dotShift.Y = p[^1].Y; return; }
        _story = new Storyboard();
        Animate(_shift, "X", 0, -Step, seconds);
        Animate(_dotShift, "Y", p[^2].Y, p[^1].Y, seconds);
        _story.Begin();
    }

    private void Animate(TranslateTransform target, string property, double from, double to, double seconds)
    {
        var animation = new DoubleAnimation { From = from, To = to, Duration = new Duration(TimeSpan.FromSeconds(seconds)) };
        Storyboard.SetTarget(animation, target);
        Storyboard.SetTargetProperty(animation, property);
        _story!.Children.Add(animation);
    }

    private static PathGeometry Curve(List<Point> p, bool fill)
    {
        var figure = new PathFigure { StartPoint = p[0], IsClosed = fill };
        for (var i = 1; i < p.Count; i++)
        {
            var mid = (p[i - 1].X + p[i].X) / 2;
            figure.Segments.Add(new BezierSegment { Point1 = new Point(mid, p[i - 1].Y), Point2 = new Point(mid, p[i].Y), Point3 = p[i] });
        }
        if (fill)
        {
            figure.Segments.Add(new LineSegment { Point = new Point(p[^1].X, H) });
            figure.Segments.Add(new LineSegment { Point = new Point(p[0].X, H) });
        }
        var geometry = new PathGeometry();
        geometry.Figures.Add(figure);
        return geometry;
    }
}
