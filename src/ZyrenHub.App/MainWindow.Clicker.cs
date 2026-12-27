using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    [StructLayout(LayoutKind.Sequential)] private struct MouseData { public int X, Y; public uint Data, Flags, Time; public nint Extra; }
    [StructLayout(LayoutKind.Sequential)] private struct MouseInput { public uint Type; public MouseData Mouse; }
    [StructLayout(LayoutKind.Sequential)] private struct CursorPoint { public int X, Y; }
    [DllImport("user32.dll")] private static extern uint SendInput(uint count, MouseInput[] inputs, int size);
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out CursorPoint point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
    [DllImport("winmm.dll")] private static extern uint timeBeginPeriod(uint milliseconds);
    [DllImport("winmm.dll")] private static extern uint timeEndPeriod(uint milliseconds);

    private volatile bool _clicking;
    private int _clicks;

    private void StopClicking() => _clicking = false;

    private void ToggleClicking()
    {
        if (_clicking) { _clicking = false; return; }
        _clicking = true;
        _clicks = 0;
        // ustawienia zapamiętane na start, żeby zmiana w trakcie nie mieszała
        var settings = _settings;
        var holdKey = (int)HotkeyFor("clicker").Key;
        new Thread(() => ClickLoop(settings, holdKey)) { IsBackground = true }.Start();
    }

    private void ClickLoop(Core.AppSettings settings, int holdKey)
    {
        var (down, up) = settings.ClickButton switch { "right" => (8u, 16u), "middle" => (32u, 64u), _ => (2u, 4u) };
        var click = new[] { new MouseInput { Mouse = new MouseData { Flags = down } }, new MouseInput { Mouse = new MouseData { Flags = up } } };
        var interval = 1000.0 / Math.Clamp(settings.ClickPerSecond, 1, 50);
        timeBeginPeriod(1);
        try
        {
            var clock = Stopwatch.StartNew();
            var next = 0.0;
            while (_clicking)
            {
                if (settings.ClickHold && (GetAsyncKeyState(holdKey) & 0x8000) == 0) break;
                if (clock.Elapsed.TotalMilliseconds < next) { Thread.Sleep(1); continue; }
                if (settings.ClickPoint is [var x, var y]) SetCursorPos(x, y);
                for (var i = 0; i < (settings.ClickDouble ? 2 : 1); i++) SendInput(2, click, Marshal.SizeOf<MouseInput>());
                Interlocked.Increment(ref _clicks);
                if (settings.ClickLimit > 0 && _clicks >= settings.ClickLimit) break;
                next += interval;
            }
        }
        finally
        {
            timeEndPeriod(1);
            _clicking = false;
        }
    }

    private void ShowClicker()
    {
        var key = Describe(HotkeyFor("clicker"));
        var state = Label("", 34);
        state.FontFamily = new FontFamily("Bahnschrift");
        var count = Label("", 14, 0.65);
        var hero = new StackPanel { Spacing = 6, HorizontalAlignment = HorizontalAlignment.Center };
        state.HorizontalAlignment = count.HorizontalAlignment = HorizontalAlignment.Center;
        hero.Children.Add(state);
        hero.Children.Add(count);
        var card = new Border { Style = (Style)Application.Current.Resources["GlassCard"], Child = hero };
        Body.Children.Add(card);
        void Draw()
        {
            state.Text = _clicking ? "Klikam…" : "Gotowy";
            count.Text = !HotkeyFor("clicker").On ? "Skrót jest wyłączony w Ustawieniach"
                : _taken.Contains("clicker") ? $"Skrót {key} jest zajęty, zmień go w Ustawieniach"
                : $"{(_settings.ClickHold ? "Przytrzymaj" : "Naciśnij")} {key}  ·  kliknięcia: {_clicks}";
            card.BorderBrush = _clicking ? new SolidColorBrush(AccentColor) : Brush(40, 185, 164, 255);
        }
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
        refresh.Tick += (_, _) => { if (_page != "clicker") refresh.Stop(); else Draw(); };
        Draw();
        refresh.Start();

        void Choice(StackPanel section, string title, string[] options, int selected, Action<int> changed) =>
            Row(section, title, Segmented(options, selected, i => { StopClicking(); changed(i); }));

        var click = Section("KLIKNIĘCIE");
        string[] buttons = ["left", "right", "middle"];
        Choice(click, "Przycisk myszy", ["Lewy", "Prawy", "Środkowy"], Array.IndexOf(buttons, _settings.ClickButton), i => Save(_settings with { ClickButton = buttons[i] }));
        Choice(click, "Rodzaj", ["Pojedyncze", "Podwójne"], _settings.ClickDouble ? 1 : 0, i => Save(_settings with { ClickDouble = i == 1 }));
        Choice(click, "Sterowanie", ["Włącz / wyłącz", "Przytrzymaj"], _settings.ClickHold ? 1 : 0, i => Save(_settings with { ClickHold = i == 1 }));

        var pace = Section("TEMPO");
        var stepper = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        var value = Label($"{_settings.ClickPerSecond} / s", 18);
        value.Width = 70;
        value.TextAlignment = TextAlignment.Center;
        value.VerticalAlignment = VerticalAlignment.Center;
        Button Step(string text, int change)
        {
            var button = new Button { Content = text, MinWidth = 44, Height = 36, CornerRadius = new CornerRadius(18) };
            button.Click += (_, _) =>
            {
                StopClicking();
                Save(_settings with { ClickPerSecond = Math.Clamp(_settings.ClickPerSecond + change, 1, 50) });
                value.Text = $"{_settings.ClickPerSecond} / s";
            };
            return button;
        }
        stepper.Children.Add(Step("−", -1));
        stepper.Children.Add(value);
        stepper.Children.Add(Step("+", 1));
        stepper.Children.Add(Step("+10", 10));
        stepper.Children.Add(Step("−10", -10));
        Row(pace, "Kliknięcia na sekundę", stepper);
        int[] limits = [0, 10, 100, 1000];
        Choice(pace, "Zatrzymaj po", ["Bez limitu", "10", "100", "1000"], Array.IndexOf(limits, _settings.ClickLimit), i => Save(_settings with { ClickLimit = limits[i] }));

        var where = Section("MIEJSCE");
        var pick = new Button { Content = _settings.ClickPoint is [var px, var py] ? $"{px}, {py}" : "Wskaż (3 s)" };
        pick.Click += async (_, _) =>
        {
            StopClicking();
            for (var i = 3; i > 0; i--) { pick.Content = $"Ustaw kursor… {i}"; await Task.Delay(1000); }
            GetCursorPos(out var point);
            Save(_settings with { ClickPoint = [point.X, point.Y] });
            pick.Content = $"{point.X}, {point.Y}";
        };
        var follow = new Button { Content = "Za kursorem" };
        follow.Click += (_, _) => { StopClicking(); Save(_settings with { ClickPoint = null }); pick.Content = "Wskaż (3 s)"; };
        var places = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        places.Children.Add(follow);
        places.Children.Add(pick);
        Row(where, "Gdzie klikać", places);

        Body.Children.Add(Label("Wiele gier online i serwerów zabrania autoklikaczy i może za to zbanować konto. Sprawdź regulamin, zanim użyjesz go w grze.", 12, 0.55));
    }
}
