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
        var rows = new StackPanel { Spacing = 8 };
        var box = new StackPanel { Spacing = 10, Tag = "section" };
        box.Children.Add(Label(title, 13, 0.7));
        box.Children.Add(rows);
        Body.Children.Add(box);
        return rows;
    }

    private static readonly Dictionary<string, string> RowGlyphs = new()
    {
        ["Włączaj przy starcie gry"] = "\uE7FC", ["Google Chrome"] = "\uE774", ["Microsoft Edge"] = "\uE774", ["Spotify"] = "\uE8D6",
        ["Discord"] = "\uE8BD", ["Okno Steama"] = "\uE7FC", ["Plan"] = "\uE945"
    };

    // ikona w zaokrąglonym kafelku, jak w kartach optymalizatorów
    private static readonly (string Word, string Domain)[] Logos =
    [
        ("FiveM", "fivem.net"), ("Rockstar", "rockstargames.com"), ("Epic", "epicgames.com"), ("NVIDIA", "nvidia.com"), ("AMD", "amd.com"), ("Radeon", "amd.com"),
        ("Rufus", "rufus.ie"), ("Driver Uninstaller", "wagnardsoft.com"), ("WhoCrashed", "resplendence.com"), ("Chrome", "chrome.google.com"),
        ("Edge", "microsoftedge.microsoft.com"), ("Brave", "brave.com"), ("Firefox", "mozilla.org"), ("Spotify", "spotify.com"), ("Discord", "discord.com"),
        ("Steam", "steampowered.com"), ("Intel", "intel.com"), ("Realtek", "realtek.com"), ("Micro-Star", "msi.com"), ("ASUS", "asus.com"), ("Gigabyte", "gigabyte.com")
    ];

    // kafelek z logo programu; bez internetu zostaje zwykła ikona
    private static Border IconTile(string glyph, string title = "")
    {
        var icon = new FontIcon { Glyph = glyph, FontSize = 16 };
        var content = new Grid();
        content.Children.Add(icon);
        if (Logos.FirstOrDefault(l => title.Contains(l.Word, StringComparison.OrdinalIgnoreCase)).Domain is { } domain)
        {
            var logo = new Image { Width = 24, Height = 24, Source = new Microsoft.UI.Xaml.Media.Imaging.BitmapImage(new Uri($"https://www.google.com/s2/favicons?sz=64&domain={domain}")) };
            logo.ImageOpened += (_, _) => icon.Opacity = 0;
            content.Children.Add(logo);
        }
        return new Border
        {
            Width = 38, Height = 38, CornerRadius = new CornerRadius(11), VerticalAlignment = VerticalAlignment.Center,
            Background = Brush(30, 155, 123, 247), BorderBrush = Brush(60, 185, 164, 255), BorderThickness = new Thickness(1), Child = content
        };
    }

    // karty wjeżdżają od dołu jedna po drugiej
    private static async void Appear(UIElement element, int index)
    {
        element.Opacity = 0;
        element.Translation = new Vector3(0, 18, 0);
        element.OpacityTransition = new ScalarTransition { Duration = TimeSpan.FromMilliseconds(300) };
        element.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(300) };
        await Task.Delay(20 + Math.Min(index, 12) * 35);
        element.Opacity = 1;
        element.Translation = Vector3.Zero;
    }

    private static void Row(StackPanel section, string title, FrameworkElement control)
    {
        var row = new Grid { MinHeight = 44, ColumnSpacing = 14 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var text = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        text.Children.Add(Label(title, 14));
        if (About.TryGetValue(title, out var about)) text.Children.Add(Label(about, 12, 0.55));
        control.VerticalAlignment = VerticalAlignment.Center;
        Place(row, IconTile(RowGlyphs.GetValueOrDefault(title, "\uE713"), title), 0);
        Place(row, text, 1);
        Place(row, control, 2);
        var card = new Border { Style = (Style)Application.Current.Resources["GlassCard"], CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 10, 16, 10), Child = row };
        section.Children.Add(card);
        Appear(card, section.Children.Count - 1);
    }

    private Button Switch(string title, bool value, Action<bool> changed)
    {
        var on = value;
        var track = new Grid { Width = 44, Height = 24, CornerRadius = new CornerRadius(12) };
        var thumb = new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(Microsoft.UI.Colors.White), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(3, 0, 0, 0), TranslationTransition = new Vector3Transition() };
        track.Children.Add(thumb);
        void Draw()
        {
            track.Background = on ? new SolidColorBrush(AccentColor) : Brush(110, 120, 115, 135);
            thumb.Translation = new Vector3(on ? 20 : 0, 0, 0);
        }
        Draw();
        var button = new Button { Content = track, Padding = new Thickness(0), MinWidth = 0, MinHeight = 0, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(0) };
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
            HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(7), Width = 0,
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
            var button = new Button { Content = options[i], Height = 32, FontSize = 13, CornerRadius = new CornerRadius(7), Padding = new Thickness(14, 0, 14, 0), Background = Brush(0, 0, 0, 0), BorderThickness = new Thickness(0) };
            button.Click += (_, _) => { if (index == selected) return; selected = index; Draw(); changed(index); };
            buttons.Add(button);
            row.Children.Add(button);
        }
        row.SizeChanged += (_, _) => Draw();
        Draw();
        var layers = new Grid();
        layers.Children.Add(thumb);
        layers.Children.Add(row);
        return new Border { Tag = "tabs", Background = Brush(22, 255, 255, 255), CornerRadius = new CornerRadius(10), BorderBrush = Brush(35, 185, 196, 255), BorderThickness = new Thickness(1), Padding = new Thickness(3), Child = layers };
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
