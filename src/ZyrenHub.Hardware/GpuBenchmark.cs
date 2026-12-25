using System.Diagnostics;
using ComputeSharp;

namespace ZyrenHub.Hardware;

[ThreadGroupSize(DefaultThreadGroupSizes.X)]
[GeneratedComputeShaderDescriptor]
internal readonly partial struct LoadShader(ReadWriteBuffer<float> buffer) : IComputeShader
{
    public void Execute()
    {
        float x = ThreadIds.X * 0.0001f;
        for (int i = 0; i < 256; i++) x = Hlsl.Sin(x) + 1.0001f;
        buffer[ThreadIds.X] = x;
    }
}

public static class GpuBenchmark
{
    /// <summary>Syntetyczny test obliczeniowy; wynik w milionach iteracji na sekundę.</summary>
    public static (string Device, double Score) Run(TimeSpan duration)
    {
        var device = GraphicsDevice.GetDefault();
        using var buffer = device.AllocateReadWriteBuffer<float>(1 << 18);
        long runs = 0;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < duration) { device.For(buffer.Length, new LoadShader(buffer)); runs++; }
        return (device.Name, runs * (double)buffer.Length * 256 / clock.Elapsed.TotalSeconds / 1e6);
    }
}
