using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Xaml.Shapes;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private void ShowStatsPage()
    {
        if (_db is null) { Set("stats", "Statystyki", "Wczytuję…"); return; }
        var sessions = _db.Sessions();
        if (sessions.Count == 0) { Set("stats", "Statystyki", "Zagraj w coś, a tu pojawi się Twój czas gry."); return; }
        static TimeSpan Sum(IEnumerable<ZyrenHub.Core.Session> list) => new(list.Sum(s => (s.End - s.Start).Ticks));
        var days = Enumerable.Range(0, 7).Select(i => DateTime.Today.AddDays(i - 6))
            .Select(d => (Day: d, Time: Sum(sessions.Where(s => s.Start.ToLocalTime().Date == d)))).ToList();

        var numbers = new Grid { ColumnSpacing = 16 };
        var values = new[]
        {
            ("ŁĄCZNIE", Time(Sum(sessions))),
            ("OSTATNIE 7 DNI", Time(new TimeSpan(days.Sum(d => d.Time.Ticks)))),
            ("SESJE", sessions.Count.ToString()),
            ("NAJDŁUŻSZA", Time(sessions.Max(s => s.End - s.Start))),
        };
        for (var i = 0; i < values.Length; i++)
        {
            numbers.ColumnDefinitions.Add(new ColumnDefinition());
            var box = new StackPanel { Spacing = 6 };
            box.Children.Add(Label(values[i].Item1, 12, 0.55));
            var big = Label(values[i].Item2, 32);
            big.FontFamily = new FontFamily("Bahnschrift");
            box.Children.Add(big);
            Place(numbers, Card(box), i);
        }
        Body.Children.Add(numbers);

        var chart = new Grid { ColumnSpacing = 12, Height = 240 };
        var max = Math.Max(1, days.Max(d => d.Time.TotalMinutes));
        var story = new Storyboard();
        for (var i = 0; i < days.Count; i++)
        {
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 8 };
            var grow = new ScaleTransform { ScaleY = 0 };
            var height = Math.Max(4, days[i].Time.TotalMinutes / max * 170);
            var bar = new Rectangle
            {
                Width = 44, Height = height, RadiusX = 10, RadiusY = 10, RenderTransform = grow,
                RenderTransformOrigin = new Windows.Foundation.Point(0.5, 1),
                Fill = new SolidColorBrush(AccentColor), Opacity = days[i].Time > TimeSpan.Zero ? 1 : 0.2
            };
            var time = Label(days[i].Time > TimeSpan.Zero ? Time(days[i].Time) : "–", 12, 0.7);
            var day = Label(days[i].Day.ToString("ddd", new CultureInfo("pl-PL")), 12, 0.5);
            time.HorizontalAlignment = day.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(time);
            column.Children.Add(bar);
            column.Children.Add(day);
            Place(chart, column, i);
            var animation = new DoubleAnimation
            {
                To = 1, Duration = new Duration(TimeSpan.FromMilliseconds(600)), BeginTime = TimeSpan.FromMilliseconds(i * 60),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(animation, grow);
            Storyboard.SetTargetProperty(animation, "ScaleY");
            story.Children.Add(animation);
        }
        chart.Loaded += (_, _) => story.Begin();
        Body.Children.Add(Card(chart));

        var top = new StackPanel { Spacing = 14 };
        top.Children.Add(Label("NAJWIĘCEJ GRANE", 12, 0.55));
        var games = sessions.GroupBy(s => s.GameId).Select(g => (Id: g.Key, Time: Sum(g))).OrderByDescending(g => g.Time).Take(5).ToList();
        foreach (var (id, time) in games)
        {
            top.Children.Add(Label($"{_games.FirstOrDefault(g => g.Id == id)?.Name ?? id}  ·  {Time(time)}"));
            top.Children.Add(new ProgressBar { Maximum = Math.Max(1, games[0].Time.TotalSeconds), Value = time.TotalSeconds });
        }
        Body.Children.Add(Card(top));
    }
}
