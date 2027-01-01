using Microsoft.Win32;

namespace ZyrenHub.App;

public sealed partial class MainWindow
{
    private void ShowFpsTweaks()
    {
        static object? Read(RegistryKey root, string path, string name)
        {
            using var key = root.OpenSubKey(path);
            return key?.GetValue(name);
        }
        static void Write(RegistryKey root, string path, string name, object value)
        {
            using var key = root.CreateSubKey(path);
            key.SetValue(name, value);
        }
        var tweaks = new List<(string Title, Func<bool> On, Action<bool> Set)>();
        void Tweak(string title, bool on, Action<bool> set)
        {
            var state = on;
            tweaks.Add((title, () => state, value => { set(value); state = value; }));
        }

        var hkcu = Registry.CurrentUser;
        var hklm = Registry.LocalMachine;
        const string capture = @"Software\Microsoft\Windows\CurrentVersion\GameDVR";
        const string store = @"System\GameConfigStore";
        const string gpu = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
        const string directx = @"Software\Microsoft\DirectX\UserGpuPreferences";
        const string theme = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        Tweak("Tryb gry Windows", Read(hkcu, GameBarKey, "AutoGameModeEnabled") is not 0,
            on => Write(hkcu, GameBarKey, "AutoGameModeEnabled", on ? 1 : 0));
        Tweak("Wyłącz nagrywanie w tle (Xbox Game Bar)", Read(hkcu, store, "GameDVR_Enabled") is 0, off =>
        {
            Write(hkcu, store, "GameDVR_Enabled", off ? 0 : 1);
            Write(hkcu, capture, "AppCaptureEnabled", off ? 0 : 1);
        });
        var current = Read(hkcu, directx, "DirectXUserGlobalSettings") as string ?? "";
        Tweak("Optymalizacja gier w oknie", current.Contains("SwapEffectUpgradeEnable=1"), on =>
        {
            // pozostałe ustawienia DirectX zostają bez zmian
            var rest = (Read(hkcu, directx, "DirectXUserGlobalSettings") as string ?? "")
                .Split(';', StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith("SwapEffectUpgradeEnable="));
            Write(hkcu, directx, "DirectXUserGlobalSettings", string.Join(";", rest.Append($"SwapEffectUpgradeEnable={(on ? 1 : 0)}")) + ";");
        });

        const string mouse = @"Control Panel\Mouse";
        Tweak("Wyłącz przyspieszenie myszy", Read(hkcu, mouse, "MouseSpeed") as string == "0", off =>
        {
            Write(hkcu, mouse, "MouseSpeed", off ? "0" : "1");
            Write(hkcu, mouse, "MouseThreshold1", off ? "0" : "6");
            Write(hkcu, mouse, "MouseThreshold2", off ? "0" : "10");
        });

        Tweak("Sprzętowe planowanie GPU (po restarcie)", Read(hklm, gpu, "HwSchMode") is 2,
            on => Write(hklm, gpu, "HwSchMode", on ? 2 : 1));
        Tweak("Wyłącz efekty przezroczystości Windows", Read(hkcu, theme, "EnableTransparency") is 0,
            off => Write(hkcu, theme, "EnableTransparency", off ? 0 : 1));

        ShowCards(tweaks);
        Body.Children.Add(Label("Zysk zależy od komputera i gry. Zwykle jest niewielki, więc porównaj FPS przed zmianą i po niej.", 12, 0.55));
    }
}
