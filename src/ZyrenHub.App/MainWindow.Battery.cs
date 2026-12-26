using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Serilog;
using Windows.Devices.Enumeration;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private const string BatteryProperty = "{104EA319-6EE2-4701-BD47-8DDBF425BBE5} 2";
    private readonly DispatcherTimer _widgetTimer = new() { Interval = TimeSpan.FromSeconds(30) };
    private readonly Dictionary<string, (DateTime Time, int Percent)> _batteryStart = new();
    private List<(string Name, int Percent, string Left)> _batteries = new();
    private Window? _widget;

    [StructLayout(LayoutKind.Sequential)] private struct Area { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Area area);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);

    private async void StartBatteryWidget()
    {
        _widgetTimer.Tick += async (_, _) => await UpdateBatteriesAsync();
        _widgetTimer.Start();
        await UpdateBatteriesAsync();
    }

    private async Task UpdateBatteriesAsync()
    {
        try
        {
            var devices = await DeviceInformation.FindAllAsync("", [BatteryProperty], DeviceInformationKind.Device);
            var list = new List<(string, int, string)>();
            foreach (var device in devices)
            {
                if (!device.Properties.TryGetValue(BatteryProperty, out var raw) || raw is not byte percent || percent > 100) continue;
                if (!_batteryStart.TryGetValue(device.Id, out var start) || percent > start.Percent)
                    _batteryStart[device.Id] = start = (DateTime.UtcNow, percent);
                // czas szacowany z tempa rozładowania od pierwszego odczytu
                var left = "liczę czas…";
                if (start.Percent - percent >= 2)
                {
                    var hours = (DateTime.UtcNow - start.Time).TotalHours / (start.Percent - percent) * percent;
                    left = $"ok. {(int)hours} h {(int)(hours * 60 % 60)} min";
                }
                list.Add((device.Name, percent, left));
            }
            _batteries = list.DistinctBy(d => d.Item1).ToList();
            DrawWidget();
        }
        catch (Exception ex) { Log.Warning(ex, "Baterie urządzeń"); }
    }

    private void DrawWidget()
    {
        if (!_settings.BatteryWidget || _batteries.Count == 0) { _widget?.Close(); _widget = null; return; }
        if (_widget is null)
        {
            _widget = new Window { SystemBackdrop = new DesktopAcrylicBackdrop() };
            var presenter = OverlappedPresenter.CreateForContextMenu();
            presenter.IsAlwaysOnTop = true;
            _widget.AppWindow.SetPresenter(presenter);
            _widget.AppWindow.IsShownInSwitchers = false;
        }
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Padding = new Thickness(12, 0, 12, 0), RequestedTheme = ElementTheme.Dark, Background = Brush(220, 14, 11, 22) };
        foreach (var device in _batteries.Take(3))
        {
            var item = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Width = 130 };
            var name = Label($"{device.Percent} %  {device.Name}", 12);
            name.TextWrapping = TextWrapping.NoWrap;
            name.TextTrimming = TextTrimming.CharacterEllipsis;
            item.Children.Add(name);
            item.Children.Add(Label(device.Left, 10, 0.6));
            ToolTipService.SetToolTip(item, $"{device.Name}: {device.Percent} %, {device.Left}");
            row.Children.Add(item);
        }
        _widget.Content = row;

        var handle = WinRT.Interop.WindowNative.GetWindowHandle(_widget);
        var scale = GetDpiForWindow(handle) / 96.0;
        var count = Math.Min(_batteries.Count, 3);
        int width = (int)((count * 146 + 12) * scale), height = (int)(40 * scale);
        var screen = DisplayArea.Primary;
        var x = screen.OuterBounds.X + screen.OuterBounds.Width - width - (int)(360 * scale);
        var y = screen.OuterBounds.Y + screen.OuterBounds.Height - height - (int)(4 * scale);
        // tuż po lewej od zasobnika, jeśli uda się go znaleźć
        var notify = FindWindowEx(FindWindow("Shell_TrayWnd"), 0, "TrayNotifyWnd", null);
        if (notify != 0 && GetWindowRect(notify, out var tray)) (x, y) = (tray.Left - width - 8, tray.Top + (tray.Bottom - tray.Top - height) / 2);
        _widget.AppWindow.Show(false);
        SetWindowPos(handle, -1, x, y, width, height, 0x10);
    }

    private static nint FindWindow(string name) => FindWindowEx(0, 0, name, null);
}
