namespace ZyrenHub.Core;

public sealed record AppModule(string Id, string Title, string Glyph, int Stage);

public static class ModuleCatalog
{
    public static IReadOnlyList<AppModule> All { get; } =
    [
        new("dashboard", "Pulpit", "\uE80F", 2),
        new("performance", "Wydajność", "\uE9D9", 4),
        new("library", "Biblioteka gier", "\uE7FC", 3),
        new("booster", "Game Booster", "\uE945", 5),
        new("benchmark", "Benchmark Lab", "\uE916", 6),
        new("hardware", "Sprzęt", "\uE950", 2),
        new("diagnostics", "Diagnostyka", "\uE9CE", 5),
        new("overlay", "Nakładka", "\uE737", 7),
        new("tools", "Narzędzia", "\uE90F", 5),
        new("statistics", "Statystyki", "\uE9D2", 4),
        new("discord", "Discord", "\uE8BD", 6),
        new("friends", "Znajomi", "\uE716", 9),
        new("gamemode", "Tryb gry", "\uE713", 5),
        new("repairs", "Naprawy", "\uE713", 5),
        new("backups", "Kopie", "\uE713", 5),
        new("resources", "Zasoby", "\uE713", 5),
        new("general", "Ogólne", "\uE713", 5),
        new("apps", "Aplikacje", "\uE713", 5),
        new("network", "Sieć", "\uE713", 5),
        new("cleanup", "Sprzątanie", "\uE713", 5),
        new("clicker", "Autoklikacz", "\uE962", 8),
        new("settings", "Ustawienia", "\uE713", 1),
    ];

    public static AppModule Find(string? id) => All.FirstOrDefault(m => m.Id == id) ?? All[0];
}
