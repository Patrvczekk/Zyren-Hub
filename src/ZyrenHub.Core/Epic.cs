using System.Text.Json;

namespace ZyrenHub.Core;

public static class Epic
{
    /// <summary>Czyta manifest .item; null, gdy brakuje danych lub plik jest uszkodzony.</summary>
    public static Game? Parse(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            string? Text(string key) => root.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            var (id, name, path) = (Text("AppName"), Text("DisplayName"), Text("InstallLocation"));
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(path)) return null;
            return new($"epic:{id}", name, "Epic", path.Replace('/', '\\'));
        }
        catch (JsonException) { return null; }
    }
}
