using System.Text.Json;
using Microsoft.Win32;
using Serilog;

namespace ZyrenHub.App;

// tweaki Windows z kategoriami; przed zmianą zapisujemy poprzednią wartość i przy wyłączeniu ją przywracamy
public sealed partial class MainWindow
{
    private sealed record Tweak(string Category, string Glyph, string Title, string Subtitle, string About, Func<bool> On, Action<bool> Set, bool Recommended);
    private sealed record Value(RegistryKey Root, string Path, string Name, object On, object? Off = null);

    private static string BackupFile => System.IO.Path.Combine(App.DataDir, "tweaks-backup.json");

    private static Dictionary<string, string?> Backup()
    {
        try { return JsonSerializer.Deserialize<Dictionary<string, string?>>(File.ReadAllText(BackupFile)) ?? new(); }
        catch (Exception ex) when (ex is IOException or JsonException) { return new(); }
    }

    private static Tweak Reg(string category, string glyph, string title, string subtitle, string about, bool recommended, params Value[] values)
    {
        bool On() => values.All(v => { using var key = v.Root.OpenSubKey(v.Path); return key?.GetValue(v.Name)?.ToString() == v.On.ToString(); });
        void Set(bool on)
        {
            var backup = Backup();
            foreach (var v in values)
            {
                using var key = v.Root.CreateSubKey(v.Path);
                var id = $"{v.Root.Name}\\{v.Path}\\{v.Name}";
                if (on)
                {
                    if (key.GetValue(v.Name)?.ToString() != v.On.ToString()) backup[id] = key.GetValue(v.Name)?.ToString();
                    key.SetValue(v.Name, v.On);
                    continue;
                }
                // bez kopii wracamy do domyślnej wartości Windows
                var old = backup.TryGetValue(id, out var saved) ? saved : v.Off?.ToString();
                if (old is null) key.DeleteValue(v.Name, false);
                else key.SetValue(v.Name, v.On is int ? int.Parse(old) : old);
                backup.Remove(id);
            }
            File.WriteAllText(BackupFile, JsonSerializer.Serialize(backup));
        }
        return new(category, glyph, title, subtitle, about, On, Set, recommended);
    }

    private static List<Tweak> AllTweaks()
    {
        var user = Registry.CurrentUser;
        var machine = Registry.LocalMachine;
        const string windows = @"Software\Microsoft\Windows\CurrentVersion\";
        const string explorer = windows + @"Explorer\Advanced";
        const string content = windows + "ContentDeliveryManager";
        const string themes = windows + @"Themes\Personalize";
        const string mouse = @"Control Panel\Mouse";
        return
        [
            Reg("Wydajność", "\uE7FC", "Tryb gry Windows", "Gra ma pierwszeństwo", "Windows wstrzymuje część zadań w tle podczas gry.", true,
                new Value(user, GameBarKey, "AutoGameModeEnabled", 1, 1)),
            Reg("Wydajność", "\uE714", "Wyłącz nagrywanie Xbox", "Bez nagrywania w tle", "Wyłącza Game DVR. Medal nagrywa po swojemu i działa dalej.", true,
                new Value(user, @"System\GameConfigStore", "GameDVR_Enabled", 0, 1), new Value(user, windows + "GameDVR", "AppCaptureEnabled", 0, 1)),
            Reg("Wydajność", "\uE962", "Wyłącz przyspieszenie myszy", "Równy ruch kursora", "Działa po ponownym zalogowaniu.", false,
                new Value(user, mouse, "MouseSpeed", "0", "1"), new Value(user, mouse, "MouseThreshold1", "0", "6"), new Value(user, mouse, "MouseThreshold2", "0", "10")),
            Reg("Wydajność", "\uE950", "Planowanie GPU", "Sprzętowe (HAGS)", "Wymaga restartu. Efekt zależy od karty i gry.", false,
                new Value(machine, @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers", "HwSchMode", 2, 1)),
            Reg("Prywatność", "\uE8A1", "Wyłącz ID reklam", "Mniej śledzenia", "Aplikacje nie dostają identyfikatora do reklam.", true,
                new Value(user, windows + "AdvertisingInfo", "Enabled", 0, 1)),
            Reg("Prywatność", "\uE9D9", "Wyłącz dopasowane porady", "Bez profilowania", "Windows nie używa danych diagnostycznych do podpowiedzi.", true,
                new Value(user, windows + "Privacy", "TailoredExperiencesWithDiagnosticDataEnabled", 0, 1)),
            Reg("Prywatność", "\uE721", "Wyłącz Bing w Start", "Tylko wyniki z komputera", "Wyszukiwarka w menu Start nie pyta internetu. Po ponownym zalogowaniu.", true,
                new Value(user, @"Software\Policies\Microsoft\Windows\Explorer", "DisableSearchBoxSuggestions", 1)),
            Reg("Prywatność", "\uE7B8", "Blokuj ciche instalacje", "Bez niechcianych aplikacji", "Windows sam nie doinstaluje reklamowanych aplikacji.", true,
                new Value(user, content, "SilentInstalledAppsEnabled", 0, 1)),
            Reg("Prywatność", "\uE81C", "Wyłącz historię aktywności", "Bez zapisu działań", "Windows nie publikuje historii Twoich działań.", false,
                new Value(machine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", 0)),
            Reg("Wygląd", "\uE8E4", "Pasek zadań do lewej", "Ikony po lewej", "Jak w Windows 10.", false, new Value(user, explorer, "TaskbarAl", 0, 1)),
            Reg("Wygląd", "\uE708", "Ciemny motyw", "Lżej dla oczu", "Dla Windows i aplikacji.", false,
                new Value(user, themes, "AppsUseLightTheme", 0, 1), new Value(user, themes, "SystemUsesLightTheme", 0, 1)),
            Reg("Wygląd", "\uE7B3", "Wyłącz przezroczystość", "Prostsze tło", "Bez efektów przezroczystości Windows.", false, new Value(user, themes, "EnableTransparency", 0, 1)),
            Reg("Wygląd", "\uE74C", "Wyłącz widżety", "Bez wiadomości na pasku", "Po ponownym zalogowaniu.", true,
                new Value(machine, @"SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0)),
            Reg("Wygląd", "\uE7C4", "Ukryj Widok zadań", "Więcej miejsca", "Usuwa przycisk z paska zadań.", false, new Value(user, explorer, "ShowTaskViewButton", 0, 1)),
            Reg("Wygląd", "\uE721", "Ukryj pole wyszukiwania", "Więcej miejsca", "Szukanie nadal działa z menu Start.", false,
                new Value(user, windows + "Search", "SearchboxTaskbarMode", 0, 2)),
            Reg("Ochrona", "\uE72E", "Wyłącz autoodtwarzanie", "Pendrive nic sam nie uruchomi", "Windows nie otwiera automatycznie zawartości nośników.", true,
                new Value(user, windows + @"Explorer\AutoplayHandlers", "DisableAutoplay", 1, 0)),
            Reg("Ochrona", "\uE8AF", "Wyłącz Pomoc zdalną", "Nikt się nie podłączy tą drogą", "Nie dotyczy innych programów do zdalnego pulpitu.", true,
                new Value(machine, @"SYSTEM\CurrentControlSet\Control\Remote Assistance", "fAllowToGetHelp", 0, 1)),
            Reg("AI", "\uE99A", "Wyłącz Copilot", "Bez asystenta Windows", "Zasada systemowa. Nowsze wersje Windows mogą ją pomijać.", false,
                new Value(user, @"Software\Policies\Microsoft\Windows\WindowsCopilot", "TurnOffWindowsCopilot", 1)),
            Reg("AI", "\uE7B3", "Wyłącz Recall", "Bez zrzutów aktywności", "Dotyczy komputerów Copilot+.", false,
                new Value(user, @"Software\Policies\Microsoft\Windows\WindowsAI", "DisableAIDataAnalysis", 1)),
            Reg("System", "\uE8A5", "Pokaż rozszerzenia plików", "Widać, co to za plik", "Łatwiej zauważyć podejrzany plik .exe.", true, new Value(user, explorer, "HideFileExt", 0, 1)),
            Reg("System", "\uE8B7", "Pokaż ukryte pliki", "Pełny widok folderów", "Przydatne np. przy folderze AppData.", false, new Value(user, explorer, "Hidden", 1, 2)),
            Reg("System", "\uE711", "Zakończ zadanie na pasku", "Szybkie zamykanie", "Prawy przycisk na ikonie pozwala zamknąć zawieszony program.", true,
                new Value(user, explorer + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1))
        ];
    }

    private void ShowFpsTweaks() => ShowCards(AllTweaks());
}
