using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Serilog;
using Windows.System;
using ZyrenHub.Core;
using ZyrenHub.Games;

namespace ZyrenHub.App;

// szybkie wyszukiwanie w stylu Spotlight: gry i strony aplikacji
public sealed partial class MainWindow
{
    private Window? _search;

    private void ShowSearch()
    {
        if (_search is not null) { _search.Close(); return; }
        var window = _search = new Window { SystemBackdrop = new DesktopAcrylicBackdrop() };
        var open = true;

        var items = new List<(string Title, string Kind, Action Run)>();
        foreach (var game in _games.Where(g => !_settings.HiddenGames.Contains(g.Id)))
        {
            var target = Launch.Target(game);
            items.Add((game.Name, target is null ? "Gra · otwórz profil" : "Gra · uruchom", () =>
            {
                if (target is not null) OpenAsUser(target);
                else { AppWindow.Show(); BringToFront(); Navigate("library"); ShowGame(game); }
            }));
        }
        foreach (var (id, title) in new[] { ("dashboard", "Start"), ("gamemode", "Tryb gry"), ("repairs", "Naprawy"), ("backups", "Kopie"), ("resources", "Zasoby"), ("general", "Ogólne"),
            ("apps", "Aplikacje"), ("network", "Sieć"), ("cleanup", "Sprzątanie"), ("booster", "Boost"), ("library", "Gry"), ("friends", "Znajomi"), ("statistics", "Statystyki"), ("clicker", "Klikacz"), ("hardware", "Sprzęt"), ("settings", "Ustawienia") })
            items.Add((title, "Strona", () => { AppWindow.Show(); BringToFront(); Navigate(id); }));

        var box = new TextBox { PlaceholderText = "⌕  Szukaj gier, zakładek i ustawień", FontSize = 16, MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Stretch };
        var results = new StackPanel { Spacing = 2 };
        var shown = new List<(string Title, string Kind, Action Run)>();
        var selected = 0;

        void Run(Action action)
        {
            if (!open) return;
            open = false;
            window.Close();
            try { action(); }
            catch (Exception ex) { Log.Error(ex, "Wyszukiwanie"); }
        }
        void Draw()
        {
            results.Children.Clear();
            for (var i = 0; i < shown.Count; i++)
            {
                var item = shown[i];
                var line = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
                line.Children.Add(IconTile(item.Kind == "Strona" ? "\uE8A5" : "\uE7FC", item.Title));
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(Label(item.Title, 14));
                text.Children.Add(Label(item.Kind, 11, 0.5));
                line.Children.Add(text);
                var button = new Button
                {
                    Content = line, Height = 52, Padding = new Thickness(8, 0, 8, 0), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                    CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(0),
                    Background = i == selected ? Brush(110, AccentColor.R, AccentColor.G, AccentColor.B) : Brush(0, 0, 0, 0)
                };
                button.Click += (_, _) => Run(item.Run);
                results.Children.Add(button);
            }
        }
        void Filter()
        {
            shown.Clear();
            shown.AddRange(items.Where(i => i.Title.Contains(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase))
                .OrderByDescending(i => i.Title.StartsWith(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).Take(5));
            selected = 0;
            Draw();
        }
        box.TextChanged += (_, _) => Filter();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == VirtualKey.Escape) { open = false; window.Close(); }
            else if (e.Key == VirtualKey.Enter && shown.Count > 0) Run(shown[selected].Run);
            else if (e.Key is VirtualKey.Down or VirtualKey.Up && shown.Count > 0)
            {
                selected = (selected + (e.Key == VirtualKey.Down ? 1 : shown.Count - 1)) % shown.Count;
                Draw();
            }
            else return;
            e.Handled = true;
        };

        var panel = new StackPanel { Padding = new Thickness(16), Spacing = 10, RequestedTheme = ElementTheme.Dark, Background = Brush(245, 9, 11, 30), BorderBrush = Brush(90, 106, 77, 245), BorderThickness = new Thickness(1) };
        panel.Children.Add(box);
        panel.Children.Add(results);
        panel.Children.Add(Label("↑ ↓ wybór     ↵ otwórz     Esc zamknij", 11, 0.45));
        window.Content = panel;
        Filter();

        var presenter = OverlappedPresenter.CreateForContextMenu();
        presenter.IsAlwaysOnTop = true;
        window.AppWindow.SetPresenter(presenter);
        window.AppWindow.IsShownInSwitchers = false;
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var scale = GetDpiForWindow(handle) / 96.0;
        int width = (int)(560 * scale), height = (int)(440 * scale);
        var area = DisplayArea.Primary.WorkArea;
        window.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(area.X + (area.Width - width) / 2, area.Y + area.Height / 5, width, height));
        var round = 2;
        DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
        window.Activated += (_, e) => { if (open && e.WindowActivationState == WindowActivationState.Deactivated) window.Close(); };
        window.Closed += (_, _) => { open = false; if (_search == window) _search = null; };
        window.Activate();
        Foreground(handle);
        box.Loaded += (_, _) => { if (open) box.Focus(FocusState.Programmatic); };
    }
}
