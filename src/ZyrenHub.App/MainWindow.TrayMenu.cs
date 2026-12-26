using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private Window? _trayMenu;

    [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] private static extern bool Foreground(nint window);
    [DllImport("user32.dll")] private static extern uint GetDpiForWindow(nint window);

    private void ShowTrayMenu(int x, int y)
    {
        _trayMenu?.Close();
        var menu = _trayMenu = new Window { SystemBackdrop = new DesktopAcrylicBackdrop() };
        var list = new StackPanel { Padding = new Thickness(10), Spacing = 4, RequestedTheme = ElementTheme.Dark, Background = Brush(210, 14, 11, 22) };
        var title = Label("ZYREN HUB", 11, 0.5);
        title.Margin = new Thickness(12, 4, 0, 6);
        list.Children.Add(title);

        void Item(string text, Action run)
        {
            var button = new Button
            {
                Content = text, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Height = 40, CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(0), Background = Brush(0, 0, 0, 0)
            };
            button.Click += (_, _) => { menu.Close(); run(); };
            list.Children.Add(button);
        }
        void Open(string id) { AppWindow.Show(); Activate(); if (id != "") Navigate(id); }
        Item("Otwórz Zyren Hub", () => Open(""));
        Item("Gry", () => Open("library"));
        Item("Boost", () => Open("booster"));
        Item("Ustawienia", () => Open("settings"));
        Item("Zakończ", () => { _exiting = true; Close(); });
        menu.Content = list;

        var presenter = OverlappedPresenter.CreateForContextMenu();
        presenter.IsAlwaysOnTop = true;
        menu.AppWindow.SetPresenter(presenter);
        menu.AppWindow.IsShownInSwitchers = false;
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(menu);
        var scale = GetDpiForWindow(handle) / 96.0;
        int width = (int)(230 * scale), height = (int)(262 * scale);
        // nad kursorem, ale nie poza ekranem
        var area = DisplayArea.GetFromPoint(new Windows.Graphics.PointInt32(x, y), DisplayAreaFallback.Primary).WorkArea;
        menu.AppWindow.MoveAndResize(new Windows.Graphics.RectInt32(
            Math.Clamp(x - width / 2, area.X, area.X + area.Width - width), Math.Clamp(y - height, area.Y, area.Y + area.Height - height), width, height));
        var round = 2;
        DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
        menu.Activated += (_, e) => { if (e.WindowActivationState == WindowActivationState.Deactivated) menu.Close(); };
        menu.Closed += (_, _) => { if (_trayMenu == menu) _trayMenu = null; };
        menu.Activate();
        Foreground(handle);
    }
}
