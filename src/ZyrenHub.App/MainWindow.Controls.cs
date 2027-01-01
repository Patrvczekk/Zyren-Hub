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
        ["Włączaj przy starcie gry"] = "Po wyjściu z gry wszystko wraca do poprzedniego stanu. Plan zasilania zostaje bez zmian.",
        ["Wyłącz przyspieszenie myszy"] = "Ten sam ruch ręki daje ten sam ruch kursora. Działa po ponownym zalogowaniu.",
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

    // zakładki z płynnie przesuwanym zaznaczeniem; strona pod nimi nie jest ładowana od nowa
    private Border Segmented(IReadOnlyList<string> options, int selected, Action<int> changed)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        var thumb = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(19), Width = 0,
            Background = Brush(70, AccentColor.R, AccentColor.G, AccentColor.B),
            BorderBrush = Brush(190, AccentColor.R, AccentColor.G, AccentColor.B), BorderThickness = new Thickness(1),
            TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(280) }
        };
        var buttons = new List<Button>();
        void Draw()
        {
            for (var i = 0; i < buttons.Count; i++) buttons[i].Opacity = i == selected ? 1 : 0.55;
            if (selected < 0 || selected >= buttons.Count || buttons[selected].ActualWidth == 0) return;
            thumb.Width = buttons[selected].ActualWidth;
            var x = buttons[selected].TransformToVisual(row).TransformPoint(new Windows.Foundation.Point(0, 0)).X;
            thumb.Translation = new Vector3((float)x, 0, 0);
        }
        for (var i = 0; i < options.Count; i++)
        {
            var index = i;
            var button = new Button { Content = options[i], Height = 38, Padding = new Thickness(18, 0, 18, 0), Background = Brush(0, 0, 0, 0), BorderThickness = new Thickness(0) };
            button.Click += (_, _) => { if (index == selected) return; selected = index; Draw(); changed(index); };
            buttons.Add(button);
            row.Children.Add(button);
        }
        row.SizeChanged += (_, _) => Draw();
        Draw();
        var layers = new Grid();
        layers.Children.Add(thumb);
        layers.Children.Add(row);
        return new Border { Tag = "tabs", Background = Brush(22, 255, 255, 255), CornerRadius = new CornerRadius(23), Padding = new Thickness(4), Child = layers };
    }

    private bool HasTabs => Body.Children.Any(c => c is FrameworkElement { Tag: "tabs" });

    // usuwa tylko treść pod zakładkami
    private void ClearBelowTabs()
    {
        while (Body.Children.Count > 0 && Body.Children[^1] is not FrameworkElement { Tag: "tabs" })
            Body.Children.RemoveAt(Body.Children.Count - 1);
    }

    // starsze strony wywołują Toggle, więc też dostają nowy przełącznik
    private void Toggle(string title, bool value, Action<bool> changed) => Row(Section(""), title, Switch(title, value, changed));
}
