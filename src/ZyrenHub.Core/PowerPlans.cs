using System.Text.RegularExpressions;

namespace ZyrenHub.Core;

public sealed record PowerPlan(string Id, string Name);

public static class PowerPlans
{
    /// <summary>Czyta wynik "powercfg /list" i /getactivescheme niezależnie od języka Windows.</summary>
    public static List<PowerPlan> Parse(string output) =>
        Regex.Matches(output, @"([0-9a-fA-F]{8}(?:-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12})\s+\(([^\r\n]*)\)")
            .Select(m => new PowerPlan(m.Groups[1].Value, m.Groups[2].Value)).ToList();
}
