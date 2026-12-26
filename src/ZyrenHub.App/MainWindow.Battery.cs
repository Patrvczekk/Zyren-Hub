using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Win32;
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
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetStyle(nint window, int index, nint value);

    private async void StartBatteryWidget()
    {
        _widgetTimer.Tick += async (_, _) => await UpdateBatteriesAsync();
        _widgetTimer.Start();
        await UpdateBatteriesAsync();
    }

    private async Task UpdateBatteriesAsync()
    {
        var found = new List<(string Id, string Name, int Percent)>();
        try
        {
            // Bluetooth i inne urządzenia, które podają baterię samemu Windows
            var devices = await DeviceInformation.FindAllAsync("", [BatteryProperty], DeviceInformationKind.Device);
            foreach (var device in devices)
                if (device.Properties.TryGetValue(BatteryProperty, out var raw) && raw is byte percent && percent <= 100)
                    found.Add((device.Id, device.Name, percent));
        }
        catch (Exception ex) { Log.Warning(ex, "Baterie urządzeń"); }
        try { found.AddRange(await LogitechBatteriesAsync()); }
        catch (Exception ex) { Log.Debug(ex, "G HUB niedostępny"); }

        var list = new List<(string, int, string)>();
        foreach (var (id, name, percent) in found.DistinctBy(d => d.Name))
        {
            if (!_batteryStart.TryGetValue(id, out var start) || percent > start.Percent)
                _batteryStart[id] = start = (DateTime.UtcNow, percent);
            // czas szacowany z tempa rozładowania od pierwszego odczytu
            var left = "liczę czas…";
            if (start.Percent - percent >= 2)
            {
                var hours = (DateTime.UtcNow - start.Time).TotalHours / (start.Percent - percent) * percent;
                left = $"ok. {(int)hours} h {(int)(hours * 60 % 60)} min";
            }
            list.Add((name, percent, left));
        }
        _batteries = list;
        try { DrawWidget(); }
        catch (Exception ex) { Log.Warning(ex, "Widżet baterii"); }
    }

    // myszy, klawiatury i słuchawki Logitech z odbiornikiem USB: lokalne (nieoficjalne) API G HUB
    private static async Task<List<(string, string, int)>> LogitechBatteriesAsync()
    {
        var result = new List<(string, string, int)>();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var socket = new ClientWebSocket();
        socket.Options.AddSubProtocol("json");
        socket.Options.SetRequestHeader("Origin", "file://");
        await socket.ConnectAsync(new Uri("ws://localhost:9010"), limit.Token);

        async Task<JsonElement?> Ask(string path)
        {
            var request = JsonSerializer.Serialize(new { msgId = "", verb = "GET", path });
            await socket.SendAsync(Encoding.UTF8.GetBytes(request), WebSocketMessageType.Text, true, limit.Token);
            var buffer = new byte[16384];
            // G HUB wysyła też własne komunikaty, więc czekamy na odpowiedź z naszą ścieżką
            for (var attempt = 0; attempt < 20; attempt++)
            {
                using var message = new MemoryStream();
                WebSocketReceiveResult part;
                do
                {
                    part = await socket.ReceiveAsync(new ArraySegment<byte>(buffer), limit.Token);
                    message.Write(buffer, 0, part.Count);
                } while (!part.EndOfMessage);
                using var doc = JsonDocument.Parse(message.ToArray());
                if (!doc.RootElement.TryGetProperty("path", out var answer) || answer.GetString() != path) continue;
                return doc.RootElement.TryGetProperty("payload", out var payload) ? payload.Clone() : null;
            }
            return null;
        }

        if (await Ask("/devices/list") is not { } list || !list.TryGetProperty("deviceInfos", out var devices)) return result;
        foreach (var device in devices.EnumerateArray())
        {
            var id = device.GetProperty("id").GetString()!;
            if (await Ask($"/battery/{id}/state") is { } state && state.TryGetProperty("percentage", out var percent))
                result.Add((id, device.TryGetProperty("extendedDisplayName", out var name) ? name.GetString() ?? id : id, (int)percent.GetDouble()));
        }
        return result;
    }

    private void CloseWidget()
    {
        if (_widget is null) return;
        _widget.Close();
        _widget = null;
    }

    // widżet leży na pasku zadań, tam gdzie Windows pokazuje pogodę
    private void DrawWidget()
    {
        if (!_settings.BatteryWidget || _batteries.Count == 0) { CloseWidget(); return; }
        var taskbar = FindWindowEx(0, 0, "Shell_TrayWnd", null);
        if (taskbar == 0 || !GetWindowRect(taskbar, out var bar)) return;
        var created = _widget is null;
        if (_widget is null)
        {
            _widget = new Window();
            var presenter = OverlappedPresenter.CreateForContextMenu();
            presenter.IsAlwaysOnTop = true;
            _widget.AppWindow.SetPresenter(presenter);
            _widget.AppWindow.IsShownInSwitchers = false;
        }

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Padding = new Thickness(10, 0, 10, 0), RequestedTheme = ElementTheme.Dark, Background = Brush(255, 30, 26, 42) };
        foreach (var device in _batteries.Take(2))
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
        var scale = GetDpiForWindow(taskbar) / 96.0;
        var count = Math.Min(_batteries.Count, 2);
        int width = (int)((count * 144 + 8) * scale), height = (int)(40 * scale);
        using var explorer = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
        // obok pogody, a przy ikonach wyrównanych do lewej obok zasobnika
        var x = (int)((explorer?.GetValue("TaskbarDa") is 0 ? 8 : 180) * scale);
        if (explorer?.GetValue("TaskbarAl") is 0
            && FindWindowEx(taskbar, 0, "TrayNotifyWnd", null) is var notify && notify != 0 && GetWindowRect(notify, out var tray))
            x = tray.Left - bar.Left - width - 8;
        // -8 = GWLP_HWNDPARENT (właściciel): okno należące do paska nie chowa się pod nim po kliknięciu
        if (created)
        {
            SetStyle(handle, -8, taskbar);
            var round = 2;
            DwmSetWindowAttribute(handle, 33, ref round, sizeof(int));
        }
        var left = bar.Left + x;
        var top = bar.Top + (bar.Bottom - bar.Top - height) / 2;
        _widget.AppWindow.Show(false);
        var placed = SetWindowPos(handle, -1, left, top, width, height, 0x10 | 0x40);
        if (created) Log.Information("Widżet baterii: {Left},{Top} {Width}x{Height}, ustawiony: {Placed}", left, top, width, height, placed);
    }
}
