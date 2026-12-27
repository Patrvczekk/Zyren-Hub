using Microsoft.UI.Input;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.System;
using Windows.UI.Core;
using ZyrenHub.Core;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    // Alt = 1, Ctrl = 2, Shift = 4
    private static readonly (string Id, string Title, string About, uint Key)[] Shortcuts =
    [
        ("show", "Pokaż lub ukryj aplikację", "Przywołuje Zyren Hub z dowolnego miejsca, także z gry.", 'Z'),
        ("dashboard", "Otwórz Pulpit", "Otwiera podgląd procesora, pamięci i karty graficznej.", 'D'),
        ("library", "Otwórz Gry", "Otwiera bibliotekę z okładkami.", 'G'),
        ("booster", "Otwórz Boost", "Otwiera ustawienia przed rozgrywką.", 'B'),
        ("overlay", "Nakładka w grze", "Włącza i wyłącza statystyki na ekranie.", 'O'),
        ("search", "Szybkie wyszukiwanie", "Małe okno do uruchamiania gier. W aplikacji działa też Ctrl + K.", 'K'),
        ("clicker", "Autoklikacz", "Włącza i wyłącza klikanie.", 0x75),
    ];
    private readonly HashSet<string> _taken = new();

    private Hotkey HotkeyFor(string id) =>
        _settings.Hotkeys.GetValueOrDefault(id) ?? new Hotkey(true, id == "clicker" ? 0u : 2 | 4, Shortcuts.First(s => s.Id == id).Key);

    private void ApplyHotkeys()
    {
        _taken.Clear();
        if (_tray is null) return;
        _tray.ClearHotkeys();
        for (var i = 0; i < Shortcuts.Length; i++)
        {
            var key = HotkeyFor(Shortcuts[i].Id);
            if (key.On && !_tray.SetHotkey(i + 1, key.Modifiers, key.Key)) _taken.Add(Shortcuts[i].Id);
        }
    }

    private void OnHotkey(int number)
    {
        if (number < 1 || number > Shortcuts.Length) return;
        var id = Shortcuts[number - 1].Id;
        if (id == "overlay") { ToggleOverlay(); return; }
        if (id == "search") { ShowSearch(); return; }
        if (id == "clicker") { ToggleClicking(); return; }
        if (id == "show" && AppWindow.IsVisible) { AppWindow.Hide(); return; }
        AppWindow.Show();
        Activate();
        if (id != "show") Navigate(id);
    }

    private void SaveHotkey(string id, Hotkey key) =>
        Save(_settings with { Hotkeys = new Dictionary<string, Hotkey>(_settings.Hotkeys) { [id] = key } });

    private static string Describe(Hotkey k) =>
        ((k.Modifiers & 2) != 0 ? "Ctrl + " : "") + ((k.Modifiers & 1) != 0 ? "Alt + " : "") + ((k.Modifiers & 4) != 0 ? "Shift + " : "")
        + ((VirtualKey)k.Key).ToString().Replace("Number", "");

    private void ShowHotkeys()
    {
        var list = Section("SKRÓTY · działają w całym systemie");
        foreach (var (id, title, about, _) in Shortcuts)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 2, Margin = new Thickness(0, 10, 0, 10) };
            text.Children.Add(Label(title, 15));
            text.Children.Add(Label(_taken.Contains(id) ? "Ten skrót jest zajęty przez inny program." : about, 12, 0.55));

            var change = new Button { Content = Describe(HotkeyFor(id)), MinWidth = 170 };
            var listening = false;
            change.Click += (_, _) => { listening = true; change.Content = "Naciśnij klawisze…"; _tray?.ClearHotkeys(); };
            void Done()
            {
                listening = false;
                ApplyHotkeys();
                change.Content = _taken.Contains(id) ? "Zajęty, zmień" : Describe(HotkeyFor(id));
            }
            change.LostFocus += (_, _) => { if (listening) Done(); };
            change.PreviewKeyDown += (_, e) =>
            {
                if (!listening) return;
                e.Handled = true;
                if (e.Key == VirtualKey.Escape) { Done(); return; }
                if (e.Key is VirtualKey.Control or VirtualKey.Shift or VirtualKey.Menu or VirtualKey.LeftWindows) return;
                static bool Down(VirtualKey k) => InputKeyboardSource.GetKeyStateForCurrentThread(k).HasFlag(CoreVirtualKeyStates.Down);
                var modifiers = (Down(VirtualKey.Menu) ? 1u : 0) | (Down(VirtualKey.Control) ? 2u : 0) | (Down(VirtualKey.Shift) ? 4u : 0);
                // sam klawisz albo sam Shift zabrałby zwykłe pisanie
                if ((modifiers & 3) == 0 && !(e.Key >= VirtualKey.F1 && e.Key <= VirtualKey.F24)) { change.Content = "Dodaj Ctrl lub Alt"; return; }
                SaveHotkey(id, new Hotkey(HotkeyFor(id).On, modifiers, (uint)e.Key));
                Done();
            };

            var side = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, VerticalAlignment = VerticalAlignment.Center };
            side.Children.Add(Switch(title, HotkeyFor(id).On, on => { SaveHotkey(id, HotkeyFor(id) with { On = on }); ApplyHotkeys(); }));
            side.Children.Add(change);

            var row = new Grid { ColumnSpacing = 16, BorderBrush = Brush(26, 185, 164, 255), BorderThickness = new Thickness(0, list.Children.Count == 0 ? 0 : 1, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Place(row, text, 0);
            Place(row, side, 1);
            list.Children.Add(row);
        }
    }
}
