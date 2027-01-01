using System.Numerics;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Markup;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using ZyrenHub.Core;
using Shapes = Microsoft.UI.Xaml.Shapes;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private readonly Dictionary<string, Button> _menu = new();

    private static readonly Dictionary<string, string> Icons = new()
    {
        ["gamemode"] = "M12,3 A9,9 0 1 0 12,21 A9,9 0 1 0 12,3 M10,8 L16,12 L10,16 Z",
        ["repairs"] = "M4,20 L13,11 M14,4 C11,6 12,12 18,12 L21,8 L17,7 L18,3 Z",
        ["backups"] = "M4,6 C4,3 20,3 20,6 V18 C20,21 4,21 4,18 Z M4,12 C4,15 20,15 20,12",
        ["resources"] = "M12,3 V15 M7,10 L12,15 L17,10 M4,20 H20",
        ["general"] = "M4,7 H20 M4,17 H20 M9,4 V10 M15,14 V20",
        ["apps"] = "M3,5 H21 V19 H3 Z M3,9 H21",
        ["network"] = "M3,9 C8,4 16,4 21,9 M6,13 C10,10 14,10 18,13 M12,18 V18.5",
        ["cleanup"] = "M14,3 L11,11 M7,11 H16 L18,21 H5 Z",
        ["friends"] = "M5,8 A4,4 0 1 0 13,8 A4,4 0 1 0 5,8 M2,20 C2,13 16,13 16,20 M17,5 C21,6 21,11 17,12 M19,15 C22,16 22,18 22,20",
        ["clicker"] = "M5,3 L19,12 L13,13 L16,20 L13,21 L10,14 L5,18 Z",
        ["dashboard"] = "M3,11 L12,3 L21,11 M5,10 V21 H19 V10",
        ["performance"] = "M3,12 H7 L10,4 L14,20 L17,12 H21",
        ["library"] = "M7,7 H17 C21,7 23,18 19,18 L15,15 H9 L5,18 C1,18 3,7 7,7 Z M8,10 V13 M6.5,11.5 H9.5",
        ["booster"] = "M13,2 L4,14 H11 L10,22 L20,9 H13 Z",
        ["benchmark"] = "M4,18 A9,9 0 1 1 20,18 M12,14 L16,9",
        ["hardware"] = "M7,7 H17 V17 H7 Z M10,3 V7 M14,3 V7 M10,17 V21 M14,17 V21 M3,10 H7 M3,14 H7 M17,10 H21 M17,14 H21",
        ["diagnostics"] = "M12,3 L20,6 V12 C20,17 16,20 12,21 C8,20 4,17 4,12 V6 Z M8.5,12 L11,14.5 L15.5,9.5",
        ["overlay"] = "M3,5 H21 V19 H3 Z M12,8 H18 V12 H12 Z",
        ["tools"] = "M4,7 H20 M4,17 H20 M9,4 V10 M15,14 V20",
        ["statistics"] = "M5,20 V12 M12,20 V4 M19,20 V9",
        ["discord"] = "M4,5 H20 V16 H11 L6,20 V16 H4 Z",
        ["settings"] = "M4,12 A8,8 0 1 0 20,12 A8,8 0 1 0 4,12 M9,12 A3,3 0 1 0 15,12 A3,3 0 1 0 9,12 M12,2 V4 M12,20 V22 M2,12 H4 M20,12 H22",
    };

    private static readonly Dictionary<string, string> Subtitles = new()
    {
        ["friends"] = "Kto gra i w co, wiadomości",
        ["clicker"] = "Automatyczne klikanie pod skrótem klawiszowym",
        ["dashboard"] = "Najważniejsze informacje o komputerze na żywo",
        ["performance"] = "Pomiar FPS i płynności w grach",
        ["library"] = "Wszystkie gry w jednym miejscu",
        ["booster"] = "Przygotuj system przed rozgrywką",
        ["benchmark"] = "Sprawdź, na co stać Twój komputer",
        ["hardware"] = "Podzespoły i czujniki",
        ["diagnostics"] = "Sprawdzanie stanu systemu",
        ["overlay"] = "Statystyki widoczne podczas gry",
        ["tools"] = "Przydatne narzędzia",
        ["statistics"] = "Twój czas gry",
        ["discord"] = "Status gry na Twoim profilu",
        ["settings"] = "Dopasuj aplikację do siebie",
    };

    private static SolidColorBrush Brush(byte a, byte r, byte g, byte b) => new(Windows.UI.Color.FromArgb(a, r, g, b));
    private static Windows.UI.Color AccentColor => (Windows.UI.Color)Application.Current.Resources["SystemAccentColor"];

    private static UIElement Icon(string id) => new Viewbox
    {
        Width = 18, Height = 18,
        Child = new Shapes.Path
        {
            Width = 24, Height = 24, StrokeThickness = 1.8, Stroke = new SolidColorBrush(AccentColor),
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            Data = (Geometry)XamlBindingHelper.ConvertValue(typeof(Geometry), Icons[id])
        }
    };

    // uniesienie elementu po najechaniu myszą
    private static void Lift(UIElement element, float x, float y)
    {
        element.TranslationTransition = new Vector3Transition();
        element.PointerEntered += (_, _) => element.Translation = new Vector3(x, y, 0);
        element.PointerExited += (_, _) => element.Translation = Vector3.Zero;
    }

    // górne menu w formie pigułek
    private static readonly Windows.UI.Color Ink = Windows.UI.Color.FromArgb(255, 222, 219, 232), Dark = Windows.UI.Color.FromArgb(255, 255, 255, 255);
    private readonly Dictionary<string, (Shapes.Path Icon, TextBlock Text)> _menuInk = new();

    // jednobarwne menu; wybrana pozycja to jasna pigułka z ciemnym napisem
    private void BuildMenu()
    {
        Pill.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(320) };
        SearchButton.Click += (_, _) => ShowSearch();
        Group(("gamemode", "Tryb gry"));
        Group(("dashboard", "Start"), ("repairs", "Naprawy"), ("backups", "Kopie"), ("resources", "Zasoby"));
        Group(("general", "Ogólne"), ("apps", "Aplikacje"), ("network", "Sieć"), ("cleanup", "Sprzątanie"), ("booster", "Boost"));
        Group(("library", "Gry"), ("friends", "Znajomi"), ("statistics", "Statystyki"), ("clicker", "Klikacz"), ("hardware", "Sprzęt"), ("settings", "Ustawienia"));
        Menu.SizeChanged += (_, _) => MovePill();
        var exit = new Button { Content = "⏻  Wyjdź", Foreground = Brush(255, 232, 110, 120), Background = Brush(0, 0, 0, 0), BorderThickness = new Thickness(0), Margin = new Thickness(6, 10, 0, 0) };
        exit.Click += (_, _) => { _exiting = true; Close(); };
        Menu.Children.Add(exit);
    }

    private void Group(params (string Id, string Title)[] items)
    {
        if (_menu.Count > 0)
            Menu.Children.Add(new Shapes.Rectangle { Height = 1, Fill = Brush(28, 255, 255, 255), Margin = new Thickness(18, 10, 18, 10) });
        foreach (var (id, title) in items)
        {
            var glyph = (Viewbox)Icon(id);
            var path = (Shapes.Path)glyph.Child;
            path.Stroke = new SolidColorBrush(Ink);
            path.StrokeThickness = 1.6;
            glyph.Width = glyph.Height = 15;
            var text = new TextBlock { Text = title, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Ink) };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(glyph);
            row.Children.Add(text);
            var button = new Button
            {
                Content = row, Height = 34, Padding = new Thickness(12, 0, 8, 0), CornerRadius = new CornerRadius(8),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brush(0, 0, 0, 0), BorderThickness = new Thickness(0)
            };
            button.Click += (_, _) => Navigate(id);
            Springy(button);
            _menu[id] = button;
            _menuInk[id] = (path, text);
            Menu.Children.Add(button);
        }
    }

    // lekkie „wciśnięcie” jak w iOS
    private static void Springy(FrameworkElement element)
    {
        element.ScaleTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(160) };
        element.SizeChanged += (_, e) => element.CenterPoint = new Vector3((float)e.NewSize.Width / 2, (float)e.NewSize.Height / 2, 0);
        void Release(object sender, Microsoft.UI.Xaml.Input.PointerRoutedEventArgs e) => element.Scale = Vector3.One;
        element.AddHandler(UIElement.PointerPressedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler((_, _) => element.Scale = new Vector3(0.95f, 0.95f, 1)), true);
        element.AddHandler(UIElement.PointerReleasedEvent, new Microsoft.UI.Xaml.Input.PointerEventHandler(Release), true);
        element.PointerExited += Release;
    }

    private string _highlighted = "";

    private void Highlight(string id)
    {
        _highlighted = id;
        foreach (var (key, ink) in _menuInk)
        {
            var color = new SolidColorBrush(key == id ? Dark : Ink);
            ink.Icon.Stroke = new SolidColorBrush(key == id ? Windows.UI.Color.FromArgb(255, 156, 136, 255) : Ink);
            ink.Text.Foreground = color;
            ink.Text.FontWeight = key == id ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal;
        }
        if (Icons.ContainsKey(id)) HeaderIcon.Child = Icon(id);
        MovePill();
    }

    // zaznaczenie płynnie przesuwa się do wybranej pozycji
    private void MovePill()
    {
        if (!_menu.TryGetValue(_highlighted, out var button) || button.ActualHeight == 0) return;
        var point = button.TransformToVisual(Menu).TransformPoint(new Windows.Foundation.Point(0, 0));
        Pill.Translation = new Vector3(0, (float)point.Y, 0);
    }
}
