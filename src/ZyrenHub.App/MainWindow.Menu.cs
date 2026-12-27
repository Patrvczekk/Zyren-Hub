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
    // boczne menu w grupach, z kolorowymi ikonami jak w ustawieniach iPhone'a
    private void BuildMenu()
    {
        Pill.TranslationTransition = new Vector3Transition { Duration = TimeSpan.FromMilliseconds(320) };
        Group("GŁÓWNE", ("dashboard", "Pulpit", 0xFF8B5CF6), ("library", "Gry", 0xFFEC4899), ("friends", "Znajomi", 0xFF22C55E));
        Group("GRANIE", ("statistics", "Statystyki", 0xFFF59E0B), ("booster", "Boost", 0xFFEF4444), ("clicker", "Klikacz", 0xFF06B6D4));
        Group("SYSTEM", ("hardware", "Sprzęt", 0xFF3B82F6), ("settings", "Ustawienia", 0xFF6B7280));
        Menu.SizeChanged += (_, _) => MovePill();
    }

    private void Group(string title, params (string Id, string Title, uint Color)[] items)
    {
        Menu.Children.Add(new TextBlock { Text = title, FontSize = 11, CharacterSpacing = 100, Opacity = 0.45, Margin = new Thickness(12, Menu.Children.Count == 0 ? 6 : 18, 0, 4) });
        foreach (var (id, text, color) in items)
        {
            var glyph = (Viewbox)Icon(id);
            ((Shapes.Path)glyph.Child).Stroke = Brush(255, 255, 255, 255);
            glyph.Width = glyph.Height = 17;
            var badge = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Child = glyph,
                Background = Brush(255, (byte)(color >> 16), (byte)(color >> 8), (byte)color)
            };
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(badge);
            row.Children.Add(new TextBlock { Text = text, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            var button = new Button
            {
                Content = row, Height = 44, Padding = new Thickness(8, 0, 8, 0), CornerRadius = new CornerRadius(16),
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brush(0, 0, 0, 0), BorderThickness = new Thickness(0)
            };
            button.Click += (_, _) => Navigate(id);
            Springy(button);
            _menu[id] = button;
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
