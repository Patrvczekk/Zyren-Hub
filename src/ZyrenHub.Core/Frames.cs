using System.Globalization;

namespace ZyrenHub.Core;

public sealed record FrameStats(int Frames, double Fps, double Low1Fps, double FrameTimeMs);

public sealed class FrameBuffer
{
    private readonly object _gate = new();
    private readonly Queue<double> _ms = new();
    private int _column = -1;

    /// <summary>Przyjmuje linie CSV z PresentMon (--v1_metrics): najpierw nagłówek.</summary>
    public void Add(string line)
    {
        var cells = line.Split(',');
        lock (_gate)
        {
            if (_column < 0)
                _column = Array.FindIndex(cells, c => c.Equals("msBetweenPresents", StringComparison.OrdinalIgnoreCase));
            else if (_column < cells.Length && double.TryParse(cells[_column], CultureInfo.InvariantCulture, out var ms) && ms > 0)
            {
                _ms.Enqueue(ms);
                while (_ms.Count > 20000) _ms.Dequeue();
            }
        }
    }

    public double[] Frames() { lock (_gate) return _ms.ToArray(); }

    /// <summary>1% low = FPS ze średniego czasu 1% najwolniejszych klatek.</summary>
    public FrameStats? Stats()
    {
        var all = Frames();
        if (all.Length == 0) return null;
        var avg = all.Average();
        var slow = all.OrderDescending().Take(Math.Max(1, all.Length / 100)).Average();
        return new(all.Length, 1000 / avg, 1000 / slow, avg);
    }
}
