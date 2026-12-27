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
        foreach (var (id, title) in new[] { ("dashboard", "Pulpit"), ("library", "Gry"), ("statistics", "Statystyki"), ("booster", "Boost"), ("clicker", "Klikacz"), ("hardware", "Sprzęt"), ("settings", "Ustawienia") })
            items.Add((title, "Strona", () => { AppWindow.Show(); BringToFront(); Navigate(id); }));

        var box = new TextBox { PlaceholderText = "Szukaj gry lub strony…", FontSize = 20, MaxWidth = 600, HorizontalAlignment = HorizontalAlignment.Stretch };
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
                var line = new Grid();
                line.Children.Add(Label(item.Title, 15));
                var kind = Label(item.Kind, 12, 0.5);
                kind.HorizontalAlignment = HorizontalAlignment.Right;
                line.Children.Add(kind);
                var button = new Button
                {
                    Content = line, Height = 42, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(0),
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
                .OrderByDescending(i => i.Title.StartsWith(box.Text.Trim(), StringComparison.CurrentCultureIgnoreCase)).Take(7));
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

        var panel = new StackPanel { Padding = new Thickness(16), Spacing = 10, RequestedTheme = ElementTheme.Dark, Background = Brush(225, 14, 11, 22) };
        panel.Children.Add(box);
        panel.Children.Add(results);
        window.Content = panel;
        Filter();

        var presenter = OverlappedPresenter.CreateForContextMenu();
        presenter.IsAlwaysOnTop = true;
        window.AppWindow.SetPresenter(presenter);
        window.AppWindow.IsShownInSwitchers = false;
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(window);
        var scale = GetDpiForWindow(handle) / 96.0;
        int width = (int)(560 * scale), height = (int)(410 * scale);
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
