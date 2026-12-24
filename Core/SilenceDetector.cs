using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SesKirp.Services;

namespace SesKirp.Core;

public class SilenceDetector
{
    public async Task<SilenceResult> DetectAsync(
        string video,
        double db = -35,
        double min = 0.5,
        double pad = 0.1,
        CancellationToken ct = default)
    {
        var ffprobe = ExeFinder.Find("ffprobe.exe") ?? "ffprobe";
        var ffmpeg = ExeFinder.Find("ffmpeg.exe") ?? "ffmpeg";

        var (total, num, den) = await ProbeAsync(ffprobe, video, ct);
        double fps = (double)num / den;

        var psi = new System.Diagnostics.ProcessStartInfo(
            ffmpeg,
            $"-hide_banner -nostats -i \"{video}\" -vn " +
            $"-af silencedetect=noise={db.ToString(CultureInfo.InvariantCulture)}dB:d={min.ToString(CultureInfo.InvariantCulture)} -f null -");
        ExeFinder.EnrichPath(psi);

        var (exit, _, log) = await ProcessRunner.RunAsync(psi, null, ct);
        if (exit != 0)
        {
            var tail = string.Join("\n", log.Trim().Split('\n').TakeLast(3));
            throw new InvalidOperationException($"ffmpeg hata verdi (kod {exit}): {tail}");
        }

        var starts = Regex.Matches(log, @"silence_start: (-?[\d.]+)")
            .Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToList();
        var ends = Regex.Matches(log, @"silence_end: (-?[\d.]+)")
            .Select(m => double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))
            .ToList();

        while (ends.Count < starts.Count) ends.Add(total);

        var keepSec = new List<(double s, double e)>();
        double cur = 0;
        for (int i = 0; i < starts.Count; i++)
        {
            var s = starts[i] > 0 ? starts[i] + pad : 0;
            var e = ends[i] < total - 0.05 ? ends[i] - pad : total;
            if (e <= s) continue;
            if (s > cur) keepSec.Add((cur, s));
            cur = e;
        }
        if (total > cur) keepSec.Add((cur, total));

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
        var psi = new System.Diagnostics.ProcessStartInfo(
            ffprobe,
            "-v error -show_entries " +
            "format=duration:stream=codec_type,r_frame_rate,avg_frame_rate:stream_disposition=attached_pic " +
            $"-of json \"{video}\"");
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

            // Kapak resmi de "video" akışı olarak görünür; atla.
            if (s.TryGetProperty("disposition", out var disp) &&
                disp.TryGetProperty("attached_pic", out var pic) && pic.GetInt32() == 1) continue;

            // Değişken kare hızlı kayıtlarda r_frame_rate 90000/1 gibi saçma olabilir.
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