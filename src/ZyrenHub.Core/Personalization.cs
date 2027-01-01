namespace ZyrenHub.Core;

public sealed record Accent(string Name, string Main, string Light, string Dark);

public static class Personalization
{
    public static IReadOnlyList<Accent> Accents { get; } =
    [
        new("Fiolet", "#6A4DF5", "#9C88FF", "#4C33CC"),
        new("Niebieski", "#4C9EEB", "#8CC2F5", "#2F7FCC"),
        new("Zielony", "#3FB98C", "#84D6B5", "#2A9A70"),
        new("Różowy", "#E06BA8", "#EDA3C9", "#C24D8A"),
    ];

    public static Accent Find(string name) => Accents.FirstOrDefault(a => a.Name == name) ?? Accents[0];

    public static string Temperature(Reading celsius, bool fahrenheit) =>
        fahrenheit && celsius.Value is double c ? new Reading(c * 9 / 5 + 32, "°F").ToString() : celsius.ToString();
}
