using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ZyrenHub.Core;

public sealed record Friend(string Id, string Name, string? Avatar, string? Playing, DateTimeOffset? Seen, bool Accepted, bool Incoming)
{
    public bool Online => Seen is { } seen && DateTimeOffset.UtcNow - seen < TimeSpan.FromSeconds(90);
}

public sealed record ChatMessage(long Id, string Sender, string Body, DateTimeOffset Created);

/// <summary>Logowanie przez Discorda (Supabase, PKCE), znajomi, status i czat.</summary>
public sealed class SocialClient
{
    // adres i klucz „publishable” są jawne z założenia; dostęp do danych pilnują reguły w bazie
    private const string Url = "https://ymwtzuavexhbpkdirkfq.supabase.co";
    private const string Key = "sb_publishable_B8_w2n3r41POXiJ_rON6YA_Kf--MO0b";
    public const string Redirect = "http://127.0.0.1:53682/callback";

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(15) };
    private string _access = "";
    private DateTimeOffset _expires;

    public string RefreshToken { get; private set; } = "";
    public string? Avatar { get; private set; }
    public string UserId { get; private set; } = "";
    public bool SignedIn => UserId != "";
    public event Action? TokenChanged;

    private static string Base64Url(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    public static string NewVerifier() => Base64Url(RandomNumberGenerator.GetBytes(32));
    public static string Challenge(string verifier) => Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));

    public static string LoginUrl(string verifier) =>
        $"{Url}/auth/v1/authorize?provider=discord&redirect_to={Uri.EscapeDataString(Redirect)}&code_challenge={Challenge(verifier)}&code_challenge_method=s256";

    public Task SignInAsync(string code, string verifier) => TokenAsync("pkce", new { auth_code = code, code_verifier = verifier });

    public Task ResumeAsync(string refreshToken) => TokenAsync("refresh_token", new { refresh_token = refreshToken });

    public void SignOut()
    {
        _access = RefreshToken = UserId = "";
        TokenChanged?.Invoke();
    }

    private async Task TokenAsync(string grant, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"{Url}/auth/v1/token?grant_type={grant}");
        request.Headers.Add("apikey", Key);
        request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request);
        // odrzucony token (np. wylogowany gdzie indziej) kończy sesję; błąd sieci jej nie kasuje
        if (grant == "refresh_token" && (int)response.StatusCode is 400 or 401) { SignOut(); return; }
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = doc.RootElement;
        _access = root.GetProperty("access_token").GetString()!;
        RefreshToken = root.GetProperty("refresh_token").GetString()!;
        _expires = DateTimeOffset.UtcNow.AddSeconds(root.GetProperty("expires_in").GetInt32() - 60);
        UserId = root.GetProperty("user").GetProperty("id").GetString()!;
        TokenChanged?.Invoke();
    }

    private readonly SemaphoreSlim _refresh = new(1, 1);

    private async Task<JsonElement> SendAsync(HttpMethod method, string path, object? body = null)
    {
        await _refresh.WaitAsync();
        try { if (SignedIn && DateTimeOffset.UtcNow >= _expires) await ResumeAsync(RefreshToken); }
        finally { _refresh.Release(); }
        if (!SignedIn) throw new InvalidOperationException("Zaloguj się ponownie");

        using var request = new HttpRequestMessage(method, $"{Url}/rest/v1/{path}");
        request.Headers.Add("apikey", Key);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _access);
        if (body is not null) request.Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
        {
            string? message = null;
            try { using var error = JsonDocument.Parse(text); message = error.RootElement.GetProperty("message").GetString(); }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException) { }
            throw new HttpRequestException(message ?? $"Błąd serwera ({(int)response.StatusCode})");
        }
        if (text == "") return default;
        using var doc = JsonDocument.Parse(text);
        return doc.RootElement.Clone();
    }

    private static string? Text(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static DateTimeOffset? Time(JsonElement e, string name) => DateTimeOffset.TryParse(Text(e, name), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var t) ? t : null;

    public async Task<(string Name, string Code, List<Friend> Friends)> OverviewAsync()
    {
        var profiles = (await SendAsync(HttpMethod.Get, "profiles?select=id,name,avatar,code")).EnumerateArray().ToDictionary(p => Text(p, "id")!);
        var presence = (await SendAsync(HttpMethod.Get, "presence?select=id,playing,seen")).EnumerateArray().ToDictionary(p => Text(p, "id")!);
        var links = await SendAsync(HttpMethod.Get, "friends?select=a,b,accepted");
        var friends = new List<Friend>();
        foreach (var link in links.EnumerateArray())
        {
            var incoming = Text(link, "b") == UserId;
            var other = Text(link, incoming ? "a" : "b")!;
            if (!profiles.TryGetValue(other, out var profile)) continue;
            var known = presence.TryGetValue(other, out var state);
            friends.Add(new(other, Text(profile, "name") ?? "Gracz", Text(profile, "avatar"), known ? Text(state, "playing") : null,
                known ? Time(state, "seen") : null, link.GetProperty("accepted").GetBoolean(), incoming));
        }
        var me = profiles.GetValueOrDefault(UserId);
        var found = me.ValueKind == JsonValueKind.Object;
        Avatar = found ? Text(me, "avatar") : null;
        return (found ? Text(me, "name") ?? "Gracz" : "Gracz", found ? Text(me, "code") ?? "" : "",
            friends.OrderByDescending(f => f.Online).ThenBy(f => f.Name).ToList());
    }

    public Task AddFriendAsync(string code) => SendAsync(HttpMethod.Post, "rpc/add_friend", new { friend_code = code });
    public Task AcceptAsync(string other) => SendAsync(HttpMethod.Patch, $"friends?a=eq.{other}&b=eq.{UserId}", new { accepted = true });
    public Task RemoveAsync(string other) => SendAsync(HttpMethod.Delete, $"friends?or=(and(a.eq.{other},b.eq.{UserId}),and(a.eq.{UserId},b.eq.{other}))");
    public Task HeartbeatAsync(string? playing) => SendAsync(HttpMethod.Patch, $"presence?id=eq.{UserId}", new { playing, seen = "now" });
    public Task SendMessageAsync(string other, string body) => SendAsync(HttpMethod.Post, "messages", new { receiver = other, body });

    private async Task<List<ChatMessage>> MessagesAsync(string query) =>
        (await SendAsync(HttpMethod.Get, $"messages?select=id,sender,body,created&{query}")).EnumerateArray()
            .Select(m => new ChatMessage(m.GetProperty("id").GetInt64(), Text(m, "sender")!, Text(m, "body") ?? "", Time(m, "created") ?? DateTimeOffset.UtcNow))
            .OrderBy(m => m.Id).ToList();

    public Task<List<ChatMessage>> ChatAsync(string other) =>
        MessagesAsync($"or=(and(sender.eq.{UserId},receiver.eq.{other}),and(sender.eq.{other},receiver.eq.{UserId}))&order=id.desc&limit=60");

    public Task<List<ChatMessage>> IncomingAsync(long after) =>
        MessagesAsync($"receiver=eq.{UserId}&id=gt.{after}&order=id.desc&limit=20");
}
