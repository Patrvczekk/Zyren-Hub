using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Serilog;

namespace ZyrenHub.App;

// kategorie, szukanie, filtr i karty w trzech kolumnach
public sealed partial class MainWindow
{
    private int _tweakCategory;

    private void ShowCards(List<Tweak> all)
    {
        var categories = all.Select(t => t.Category).Distinct().ToList();
        _tweakCategory = Math.Min(_tweakCategory, categories.Count - 1);
        var width = Math.Max(660, Root.ActualWidth - 330);
        var grid = new Grid { ColumnSpacing = 12, RowSpacing = 12, Width = width };
        for (var i = 0; i < 3; i++) grid.ColumnDefinitions.Add(new ColumnDefinition());
        var filter = 0;
        var search = new TextBox { PlaceholderText = "Szukaj tweaków…", MinWidth = 260 };
        var count = Label("", 13, 0.7);
        count.VerticalAlignment = VerticalAlignment.Center;
        List<Tweak> InCategory() => all.Where(t => t.Category == categories[_tweakCategory]).ToList();

        void Draw()
        {
            grid.Children.Clear();
            grid.RowDefinitions.Clear();
            var list = InCategory();
            count.Text = $"{list.Count(t => t.On())} / {list.Count}";
            var shown = list.Where(t => (filter == 0 || t.On() == (filter == 1)) && t.Title.Contains(search.Text, StringComparison.CurrentCultureIgnoreCase)).ToList();
            for (var i = 0; i < shown.Count; i++)
            {
                if (i % 3 == 0) grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var card = TweakCard(shown[i], () => count.Text = $"{list.Count(t => t.On())} / {list.Count}");
                Place(grid, card, i % 3, i / 3);
                Appear(card, i);
            }
        }

        var tabs = Segmented(categories, _tweakCategory, i => { _tweakCategory = i; Draw(); });
        var states = Segmented(["Wszystkie", "Włączone", "Wyłączone"], 0, i => { filter = i; Draw(); });
        // to nie są zakładki strony, więc zmiana zakładki Boost usuwa je razem z treścią
        tabs.Tag = states.Tag = null;
        var recommended = Chip("✦  Polecane", true);
        recommended.Click += (_, _) =>
        {
            foreach (var tweak in InCategory().Where(t => t.Recommended && !t.On()))
                try { tweak.Set(true); }
                catch (Exception ex) { Log.Warning(ex, "Nie włączono {Tweak}", tweak.Title); }
            Draw();
        };
        search.TextChanged += (_, _) => Draw();
        tabs.HorizontalAlignment = HorizontalAlignment.Left;
        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        bar.Children.Add(search);
        bar.Children.Add(states);
        bar.Children.Add(count);
        bar.Children.Add(recommended);
        if (categories.Count > 1) Body.Children.Add(tabs);
        Body.Children.Add(bar);
        Body.Children.Add(grid);
        Draw();
    }

    private Border TweakCard(Tweak tweak, Action changed)
    {
        var card = new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(16), MinHeight = 150 };
        void Edge() => card.BorderBrush = tweak.On() ? Brush(190, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(35, 185, 164, 255);
        var top = new Grid { ColumnSpacing = 12 };
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        top.ColumnDefinitions.Add(new ColumnDefinition());
        top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var title = Label(tweak.Title, 14);
        title.TextWrapping = TextWrapping.Wrap;
        title.VerticalAlignment = VerticalAlignment.Center;
        var toggle = Switch(tweak.Title, tweak.On(), value => { tweak.Set(value); Edge(); changed(); });
        toggle.VerticalAlignment = VerticalAlignment.Center;
        Place(top, IconTile(tweak.Glyph, tweak.Title), 0);
        Place(top, title, 1);
        Place(top, toggle, 2);
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(top);
        body.Children.Add(new Border { Height = 1, Background = Brush(30, 185, 164, 255), Margin = new Thickness(0, 4, 0, 4) });
        body.Children.Add(Label(tweak.Subtitle, 13));
        var about = Label(tweak.About, 12, 0.55);
        about.TextWrapping = TextWrapping.Wrap;
        body.Children.Add(about);
        card.Child = body;
        Edge();
        Lift(card, 0, -4);
        return card;
    }
}
