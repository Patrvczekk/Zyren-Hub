using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ZyrenHub.App;

// „Twój tydzień”: czas gry z 7 dni, porównanie z poprzednimi i najczęściej grana gra
public sealed partial class MainWindow
{
    private Grid? _week;
    private string _weekKey = "";

    private void FillWeek()
    {
        if (_db is null || _week is null) return;
        var sessions = _db.Sessions();
        if (sessions.Count == 0) { _week.Visibility = Visibility.Collapsed; return; }

        var first = DateTime.Today.AddDays(-6);
        var current = sessions.Where(s => s.Start.ToLocalTime().Date >= first).ToList();
        var previous = sessions.Where(s => s.Start.ToLocalTime().Date >= first.AddDays(-7) && s.Start.ToLocalTime().Date < first).ToList();
        var total = new TimeSpan(current.Sum(s => (s.End - s.Start).Ticks));
        var before = new TimeSpan(previous.Sum(s => (s.End - s.Start).Ticks));
        var key = $"{DateTime.Today:d}|{Time(total)}|{Time(before)}";
        if (key == _weekKey) return;
        _weekKey = key;

        var layout = new Grid { ColumnSpacing = 40 };
        layout.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(360) });
        layout.ColumnDefinitions.Add(new ColumnDefinition());

        var summary = new StackPanel { Spacing = 8 };
        summary.Children.Add(Label("TWÓJ TYDZIEŃ", 13, 0.6));
        var big = Label(Time(total), 40);
        big.FontFamily = new FontFamily("Bahnschrift");
        summary.Children.Add(big);
        var change = total - before;
        var compare = Label(before == TimeSpan.Zero ? "Brak porównania z poprzednimi 7 dniami"
            : $"{(change >= TimeSpan.Zero ? "▲" : "▼")} {Time(change.Duration())} {(change >= TimeSpan.Zero ? "więcej" : "mniej")} niż poprzednie 7 dni", 13, 0.75);
        summary.Children.Add(compare);

        var favorite = current.GroupBy(s => s.GameId)
            .Select(g => (Game: _games.FirstOrDefault(x => x.Id == g.Key), Time: new TimeSpan(g.Sum(s => (s.End - s.Start).Ticks))))
            .Where(g => g.Game is not null).OrderByDescending(g => g.Time).FirstOrDefault();
        if (favorite.Game is { } game)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 12, 0, 0) };
            row.Children.Add(Art(game, 64, 96));
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 4 };
            text.Children.Add(Label("Najczęściej grana", 12, 0.55));
            var name = Label(game.Name, 16);
            name.MaxWidth = 250;
            text.Children.Add(name);
            text.Children.Add(Label(Time(favorite.Time), 13, 0.7));
            row.Children.Add(text);
            summary.Children.Add(row);
        }
        Place(layout, summary, 0);

        var days = Enumerable.Range(0, 7).Select(i => first.AddDays(i))
            .Select(d => (Day: d, Time: new TimeSpan(current.Where(s => s.Start.ToLocalTime().Date == d).Sum(s => (s.End - s.Start).Ticks)))).ToList();
        var max = Math.Max(1, days.Max(d => d.Time.TotalMinutes));
        var chart = new Grid { ColumnSpacing = 12, MinHeight = 220 };
        for (var i = 0; i < days.Count; i++)
        {
            chart.ColumnDefinitions.Add(new ColumnDefinition());
            var today = days[i].Day == DateTime.Today;
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Spacing = 8 };
            var time = Label(days[i].Time > TimeSpan.Zero ? Time(days[i].Time) : "–", 12, 0.7);
            var grow = new ScaleTransform();
            var bar = new Border
            {
                Width = 40, Height = Math.Max(6, days[i].Time.TotalMinutes / max * 150), CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(AccentColor), Opacity = days[i].Time == TimeSpan.Zero ? 0.2 : today ? 1 : 0.6,
                RenderTransform = grow, RenderTransformOrigin = new Windows.Foundation.Point(0.5, 1)
            };
            bar.Loaded += (_, _) => Animate(grow, "ScaleY", 0, 1, 600);
            var day = Label(today ? "dziś" : days[i].Day.ToString("ddd", new CultureInfo("pl-PL")), 12, today ? 1 : 0.5);
            time.HorizontalAlignment = day.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(time);
            column.Children.Add(bar);
            column.Children.Add(day);
            Place(chart, column, i);
        }
        Place(layout, chart, 1);

        _week.Children.Clear();
        _week.Children.Add(Card(layout));
        _week.Visibility = Visibility.Visible;
    }
}
