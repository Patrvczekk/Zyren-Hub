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

    private void BuildMenu()
    {
        var logo = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(8, 6, 0, 8) };
        logo.Children.Add(new Image { Width = 36, Height = 36, Source = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "logo.png"))) });
        logo.Children.Add(new TextBlock { Text = "Zyren Hub", FontSize = 18, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
        Menu.Children.Add(logo);
        Group("PRZEGLĄD", "dashboard", "performance", "hardware", "statistics");
        Group("GRANIE", "library", "booster", "overlay", "benchmark");
        Group("SYSTEM", "diagnostics", "tools", "discord", "settings");
    }

    private void Group(string title, params string[] ids)
    {
        Menu.Children.Add(new TextBlock { Text = title, FontSize = 11, CharacterSpacing = 120, Opacity = 0.5, Margin = new Thickness(12, 14, 0, 4) });
        foreach (var id in ids)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            row.Children.Add(Icon(id));
            row.Children.Add(new TextBlock { Text = ModuleCatalog.Find(id).Title });
            var button = new Button
            {
                Content = row, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Background = Brush(0, 0, 0, 0), BorderBrush = Brush(0, 0, 0, 0), MinHeight = 40
            };
            button.Click += (_, _) => Navigate(id);
            Lift(button, 4, 0);
            _menu[id] = button;
            Menu.Children.Add(button);
        }
    }

    private void Highlight(string id)
    {
        var accent = AccentColor;
        foreach (var (key, button) in _menu)
        {
            button.Background = key == id ? Brush(70, accent.R, accent.G, accent.B) : Brush(0, 0, 0, 0);
            button.BorderBrush = key == id ? Brush(130, accent.R, accent.G, accent.B) : Brush(0, 0, 0, 0);
        }
    }
}
