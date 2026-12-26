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
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly Dictionary<string, double> _hubHours = new();
    private uint _barColor;
    private Area _place;

    [DllImport("user32.dll")] private static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int length);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern uint GetPixel(nint dc, int x, int y);

    [StructLayout(LayoutKind.Sequential)] private struct Area { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern nint FindWindowEx(nint parent, nint after, string name, string? title);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Area area);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetStyle(nint window, int index, nint value);

    private async void StartBatteryWidget()
    {
        _widgetTimer.Tick += async (_, _) => await UpdateBatteriesAsync();
        _widgetTimer.Start();
        _watch.Tick += (_, _) => WatchTaskbar();
        _watch.Start();
        try
        {
            var saved = System.IO.Path.Combine(App.DataDir, "batteries.json");
            if (File.Exists(saved))
                foreach (var (id, value) in JsonSerializer.Deserialize<Dictionary<string, BatteryStart>>(File.ReadAllText(saved))!)
                    _batteryStart[id] = (value.Time, value.Percent);
        }
        catch (Exception ex) { Log.Warning(ex, "Historia baterii"); }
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
            // najpierw dane z G HUB, potem zmierzone tempo, na końcu czas podany przez producenta
            double? hours = _hubHours.TryGetValue(id, out var given) ? given : null;
            if (hours is null && start.Percent - percent >= 2)
                hours = (DateTime.UtcNow - start.Time).TotalHours / (start.Percent - percent) * percent;
            var rated = Rated.FirstOrDefault(r => name.Contains(r.Model, StringComparison.OrdinalIgnoreCase)).Hours;
            if (hours is null && rated > 0) hours = rated * percent / 100.0;
            var left = hours is double h ? $"ok. {Math.Max(1, (int)h)} h" : "liczę czas…";
            list.Add((name, percent, left));
        }
        _batteries = list;
        try
        {
            File.WriteAllText(System.IO.Path.Combine(App.DataDir, "batteries.json"),
                JsonSerializer.Serialize(_batteryStart.ToDictionary(p => p.Key, p => new BatteryStart(p.Value.Time, p.Value.Percent))));
        }
        catch (Exception ex) { Log.Warning(ex, "Historia baterii"); }
        try { DrawWidget(); }
        catch (Exception ex) { Log.Warning(ex, "Widżet baterii"); }
    }

    // myszy, klawiatury i słuchawki Logitech z odbiornikiem USB: lokalne (nieoficjalne) API G HUB
    private async Task<List<(string, string, int)>> LogitechBatteriesAsync()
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
            var answer = await Ask($"/battery/{id}/state");
            if (answer is { } raw && !_hubHours.ContainsKey(id)) Log.Information("Bateria z G HUB: {Data}", raw.GetRawText());
            if (answer is { } info && info.TryGetProperty("mileage", out var mileage) && mileage.ValueKind == JsonValueKind.Number && mileage.GetDouble() > 0)
                _hubHours[id] = mileage.GetDouble();
            if (answer is { } state && state.TryGetProperty("percentage", out var percent))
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

    private sealed record BatteryStart(DateTime Time, int Percent);

    // godziny pracy według producenta, używane zanim zmierzymy własne tempo
    private static readonly (string Model, int Hours)[] Rated =
        [("SUPERLIGHT 2", 95), ("SUPERLIGHT", 70), ("G305", 250), ("G502 LIGHTSPEED", 60), ("G PRO WIRELESS", 60)];

    // chowamy widżet w grach na pełnym ekranie i gdy pasek jest ukryty
    private void WatchTaskbar()
    {
        if (_widget is null) return;
        var taskbar = FindWindowEx(0, 0, "Shell_TrayWnd", null);
        if (taskbar == 0 || !GetWindowRect(taskbar, out var bar)) return;
        var screen = DisplayArea.Primary.OuterBounds;
        var hidden = bar.Top >= screen.Y + screen.Height - 8;

        var front = GetForegroundWindow();
        var name = new StringBuilder(64);
        GetClassName(front, name, name.Capacity);
        if (name.ToString() is not ("Progman" or "WorkerW" or "Shell_TrayWnd") && !IsZoomed(front) && GetWindowRect(front, out var r))
            hidden |= r.Left <= screen.X && r.Top <= screen.Y && r.Right >= screen.X + screen.Width && r.Bottom >= screen.Y + screen.Height;

        if (hidden) { if (_widget.AppWindow.IsVisible) _widget.AppWindow.Hide(); return; }
        if (!_widget.AppWindow.IsVisible) _widget.AppWindow.Show(false);
        if (SampleBar() != _barColor) DrawWidget();
    }

    // kolor paska odczytany tuż obok widżetu, więc pasuje do każdego motywu
    private uint SampleBar()
    {
        var dc = GetDC(0);
        var color = GetPixel(dc, _place.Left - 4, (_place.Top + _place.Bottom) / 2);
        ReleaseDC(0, dc);
        return color == 0xFFFFFFFF ? 0x00201E1E : color;
    }

    private static string DeviceIcon(string name)
    {
        bool Has(params string[] words) => words.Any(w => name.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (Has("mouse", "mysz", "superlight", "G305", "G502")) return "M7,9 C7,5 9,3 12,3 C15,3 17,5 17,9 V15 C17,19 15,21 12,21 C9,21 7,19 7,15 Z M12,7 V10";
        if (Has("keyboard", "klawiat", "keys")) return "M3,7 H21 V17 H3 Z M7,10 H8 M11,10 H13 M16,10 H17 M8,14 H16";
        if (Has("head", "buds", "airpods", "słuchaw", "WH-")) return "M4,14 V12 C4,7 8,4 12,4 C16,4 20,7 20,12 V14 M4,13 H7 V19 H4 Z M17,13 H20 V19 H17 Z";
        if (Has("controller", "gamepad", "xbox", "dualsense", "kontroler")) return Icons["library"];
        return "M7,7 L17,17 L12,21 V3 L17,7 L7,17";
    }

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
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(_widget);
        var scale = GetDpiForWindow(taskbar) / 96.0;
        var count = Math.Min(_batteries.Count, 3);
        int width = (int)(count * 92 * scale), height = (int)(40 * scale);
        using var explorer = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
        // obok pogody, a przy ikonach wyrównanych do lewej obok zasobnika
        var x = (int)((explorer?.GetValue("TaskbarDa") is 0 ? 8 : 180) * scale);
        if (explorer?.GetValue("TaskbarAl") is 0
            && FindWindowEx(taskbar, 0, "TrayNotifyWnd", null) is var notify && notify != 0 && GetWindowRect(notify, out var tray))
            x = tray.Left - bar.Left - width - 8;
        var left = bar.Left + x;
        var top = bar.Top + (bar.Bottom - bar.Top - height) / 2;
        _place = new Area { Left = left, Top = top, Right = left + width, Bottom = top + height };

        _barColor = SampleBar();
        byte r = (byte)_barColor, g = (byte)(_barColor >> 8), b = (byte)(_barColor >> 16);
        var light = 0.299 * r + 0.587 * g + 0.114 * b > 140;
        var ink = light ? Brush(255, 20, 20, 24) : Brush(255, 244, 242, 250);
        var row = new StackPanel { Orientation = Orientation.Horizontal, RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark, Background = Brush(255, r, g, b) };
        foreach (var device in _batteries.Take(3))
        {
            var level = device.Percent > 35 ? Brush(255, 76, 201, 120) : device.Percent > 15 ? Brush(255, 240, 180, 60) : Brush(255, 240, 80, 90);
            var icon = new Viewbox
            {
                Width = 22, Height = 22, VerticalAlignment = VerticalAlignment.Center,
                Child = new Microsoft.UI.Xaml.Shapes.Path
                {
                    Width = 24, Height = 24, Stroke = ink, StrokeThickness = 1.6,
                    Data = (Microsoft.UI.Xaml.Media.Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Microsoft.UI.Xaml.Media.Geometry), DeviceIcon(device.Name))
                }
            };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
            var percent = Label($"{device.Percent}%", 12);
            percent.Foreground = ink;
            text.Children.Add(percent);
            var track = new Grid { Width = 40, Height = 3, CornerRadius = new CornerRadius(2), Background = Brush(70, 128, 128, 128) };
            track.Children.Add(new Border { Width = 40 * device.Percent / 100.0, HorizontalAlignment = HorizontalAlignment.Left, Background = level });
            text.Children.Add(track);
            var time = Label(device.Left, 10, 0.65);
            time.Foreground = ink;
            text.Children.Add(time);
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Width = 92, Padding = new Thickness(8, 0, 0, 0) };
            item.Children.Add(icon);
            item.Children.Add(text);
            ToolTipService.SetToolTip(item, $"{device.Name}: {device.Percent}%, {device.Left}");
            row.Children.Add(item);
        }
        _widget.Content = row;

        // -8 = GWLP_HWNDPARENT (właściciel): okno należące do paska nie chowa się pod nim po kliknięciu
        if (created)
        {
            SetStyle(handle, -8, taskbar);
            var square = 1;
            DwmSetWindowAttribute(handle, 33, ref square, sizeof(int));
            var none = unchecked((int)0xFFFFFFFE);
            DwmSetWindowAttribute(handle, 34, ref none, sizeof(int));
            _widget.AppWindow.Show(false);
        }
        SetWindowPos(handle, -1, left, top, width, height, 0x10);
    }
}
