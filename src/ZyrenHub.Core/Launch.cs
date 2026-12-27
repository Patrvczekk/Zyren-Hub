namespace ZyrenHub.Core;

public static class Launch
{
    /// <summary>Adres lub plik do uruchomienia; null, gdy nie wiemy, jak uruchomić grę.</summary>
    public static string? Target(Game g) => g.Id.Split(':', 2) switch
    {
        ["steam", var id] => $"steam://rungameid/{id}",
        ["epic", var id] => $"com.epicgames.launcher://apps/{id}?action=launch&silent=true",
        ["roblox"] => "roblox://",
        ["pc", var name] when name.StartsWith("grand theft auto v") => Path.Combine(g.Path, "PlayGTAV.exe"),
        ["fivem"] => g.Path.TrimEnd('\\') + @"\FiveM.exe",
        ["manual", _] => g.Path,
        _ => null
    };
}
