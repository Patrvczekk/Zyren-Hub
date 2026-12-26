using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Shapes;
using Serilog;

namespace ZyrenHub.App;

// własne kontrolki w stylu iOS: grupy, przełącznik, wybór segmentowy
public sealed partial class MainWindow
{
    private StackPanel Section(string title)
    {
        var rows = new StackPanel();
        var box = new StackPanel { Spacing = 8, MaxWidth = 760, Width = 760, Tag = "section" };
        box.Children.Add(Label(title, 12, 0.5));
        box.Children.Add(new Border { Style = (Style)Application.Current.Resources["GlassCard"], Padding = new Thickness(20, 6, 20, 6), Child = rows });
        Body.Children.Add(box);
        return rows;
    }

    private static void Row(StackPanel section, string title, FrameworkElement control)
    {
        var row = new Grid { MinHeight = 56, ColumnSpacing = 16, BorderBrush = Brush(26, 185, 164, 255), BorderThickness = new Thickness(0, section.Children.Count == 0 ? 0 : 1, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = Label(title, 15);
        text.VerticalAlignment = control.VerticalAlignment = VerticalAlignment.Center;
        Place(row, text, 0);
        Place(row, control, 1);
        section.Children.Add(row);
    }

    private Button Switch(string title, bool value, Action<bool> changed)
    {
        var on = value;
        var track = new Grid { Width = 52, Height = 32, CornerRadius = new CornerRadius(16) };
        var thumb = new Ellipse { Width = 28, Height = 28, Fill = new SolidColorBrush(Microsoft.UI.Colors.White), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0), TranslationTransition = new Vector3Transition() };
        track.Children.Add(thumb);
        void Draw()
        {
            track.Background = on ? new SolidColorBrush(AccentColor) : Brush(70, 140, 135, 160);
            thumb.Translation = new Vector3(on ? 20 : 0, 0, 0);
        }
        Draw();
        var button = new Button { Content = track, Padding = new Thickness(0), CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{title}: przełącznik");
        button.Click += (_, _) =>
        {
            try { changed(!on); on = !on; Draw(); }
            catch (Exception ex) { Log.Error(ex, "Nie zmieniono: {Title}", title); Set("err", "Błąd", "Nie udało się zapisać zmiany."); }
        };
        return button;
    }

    private static Border Segmented(IReadOnlyList<string> options, int selected, Action<int> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var buttons = new List<Button>();
        void Draw()
        {
            for (var i = 0; i < buttons.Count; i++)
                buttons[i].Background = i == selected ? Brush(120, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(0, 0, 0, 0);
        }
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var button = new Button { Content = options[i], CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(0), Padding = new Thickness(14, 6, 14, 6) };
            button.Click += (_, _) => { selected = index; Draw(); changed(index); };
            buttons.Add(button);
            row.Children.Add(button);
        }
        Draw();
        return new Border { Background = Brush(45, 0, 0, 0), CornerRadius = new CornerRadius(15), Padding = new Thickness(3), Child = row };
    }

    // starsze strony wywołują Toggle, więc też dostają nowy przełącznik
    private void Toggle(string title, bool value, Action<bool> changed) => Row(Section(""), title, Switch(title, value, changed));
}
