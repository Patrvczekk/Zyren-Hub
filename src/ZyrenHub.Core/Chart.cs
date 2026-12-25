namespace ZyrenHub.Core;

public static class Chart
{
    /// <summary>Punkty wykresu 0–100%. Najnowszy pomiar jest przy prawej krawędzi.</summary>
    public static List<(double X, double Y)> Points(IReadOnlyList<double> values, int capacity, double width, double height) =>
        values.Select((v, i) => (width * (capacity - values.Count + i) / (capacity - 1), height * (1 - Math.Clamp(v, 0, 100) / 100))).ToList();
}
