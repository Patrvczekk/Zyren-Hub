namespace ZyrenHub.Core;

public static class NetworkCheck
{
    public static Finding? Evaluate(IReadOnlyList<long?> pings)
    {
        var ok = pings.Where(p => p is not null).Select(p => p!.Value).ToList();
        var evidence = $"Odpowiedzi: {ok.Count}/{pings.Count}" + (ok.Count > 0 ? $", średnio {ok.Average():0} ms" : "");
        if (ok.Count < pings.Count)
            return new("Utracone odpowiedzi ping", "Informacja", evidence, "Sprawdź kabel lub Wi-Fi. Niektóre sieci blokują ping.");
        return ok.Count > 0 && ok.Average() > 100
            ? new("Duże opóźnienie sieci", "Informacja", evidence, "Sprawdź, czy coś w tle nie pobiera danych.") : null;
    }

    public static async Task<Finding?> RunAsync()
    {
        var results = new List<long?>();
        using var ping = new System.Net.NetworkInformation.Ping();
        for (var i = 0; i < 4; i++)
        {
            try
            {
                var r = await ping.SendPingAsync("1.1.1.1", 2000);
                results.Add(r.Status == System.Net.NetworkInformation.IPStatus.Success ? r.RoundtripTime : null);
            }
            catch (System.Net.NetworkInformation.PingException) { results.Add(null); }
        }
        return Evaluate(results);
    }
}
