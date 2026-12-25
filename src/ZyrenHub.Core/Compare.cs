namespace ZyrenHub.Core;

public static class Compare
{
    /// <summary>Porównuje tylko testy wykonane przy tej samej liczbie wątków.</summary>
    public static string Text(BenchmarkResult now, BenchmarkResult before)
    {
        if (now.Threads != before.Threads) return "Inne warunki testu, brak porównania.";
        static string Change(double a, double b) => b > 0 ? $"{(a - b) / b * 100:+0;-0;0}%" : "brak";
        return $"Zmiana: CPU {Change(now.Cpu, before.Cpu)}, RAM {Change(now.Ram, before.Ram)}, dysk {Change(now.Disk, before.Disk)}";
    }

    /// <summary>Skaluje do 0–100 względem największej wartości.</summary>
    public static double[] Normalize(IReadOnlyList<double> values)
    {
        var max = values.DefaultIfEmpty().Max();
        return values.Select(v => max > 0 ? v / max * 100 : 0).ToArray();
    }
}
