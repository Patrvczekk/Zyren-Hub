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
    private readonly DispatcherTimer _widgetTimer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly Dictionary<string, (DateTime Time, int Percent)> _batteryStart = new();
    private List<(string Name, int Percent, string Left, bool Charging)> _batteries = new();
    private Window? _widget;
    private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private readonly Dictionary<string, double> _hubHours = new();
    private uint _barColor;
    private readonly HashSet<string> _charging = new();
    private List<(string Id, string Name, int Percent)> _windowsBatteries = new();
    private int _batteryTick, _changeTicks;
    private bool _reading;
    private string _drawn = "";
    private Area _place;

    [StructLayout(LayoutKind.Sequential)] private struct Spot { public int X, Y; }
    [DllImport("user32.dll")] private static extern nint WindowFromPoint(Spot point);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32.dll")] private static extern int SetWindowRgn(nint window, nint region, bool redraw);
    [DllImport("gdi32.dll")] private static extern nint CreateRectRgn(int left, int top, int right, int bottom);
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
        if (_reading) return;
        _reading = true;
        // lista urządzeń Windows jest cięższa, więc czytamy ją co 30 s; G HUB co 5 s
        if (_batteryTick++ % 6 == 0)
            try
            {
                var devices = await DeviceInformation.FindAllAsync("", [BatteryProperty], DeviceInformationKind.Device);
                var windows = new List<(string Id, string Name, int Percent)>();
                foreach (var device in devices)
                    if (device.Properties.TryGetValue(BatteryProperty, out var raw) && raw is byte value && value <= 100)
                        windows.Add((device.Id, device.Name, value));
                _windowsBatteries = windows;
            }
            catch (Exception ex) { Log.Warning(ex, "Baterie urządzeń"); }
        var found = new List<(string Id, string Name, int Percent)>(_windowsBatteries);
        try { found.AddRange(await LogitechBatteriesAsync()); }
        catch (Exception ex) { Log.Debug(ex, "G HUB niedostępny"); }

        var list = new List<(string, int, string, bool)>();
        foreach (var (id, name, percent) in found.DistinctBy(d => d.Name))
        {
            var charging = _charging.Contains(id);
            if (!_batteryStart.TryGetValue(id, out var start) || percent > start.Percent || charging)
                _batteryStart[id] = start = (DateTime.UtcNow, percent);
            // najpierw dane z G HUB, potem zmierzone tempo, na końcu czas podany przez producenta
            double? hours = _hubHours.TryGetValue(id, out var given) ? given : null;
            if (hours is null && start.Percent - percent >= 2)
                hours = (DateTime.UtcNow - start.Time).TotalHours / (start.Percent - percent) * percent;
            var rated = Rated.FirstOrDefault(r => name.Contains(r.Model, StringComparison.OrdinalIgnoreCase)).Hours;
            if (hours is null && rated > 0) hours = rated * percent / 100.0;
            var left = charging ? "ładuje się" : hours is double h ? $"ok. {Math.Max(1, (int)h)} h" : "liczę czas…";
            list.Add((name, percent, left, charging));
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
        _reading = false;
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
            if (answer is { } power && power.TryGetProperty("charging", out var plugged) && plugged.ValueKind == JsonValueKind.True) _charging.Add(id);
            else _charging.Remove(id);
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
        _drawn = "";
    }

    private sealed record BatteryStart(DateTime Time, int Percent);

    // godziny pracy według producenta, używane zanim zmierzymy własne tempo
    private static readonly (string Model, int Hours)[] Rated =
        [("SUPERLIGHT 2", 95), ("SUPERLIGHT", 70), ("G305", 250), ("G502 LIGHTSPEED", 60), ("G PRO WIRELESS", 60)];

    // widżet jest widoczny tylko wtedy, gdy widać sam pasek zadań
    private void WatchTaskbar()
    {
        if (_widget is null) return;
        var taskbar = FindWindowEx(0, 0, "Shell_TrayWnd", null);
        if (taskbar == 0 || !GetWindowRect(taskbar, out var bar)) return;
        // pytamy, czyje okno jest w rogu paska: gra lub ukryty pasek dają inną odpowiedź
        var screen = DisplayArea.Primary.OuterBounds;
        var y = (bar.Top + bar.Bottom) / 2;
        var shown = bar.Top < screen.Y + screen.Height - 8
            && GetAncestor(WindowFromPoint(new Spot { X = bar.Right - 3, Y = y }), 2) == taskbar;

        var visible = _widget.AppWindow.IsVisible;
        // zmiana musi się utrzymać przez dwa odczyty, żeby nie migało
        _changeTicks = shown == visible ? 0 : _changeTicks + 1;
        if (_changeTicks >= 2)
        {
            _changeTicks = 0;
            if (shown) { _widget.AppWindow.Show(false); FadeIn(_widget.Content as FrameworkElement); }
            else _widget.AppWindow.Hide();
            return;
        }
        if (!visible || !shown) return;
        var now = SampleBar();
        var difference = Math.Abs((int)(now & 255) - (int)(_barColor & 255)) + Math.Abs((int)(now >> 8 & 255) - (int)(_barColor >> 8 & 255))
            + Math.Abs((int)(now >> 16 & 255) - (int)(_barColor >> 16 & 255));
        if (difference > 12) DrawWidget();
    }

    private static void Animate(DependencyObject target, string property, double from, double to, int milliseconds, bool forever = false)
    {
        var animation = new Microsoft.UI.Xaml.Media.Animation.DoubleAnimation { From = from, To = to, Duration = new Duration(TimeSpan.FromMilliseconds(milliseconds)) };
        if (forever)
        {
            animation.AutoReverse = true;
            animation.RepeatBehavior = Microsoft.UI.Xaml.Media.Animation.RepeatBehavior.Forever;
        }
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTarget(animation, target);
        Microsoft.UI.Xaml.Media.Animation.Storyboard.SetTargetProperty(animation, property);
        var story = new Microsoft.UI.Xaml.Media.Animation.Storyboard();
        story.Children.Add(animation);
        story.Begin();
    }

    private static void FadeIn(FrameworkElement? element)
    {
        if (element is not null) Animate(element, "Opacity", 0, 1, 250);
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
            presenter.SetBorderAndTitleBar(false, false);
            _widget.AppWindow.SetPresenter(presenter);
            _widget.AppWindow.IsShownInSwitchers = false;
        }
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(_widget);
        var scale = GetDpiForWindow(taskbar) / 96.0;
        var count = Math.Min(_batteries.Count, 3);
        int width = (int)((count * 108 + 10) * scale), height = (int)(44 * scale);
        using var explorer = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced");
        // obok pogody, a przy ikonach wyrównanych do lewej obok zasobnika
        var x = (int)((explorer?.GetValue("TaskbarDa") is 0 ? 8 : 180) * scale);
        if (explorer?.GetValue("TaskbarAl") is 0
            && FindWindowEx(taskbar, 0, "TrayNotifyWnd", null) is var notify && notify != 0 && GetWindowRect(notify, out var tray))
            x = tray.Left - bar.Left - width - 8;
        var left = bar.Left + x;
        var top = bar.Top + (bar.Bottom - bar.Top - height) / 2;
        _place = new Area { Left = left, Top = top, Right = left + width, Bottom = top + height };

        if (created || _widget.AppWindow.IsVisible) _barColor = SampleBar();
        // przerysowujemy tylko po zmianie, żeby animacje nie zaczynały się od nowa
        var signature = $"{string.Join("|", _batteries)}|{_barColor}|{left}|{top}";
        if (signature == _drawn) return;
        _drawn = signature;
        byte r = (byte)_barColor, g = (byte)(_barColor >> 8), b = (byte)(_barColor >> 16);
        var light = 0.299 * r + 0.587 * g + 0.114 * b > 140;
        var ink = light ? Brush(255, 20, 20, 24) : Brush(255, 244, 242, 250);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var green = Brush(255, 76, 201, 120);
        foreach (var device in _batteries.Take(3))
        {
            var level = device.Charging || device.Percent > 35 ? green : device.Percent > 15 ? Brush(255, 240, 180, 60) : Brush(255, 240, 80, 90);
            Viewbox Shape(string data, double size, Microsoft.UI.Xaml.Media.Brush stroke, Microsoft.UI.Xaml.Media.Brush? paint = null) => new()
            {
                Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
                Child = new Microsoft.UI.Xaml.Shapes.Path
                {
                    Width = 24, Height = 24, Stroke = stroke, Fill = paint, StrokeThickness = 1.6,
                    Data = (Microsoft.UI.Xaml.Media.Geometry)Microsoft.UI.Xaml.Markup.XamlBindingHelper.ConvertValue(typeof(Microsoft.UI.Xaml.Media.Geometry), data)
                }
            };
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1, Width = 50 };
            var top1 = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3 };
            var percent = Label($"{device.Percent}%", 12);
            percent.Foreground = ink;
            top1.Children.Add(percent);
            var scale1 = new Microsoft.UI.Xaml.Media.ScaleTransform();
            var fill = new Border { Width = 44 * device.Percent / 100.0, HorizontalAlignment = HorizontalAlignment.Left, Background = level, CornerRadius = new CornerRadius(2), RenderTransform = scale1 };
            if (device.Charging)
            {
                // pulsująca błyskawica i pasek, który się napełnia
                var bolt = Shape("M13,2 L4,14 H11 L10,22 L20,9 H13 Z", 11, green, green);
                top1.Children.Add(bolt);
                bolt.Loaded += (_, _) => Animate(bolt, "Opacity", 1, 0.25, 700, true);
                fill.Width = 44;
                fill.Loaded += (_, _) => Animate(scale1, "ScaleX", device.Percent / 100.0, 1, 1400, true);
            }
            else
            {
                fill.Loaded += (_, _) => Animate(scale1, "ScaleX", 0, 1, 500);
                if (device.Percent <= 15) fill.Loaded += (_, _) => Animate(fill, "Opacity", 1, 0.3, 800, true);
            }
            text.Children.Add(top1);
            var track = new Grid { Width = 44, Height = 4, CornerRadius = new CornerRadius(2), HorizontalAlignment = HorizontalAlignment.Left, Background = Brush(70, 128, 128, 128) };
            track.Children.Add(fill);
            text.Children.Add(track);
            var time = Label(device.Left, 9, 0.65);
            time.Foreground = ink;
            time.TextWrapping = TextWrapping.NoWrap;
            text.Children.Add(time);
            var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Padding = new Thickness(12, 0, 10, 0) };
            item.Children.Add(Shape(DeviceIcon(device.Name), 20, device.Charging ? green : ink));
            item.Children.Add(text);
            // kapsułka
            var pill = new Border
            {
                Height = 36, CornerRadius = new CornerRadius(18), Child = item,
                Background = Brush(light ? (byte)150 : (byte)24, 255, 255, 255),
                BorderThickness = new Thickness(1), BorderBrush = device.Charging ? Brush(150, 76, 201, 120) : Brush(30, 128, 128, 140)
            };
            ToolTipService.SetToolTip(pill, $"{device.Name}: {device.Percent}%, {device.Left}");
            row.Children.Add(pill);
        }
        _widget.Content = new Grid { RequestedTheme = light ? ElementTheme.Light : ElementTheme.Dark, Background = Brush(255, r, g, b), Children = { row } };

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
        // obcinamy brzegi okna, żeby nie było widać jego ramki; zostaje sama kapsułka
        var edge = (int)Math.Ceiling(2 * scale);
        SetWindowRgn(handle, CreateRectRgn(edge, edge, width - edge, height - edge), true);
    }
}
