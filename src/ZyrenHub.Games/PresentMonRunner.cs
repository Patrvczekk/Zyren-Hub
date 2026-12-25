using System.Diagnostics;
using ZyrenHub.Core;

namespace ZyrenHub.Games;

public sealed class PresentMonRunner : IDisposable
{
    private Process? _process;
    public FrameBuffer Buffer { get; private set; } = new();
    public string LastError { get; private set; } = "";
    public bool Running => _process is { HasExited: false };

    public void Start(string exe, string processName)
    {
        Dispose();
        Buffer = new();
        LastError = "";
        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (var a in new[] { "--process_name", processName, "--output_stdout", "--v1_metrics",
                     "--session_name", "ZyrenHub", "--stop_existing_session" })
            info.ArgumentList.Add(a);
        var buffer = Buffer;
        _process = new Process { StartInfo = info };
        _process.OutputDataReceived += (_, e) => { if (e.Data is not null) buffer.Add(e.Data); };
        _process.ErrorDataReceived += (_, e) => { if (!string.IsNullOrWhiteSpace(e.Data)) LastError = e.Data; };
        _process.Start();
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
    }

    public void Dispose()
    {
        if (Running) _process!.Kill();
        _process?.Dispose();
        _process = null;
    }
}
