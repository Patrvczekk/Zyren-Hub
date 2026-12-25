using System.Runtime.InteropServices;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Serilog;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private Window? _overlay;
    private int _corner = 1;

    private void ShowOverlayPage()
    {
        Set("ov", "Nakładka", "Działa nad grami w oknie i w trybie bez ramek. W pełnym ekranie na wyłączność może być niewidoczna. Nie wstrzykuje nic do gry.");
        AddSlider("Rozmiar (%)", 75, 200, _settings.OverlayScale * 100, v => Save(_settings with { OverlayScale = v / 100 }));
        AddSlider("Krycie (%)", 30, 100, _settings.OverlayOpacity, v => Save(_settings with { OverlayOpacity = (int)v }));
        AddButton("Włącz lub wyłącz", () => { ToggleOverlay(); return Task.CompletedTask; });
        AddButton("Przenieś do kolejnego rogu", () => { _corner = (_corner + 1) % 4; PlaceOverlay(); return Task.CompletedTask; });
    }

    private void ToggleOverlay()
    {
        if (_overlay is not null) { _overlay.Close(); return; }
        var text = new TextBlock { Text = "Odczyt…", FontSize = 14 * _settings.OverlayScale };
        var window = new Window
        {
            SystemBackdrop = new DesktopAcrylicBackdrop(),
            Content = new Grid { RequestedTheme = ElementTheme.Dark, Padding = new Thickness(12), Children = { text } }
        };
        var presenter = OverlappedPresenter.Create();
        presenter.IsAlwaysOnTop = true;
        presenter.IsResizable = false;
        presenter.SetBorderAndTitleBar(true, false);
        window.AppWindow.SetPresenter(presenter);
        window.AppWindow.IsShownInSwitchers = false;
        _overlay = window;
        ApplyOverlayLook();

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        var busy = false;
        timer.Tick += async (_, _) =>
        {
            if (busy) return;
            busy = true;
            try
            {
                var s = Snapshot.From(await Task.Run(_monitor.Read));
                var frames = _presentMon.Running ? _presentMon.Buffer.Frames().TakeLast(120).ToArray() : [];
                var fps = frames.Length == 0 ? "brak pomiaru" : $"{1000 / frames.Average():0} ({frames[^1]:0.0} ms)";
                if (_overlay == window)
                    text.Text = $"FPS: {fps}\nCPU: {s.CpuLoad}, {s.CpuTemp}\nGPU: {s.GpuLoad}, {s.GpuTemp}\nRAM: {s.RamLoad}\nVRAM: {s.VramUsed}";
            }
            catch (Exception ex) { Log.Warning(ex, "Nakładka: błąd odczytu"); }
            finally { busy = false; }
        };
        window.Closed += (_, _) => { timer.Stop(); _overlay = null; };
        PlaceOverlay();
        window.Activate();
        timer.Start();
    }

    private void AddSlider(string title, double min, double max, double value, Action<double> changed)
    {
        var slider = new Slider { Header = title, Minimum = min, Maximum = max, Value = value };
        slider.ValueChanged += (_, e) => { changed(e.NewValue); ApplyOverlayLook(); PlaceOverlay(); };
        Body.Children.Add(slider);
    }

    private void ApplyOverlayLook()
    {
        if (_overlay?.Content is not Grid { Children: [TextBlock text] }) return;
        var scale = _settings.OverlayScale;
        text.FontSize = 14 * scale;
        _overlay.AppWindow.Resize(new Windows.Graphics.SizeInt32((int)(260 * scale), (int)(180 * scale)));
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(_overlay);
        SetWindowLongPtr(handle, -20, GetWindowLongPtr(handle, -20) | 0x80000); // WS_EX_LAYERED
        SetLayeredWindowAttributes(handle, 0, (byte)(_settings.OverlayOpacity * 255 / 100), 2);
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(nint window, uint colorKey, byte alpha, uint flags);

    private void PlaceOverlay()
    {
        if (_overlay is null) return;
        var area = DisplayArea.GetFromWindowId(_overlay.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        var size = _overlay.AppWindow.Size;
        var x = _corner is 1 or 2 ? area.X + area.Width - size.Width - 16 : area.X + 16;
        var y = _corner >= 2 ? area.Y + area.Height - size.Height - 16 : area.Y + 16;
        _overlay.AppWindow.Move(new Windows.Graphics.PointInt32(x, y));
    }
}
