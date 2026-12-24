using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SesKirp.Services;

namespace SesKirp.Core;

public static class ProjectBuilder
{
    public static async Task<string> BuildAsync(
        string video,
        SilenceResult result,
        CancellationToken ct = default)
    {
        var cli = ExeFinder.Find("filmcraft-cli.exe")
                  ?? throw new InvalidOperationException(
                      "filmcraft-cli.exe bulunamadı. FilmCraft'ı kurup tekrar dene.");

        var outPath = NextFreePath(video);

        var impPsi = new ProcessStartInfo(cli);
        foreach (var arg in new[] { "--save-as", outPath, "import", video })
            impPsi.ArgumentList.Add(arg);
        ExeFinder.EnrichPath(impPsi);

        var done = false;
        try
        {
            var (exit1, stdout1, stderr1) = await ProcessRunner.RunAsync(impPsi, null, ct);
            if (exit1 != 0)
                throw new InvalidOperationException($"filmcraft-cli import hatası: {stderr1}\n{stdout1}");

            using var impDoc = JsonDocument.Parse(stdout1);
            var items = impDoc.RootElement.GetProperty("items");
            if (items.GetArrayLength() == 0)
                throw new InvalidOperationException($"FilmCraft videoyu içe aktaramadı: {stdout1}");
            var item = items[0].Clone();

            var sb = new StringBuilder();
            sb.AppendLine(JsonSerializer.Serialize(new
            {
                id = "file.newSequence",
                @params = new { name = "Kesik", fps = result.Fps }
            }));

            long pos = 0;
            for (int i = 0; i < result.Keep.Count; i++)
            {
                var seg = result.Keep[i];
                var durationFrames = seg.EndFrame - seg.StartFrame;

                sb.AppendLine(JsonSerializer.Serialize(new
                {
                    id = "timeline.place",
                    @params = new
                    {
                        item,
                        track = "V1",
                        time = TickHelper.FrameToTick(pos, result.FpsNum, result.FpsDen),
                        sourceIn = TickHelper.FrameToTick(seg.StartFrame, result.FpsNum, result.FpsDen),
                        duration = TickHelper.FrameToTick(durationFrames, result.FpsNum, result.FpsDen),
                        matchSequence = i == 0
                    }
                }));

                pos += durationFrames;
            }

            var runPsi = new ProcessStartInfo(cli);
            foreach (var arg in new[] { "--project", outPath, "--save", "run", "-" })
                runPsi.ArgumentList.Add(arg);
            ExeFinder.EnrichPath(runPsi);

            var (exit2, stdout2, stderr2) =
                await ProcessRunner.RunAsync(runPsi, sb.ToString(), ct);

            if (exit2 != 0)
                throw new InvalidOperationException($"filmcraft-cli run hatası: {stderr2}\n{stdout2}");

            done = true;
            return outPath;
        }
        finally
        {
            // Yarım kalan proje dosyasını bırakma (bu çalıştırmada oluşturuldu).
            if (!done && File.Exists(outPath))
            {
                try { File.Delete(outPath); }
                catch (IOException) { }
            }
        }
    }

    private static string NextFreePath(string video)
    {
        var dir = Path.GetDirectoryName(video)!;
        var name = Path.GetFileNameWithoutExtension(video) + "_kesik";

        var path = Path.Combine(dir, name + ".fcproj");
        for (int n = 2; File.Exists(path); n++)
            path = Path.Combine(dir, $"{name}_{n}.fcproj");
        return path;
    }
}
