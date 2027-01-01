using System.Text.Json;

namespace ZyrenHub.Core;

public sealed record Hotkey(bool On, uint Modifiers, uint Key);

public sealed record AppSettings
{
    public Dictionary<string, Hotkey> Hotkeys { get; init; } = new();
    public bool StartHidden { get; init; }
    public bool RememberPage { get; init; }
    public bool GameBackdrop { get; init; } = true;
    public bool ShareActivity { get; init; } = true;
    public string ClickButton { get; init; } = "left";
    public bool ClickDouble { get; init; }
    public bool ClickHold { get; init; }
    public int ClickPerSecond { get; init; } = 10;
    public int ClickLimit { get; init; }
    public int[]? ClickPoint { get; init; }
    public bool BatteryWidget { get; init; } = true;
    public string[] HiddenGames { get; init; } = [];
    public bool Animations { get; init; } = true;
    public bool AutoUpdate { get; init; } = true;
    public string LastModule { get; init; } = "dashboard";
    public bool MinimizeOnClose { get; init; }
    public string PresentMonPath { get; init; } = "";
    public string[] Favorites { get; init; } = [];
    public double OverlayScale { get; init; } = 1;
    public int OverlayOpacity { get; init; } = 90;
    public Dictionary<string, string> LaunchArgs { get; init; } = new();
    public bool Fahrenheit { get; init; }
    public int RefreshSeconds { get; init; } = 2;
    public string Accent { get; init; } = "Fiolet";
    public string[] HiddenTiles { get; init; } = [];
    public bool Notifications { get; init; }
    public Dictionary<string, string> GamePlans { get; init; } = new();
    public string PreviousPlan { get; init; } = "";
    public bool GameMode { get; init; }
    public string[] BoostCalm { get; init; } = ["chrome", "msedge", "spotify", "steamwebhelper"];
    public bool LightTheme { get; init; }
    public string UpdateRepo { get; init; } = "";
    public string DiscordAppId { get; init; } = "";
}

public sealed class SettingsStore(string path)
{
    public AppSettings Load()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)) ?? new()
                : new();
        }
        catch (JsonException)
        {
            File.Move(path, path + ".bad", overwrite: true); // zachowaj uszkodzony plik
            return new();
        }
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(settings));
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
