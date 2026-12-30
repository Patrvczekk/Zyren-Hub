using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Serilog;

namespace ZyrenHub.App;

// własne kontrolki w stylu iOS: grupy, przełącznik, wybór segmentowy
public sealed partial class MainWindow
{
    private static readonly Dictionary<string, string> About = new()
    {
        ["Tryb gry Windows"] = "Windows daje grze pierwszeństwo i wstrzymuje część zadań w tle.",
        ["Wyłącz nagrywanie w tle (Xbox Game Bar)"] = "Nagrywanie klipów w tle obciąża kartę graficzną i dysk.",
        ["Optymalizacja gier w oknie"] = "Mniejsze opóźnienie w grach w oknie i bez ramek.",
        ["Sprzętowe planowanie GPU (po restarcie)"] = "Karta graficzna sama zarządza swoją kolejką zadań. Wymagane przez generowanie klatek.",
        ["Wyłącz efekty przezroczystości Windows"] = "Odrobinę odciąża grafikę, głównie na słabszych komputerach.",
        ["Plan"] = "Wyższa wydajność oznacza też większy pobór prądu.",
        ["Uruchamiaj razem z Windows"] = "Aplikacja włącza się po zalogowaniu.",
        ["Pokazuj, w co gram"] = "Znajomi zobaczą nazwę uruchomionej gry.",
        ["Otwieraj na ostatniej stronie"] = "Gdy wyłączone, aplikacja zawsze otwiera się na Pulpicie.",
        ["Startuj schowana w zasobniku"] = "Po uruchomieniu widać tylko ikonę przy zegarze.",
        ["Zamknięcie okna chowa do zasobnika"] = "Liczenie czasu gry działa dalej po zamknięciu okna.",
        ["Tło z grafiki gry"] = "Rozmyta okładka ostatniej lub oglądanej gry w tle aplikacji.",
        ["Ruchome tło"] = "Powoli przesuwająca się fioletowa poświata.",
        ["Częstotliwość odczytu"] = "Jak często odczytywane są czujniki.",
        ["Temperatury w °F"] = "Stopnie Fahrenheita zamiast Celsjusza.",
        ["Powiadomienia o wysokiej temperaturze"] = "Ostrzeżenie, gdy podzespół za mocno się grzeje.",
        ["Widżet baterii"] = "Mała plakietka na pasku zadań z baterią urządzeń bezprzewodowych.",
        ["Aktualizuj automatycznie przy starcie"] = "Nowa wersja instaluje się sama.",
        ["Historia gier i benchmarków"] = "Usuwa zapisane czasy gry i wyniki testów.",
    };

    private StackPanel Section(string title)
    {
        var rows = new StackPanel();
        var box = new StackPanel { Spacing = 8, Tag = "section" };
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
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 10, 0, 10) };
        text.Children.Add(Label(title, 15));
        if (About.TryGetValue(title, out var about)) text.Children.Add(Label(about, 12, 0.55));
        control.VerticalAlignment = VerticalAlignment.Center;
        Place(row, text, 0);
        Place(row, control, 1);
        section.Children.Add(row);
    }

    private Button Switch(string title, bool value, Action<bool> changed)
    {
        var on = value;
        var track = new Grid { Width = 64, Height = 29, CornerRadius = new CornerRadius(14.5) };
        var thumb = new Border { Width = 39, Height = 25, CornerRadius = new CornerRadius(12.5), Background = new SolidColorBrush(Microsoft.UI.Colors.White), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0), TranslationTransition = new Vector3Transition() };
        track.Children.Add(thumb);
        void Draw()
        {
            track.Background = on ? new SolidColorBrush(AccentColor) : Brush(110, 120, 115, 135);
            thumb.Translation = new Vector3(on ? 21 : 0, 0, 0);
        }
        Draw();
        var button = new Button { Content = track, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, CornerRadius = new CornerRadius(14.5), BorderThickness = new Thickness(0) };
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, $"{title}: przełącznik");
        button.Click += (_, _) =>
        {
            try { changed(!on); on = !on; Draw(); }
            catch (Exception ex) { Log.Error(ex, "Nie zmieniono: {Title}", title); Set("err", "Błąd", "Nie udało się zapisać zmiany."); }
        };
        return button;
    }

    private Border Segmented(IReadOnlyList<string> options, int selected, Action<int> changed)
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
            button.Click += (_, _) => { selected = index; Draw(); changed(index); PageIn.Begin(); };
            buttons.Add(button);
            row.Children.Add(button);
        }
        Draw();
        return new Border { Background = Brush(45, 0, 0, 0), CornerRadius = new CornerRadius(15), Padding = new Thickness(3), Child = row };
    }

    // starsze strony wywołują Toggle, więc też dostają nowy przełącznik
    private void Toggle(string title, bool value, Action<bool> changed) => Row(Section(""), title, Switch(title, value, changed));
}
