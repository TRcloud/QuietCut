using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace SesKirp.Core;

public static class ProcessRunner
{
    // BOM'suz UTF-8: Encoding.UTF8 stdin'e BOM yazar ve filmcraft-cli ilk satırı okuyamaz.
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public static async Task<(int ExitCode, string StdOut, string StdErr)> RunAsync(
        ProcessStartInfo psi,
        string? stdin = null,
        CancellationToken ct = default)
    {
        Configure(psi, redirectStdin: stdin != null);
        ct.ThrowIfCancellationRequested();

        using var p = new Process { StartInfo = psi };
        if (!p.Start())
            throw new InvalidOperationException($"Süreç başlatılamadı: {psi.FileName}");

        using var reg = ct.Register(() =>
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
            catch { }
        });

        var outTask = p.StandardOutput.ReadToEndAsync(ct);
        var errTask = p.StandardError.ReadToEndAsync(ct);

        if (stdin != null)
        {
            try
            {
                await p.StandardInput.WriteAsync(stdin.AsMemory(), ct);
                p.StandardInput.Close();
            }
            catch (IOException) { /* süreç erken kapandı; asıl hata stderr'de */ }
        }

        await p.WaitForExitAsync(ct);
        var stdOut = await outTask;
        var stdErr = await errTask;
        ct.ThrowIfCancellationRequested();
        return (p.ExitCode, stdOut, stdErr);
    }

    public static async Task<int> RunStreamingAsync(
        ProcessStartInfo psi,
        Action<string>? onStdOut = null,
        Action<string>? onStdErr = null,
        CancellationToken ct = default)
    {
        Configure(psi, redirectStdin: false);
        ct.ThrowIfCancellationRequested();

        using var p = new Process { StartInfo = psi };
        if (!p.Start())
            throw new InvalidOperationException($"Süreç başlatılamadı: {psi.FileName}");

        using var reg = ct.Register(() =>
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
            catch { }
        });

        var outTask = PumpAsync(p.StandardOutput, onStdOut, ct);
        var errTask = PumpAsync(p.StandardError, onStdErr, ct);

        await p.WaitForExitAsync(ct);
        await Task.WhenAll(outTask, errTask);
        ct.ThrowIfCancellationRequested();
        return p.ExitCode;
    }

    private static void Configure(ProcessStartInfo psi, bool redirectStdin)
    {
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.RedirectStandardInput = redirectStdin;
        psi.StandardOutputEncoding = Utf8;
        psi.StandardErrorEncoding = Utf8;
        if (redirectStdin) psi.StandardInputEncoding = Utf8;
    }

    private static async Task PumpAsync(StreamReader reader, Action<string>? onLine, CancellationToken ct)
    {
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            onLine?.Invoke(line);
        }
    }
}