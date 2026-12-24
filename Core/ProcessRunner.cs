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
        psi.UseShellExecute = false;
        psi.CreateNoWindow = true;
        psi.RedirectStandardOutput = true;
        psi.RedirectStandardError = true;
        psi.RedirectStandardInput = stdin != null;
        psi.StandardOutputEncoding = Utf8;
        psi.StandardErrorEncoding = Utf8;
        // Yalnızca stdin yönlendirilirken verilebilir, yoksa Process.Start hata fırlatır.
        if (stdin != null) psi.StandardInputEncoding = Utf8;

        ct.ThrowIfCancellationRequested();

        using var p = new Process { StartInfo = psi };
        if (!p.Start())
            throw new InvalidOperationException($"Süreç başlatılamadı: {psi.FileName}");

        using var reg = ct.Register(() =>
        {
            try { if (!p.HasExited) p.Kill(entireProcessTree: true); }
            catch { }
        });

        var outTask = p.StandardOutput.ReadToEndAsync();
        var errTask = p.StandardError.ReadToEndAsync();

        if (stdin != null)
        {
            try
            {
                await p.StandardInput.WriteAsync(stdin);
                p.StandardInput.Close();
            }
            catch (IOException) { /* süreç erken kapandı; asıl hata stderr'de */ }
        }

        await p.WaitForExitAsync(ct);
        var result = (p.ExitCode, await outTask, await errTask);
        ct.ThrowIfCancellationRequested();
        return result;
    }
}