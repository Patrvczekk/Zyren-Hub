using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;

namespace ZyrenHub.App;

// karty tweaków w trzech kolumnach z filtrem Wszystkie / Włączone / Wyłączone
public sealed partial class MainWindow
{
    private void ShowCards(List<(string Title, Func<bool> On, Action<bool> Set)> items)
    {
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12, Width = Math.Max(660, Root.ActualWidth - 330) };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        var filter = 0;
        void Draw()
        {
            grid.Children.Clear();
            grid.RowDefinitions.Clear();
            var shown = items.Where(t => filter == 0 || t.On() == (filter == 1)).ToList();
            for (var i = 0; i < shown.Count; i++)
            {
                if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var tweak = shown[i];
                var top = new Grid { ColumnSpacing = 10 };
                top.ColumnDefinitions.Add(new ColumnDefinition());
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var title = Label(tweak.Title, 15);
                title.TextWrapping = TextWrapping.Wrap;
                Place(top, title, 0);
                var card = new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(18), MinHeight = 130 };
                void Edge() => card.BorderBrush = tweak.On() ? Brush(170, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(35, 185, 164, 255);
                // Switch zmienia wygląd tylko wtedy, gdy zapis się udał
                var toggle = Switch(tweak.Title, tweak.On(), value => { tweak.Set(value); Edge(); });
                toggle.VerticalAlignment = VerticalAlignment.Top;
                Place(top, toggle, 1);
                var body = new StackPanel { Spacing = 10 };
                body.Children.Add(top);
                if (About.TryGetValue(tweak.Title, out var about))
                {
                    var text = Label(about, 12, 0.6);
                    text.TextWrapping = TextWrapping.Wrap;
                    body.Children.Add(text);
                }
                card.Child = body;
                Edge();
                Place(grid, card, i % 3, i / 3);
            }
        }
        var bar = Segmented(["Wszystkie", "Włączone", "Wyłączone"], 0, i => { filter = i; Draw(); });
        bar.Tag = null;
        bar.HorizontalAlignment = HorizontalAlignment.Left;
        Body.Children.Add(bar);
        Body.Children.Add(grid);
        Draw();
    }
}
