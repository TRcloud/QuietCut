using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SesKirp.Services;

namespace SesKirp.Core;

public partial class SilenceDetector
{
    [GeneratedRegex(@"silence_start:\s*(-?[\d.]+)")]
    private static partial Regex SilenceStartRegex();

    [GeneratedRegex(@"silence_end:\s*(-?[\d.]+)")]
    private static partial Regex SilenceEndRegex();

    [GeneratedRegex(@"time=(\d+):(\d+):([\d.]+)")]
    private static partial Regex ProgressTimeRegex();

    public async Task<SilenceResult> DetectAsync(
            string video,
            double db = -35,
            double min = 0.5,
            double pad = 0.1,
            CancellationToken ct = default,
            IProgress<double>? progress = null,
            double minKeep = 0.25,
            double mergeGap = 0.25)
    {
        var ffprobe = ExeFinder.Find("ffprobe.exe") ?? "ffprobe";
        var ffmpeg = ExeFinder.Find("ffmpeg.exe") ?? "ffmpeg";

        var (total, num, den) = await ProbeAsync(ffprobe, video, ct);
        double fps = (double)num / den;

        var psi = new ProcessStartInfo(ffmpeg);
        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(video);
        psi.ArgumentList.Add("-vn");
        psi.ArgumentList.Add("-af");
        psi.ArgumentList.Add(
            $"silencedetect=noise={db.ToString(CultureInfo.InvariantCulture)}dB:d={min.ToString(CultureInfo.InvariantCulture)}");
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add("null");
        psi.ArgumentList.Add("-");
        ExeFinder.EnrichPath(psi);

        var silences = new List<(double Start, double End)>();
        double? pendingStart = null;
        var tailLines = new Queue<string>(4);

        var exit = await ProcessRunner.RunStreamingAsync(
            psi,
            onStdErr: line =>
            {
                if (tailLines.Count == 3) tailLines.Dequeue();
                tailLines.Enqueue(line);

                var sm = SilenceStartRegex().Match(line);
                if (sm.Success && double.TryParse(sm.Groups[1].Value, CultureInfo.InvariantCulture, out var st))
                {
                    pendingStart = Math.Max(0, st);
                    return;
                }

                var em = SilenceEndRegex().Match(line);
                if (em.Success && double.TryParse(em.Groups[1].Value, CultureInfo.InvariantCulture, out var en))
                {
                    if (pendingStart.HasValue)
                    {
                        silences.Add((pendingStart.Value, Math.Clamp(en, 0, total)));
                        pendingStart = null;
                    }
                    return;
                }

                if (progress != null && total > 0)
                {
                    var tm = ProgressTimeRegex().Match(line);
                    if (tm.Success)
                    {
                        var sec =
                            int.Parse(tm.Groups[1].Value, CultureInfo.InvariantCulture) * 3600 +
                            int.Parse(tm.Groups[2].Value, CultureInfo.InvariantCulture) * 60 +
                            double.Parse(tm.Groups[3].Value, CultureInfo.InvariantCulture);
                        progress.Report(Math.Clamp(sec / total, 0, 1));
                    }
                }
            },
            ct: ct);

        if (exit != 0)
        {
            var tail = string.Join("\n", tailLines);
            throw new InvalidOperationException($"ffmpeg hata verdi (kod {exit}): {tail}");
        }

        if (pendingStart.HasValue)
            silences.Add((pendingStart.Value, total));

        progress?.Report(1.0);

        // 1. Ham sesli aralıkları çıkar (pad uygulanmış)
        var rawKeep = new List<(double s, double e)>();
        double cur = 0;
        foreach (var (rawStart, rawEnd) in silences)
        {
            var s = rawStart > 0 ? rawStart + pad : 0;
            var e = rawEnd < total - 0.05 ? rawEnd - pad : total;
            if (e <= s) continue;
            if (s > cur) rawKeep.Add((cur, s));
            cur = e;
        }
        if (total > cur) rawKeep.Add((cur, total));

        // B3: Birleştirme boşluğu, kullanıcının seçtiği etkin sessizlikten (min - 2 * pad) büyük olamaz
        var gap = Math.Min(mergeGap, Math.Max(0, min - 2 * pad));

        // B2: ÖNCE birbirine yakın parçaları birleştir (mergeGap yerine gap kullan)
        var merged = new List<(double s, double e)>();
        foreach (var seg in rawKeep)
        {
            if (merged.Count > 0 && (seg.s - merged[^1].e) < gap)
            {
                merged[^1] = (merged[^1].s, seg.e);
            }
            else
            {
                merged.Add(seg);
            }
        }

        // B2: SONRA hala çok kısa kalan tekil gürültü / tıkırtı parçalarını ele (minKeep)
        var keepSec = merged
            .Where((x, i) => (x.e - x.s) >= minKeep
                || (i > 0 && x.s - merged[i - 1].e < 0.3)
                || (i < merged.Count - 1 && merged[i + 1].s - x.e < 0.3))
            .ToList();

        // Eğer filtreleme her şeyi sildiyse, birleştirilmiş listeye dön (tümü sessiz hatası almamak için)
        if (keepSec.Count == 0)
            keepSec = merged;

        var frames = keepSec
            .Select(x => new Segment(
                (long)Math.Round(x.s * fps),
                (long)Math.Round(x.e * fps)))
            .Where(x => x.EndFrame > x.StartFrame)
            .ToList();

        if (frames.Count == 0)
            throw new InvalidOperationException(
                "Videonun tamamı sessiz görünüyor. Eşik değerini düşür (örn. -45 dB).");

        return new SilenceResult(frames, fps, total, num, den);
    }

    private static async Task<(double total, long num, long den)> ProbeAsync(
        string ffprobe, string video, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(ffprobe);
        psi.ArgumentList.Add("-v");
        psi.ArgumentList.Add("error");
        psi.ArgumentList.Add("-show_entries");
        psi.ArgumentList.Add("format=duration:stream=codec_type,r_frame_rate,avg_frame_rate:stream_disposition=attached_pic");
        psi.ArgumentList.Add("-of");
        psi.ArgumentList.Add("json");
        psi.ArgumentList.Add(video);
        ExeFinder.EnrichPath(psi);

        var (exit, json, err) = await ProcessRunner.RunAsync(psi, null, ct);
        if (exit != 0)
            throw new InvalidOperationException($"ffprobe hata verdi: {err}");

        using var d = JsonDocument.Parse(json);
        if (!d.RootElement.GetProperty("format").TryGetProperty("duration", out var dur) ||
            !double.TryParse(dur.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var total))
            throw new InvalidOperationException("Videonun süresi okunamadı.");

        (long num, long den)? rate = null;
        var hasAudio = false;
        foreach (var s in d.RootElement.GetProperty("streams").EnumerateArray())
        {
            var type = s.GetProperty("codec_type").GetString();
            if (type == "audio") hasAudio = true;
            if (type != "video" || rate != null) continue;

            if (s.TryGetProperty("disposition", out var disp) &&
                disp.TryGetProperty("attached_pic", out var pic) && pic.GetInt32() == 1) continue;

            rate = ParseRate(s, "r_frame_rate") ?? ParseRate(s, "avg_frame_rate");
        }

        if (!hasAudio)
            throw new InvalidOperationException("Videoda ses kanalı yok, sessizlik aranamaz.");

        var (num, den) = rate ?? (30, 1);
        return (total, num, den);
    }

    private static (long num, long den)? ParseRate(JsonElement stream, string name)
    {
        if (!stream.TryGetProperty(name, out var value)) return null;

        var parts = (value.GetString() ?? "").Split('/');
        if (parts.Length != 2 ||
            !long.TryParse(parts[0], out var num) || !long.TryParse(parts[1], out var den) ||
            num <= 0 || den <= 0 || (double)num / den > 240)
            return null;

        return (num, den);
    }
}