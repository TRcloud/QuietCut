using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SesKirp.Core;

public static class InPlaceEditor
{
    public static async Task<int> ApplyAsync(
        string video,
        SilenceResult result,
        string token,
        IProgress<string>? progress = null,
        CancellationToken ct = default,
        int delayMs = 60)
    {
        var totalFrames = (long)Math.Round(result.Total * result.Fps);
        var ad = Path.GetFileName(video);

        var sessiz = new List<(long a, long b)>();
        long onceki = 0;
        foreach (var seg in result.Keep.Append(new Segment(totalFrames, totalFrames)))
        {
            if (seg.StartFrame > onceki)
            {
                sessiz.Add((
                    TickHelper.FrameToTick(onceki, result.FpsNum, result.FpsDen),
                    TickHelper.FrameToTick(seg.StartFrame, result.FpsNum, result.FpsDen)));
            }
            onceki = seg.EndFrame;
        }

        using var client = new FilmCraftClient();
        await client.ConnectAsync(9886, token, ct);

        var seq = await client.CmdAsync("sequence.inspect", null, ct);

        var rate = seq.GetProperty("settings").GetProperty("frame_rate");
        long num = rate.GetProperty("num").GetInt64();
        long den = rate.GetProperty("den").GetInt64();
        long kare = TickHelper.TicksPerFrame(num, den);
        if (kare <= 0) kare = 1;

        long Snap(long t)
        {
            decimal ratio = (decimal)t / kare;
            return (long)(Math.Round(ratio) * kare);
        }

        async Task<List<JsonElement>> GetClipsAsync()
        {
            var s = await client.CmdAsync("sequence.inspect", null, ct);
            return VideoOne(s);
        }

        var initialClips = VideoOne(seq);
        var isler = new List<(long x, long y)>();
        foreach (var c in initialClips)
        {
            var name = c.GetProperty("name").GetString() ?? "";
            if (!string.Equals(name, ad, StringComparison.OrdinalIgnoreCase)) continue;
            if (Math.Abs(c.GetProperty("speed").GetDouble() - 1.0) > 0.0001) continue;
            if (c.GetProperty("reverse").GetBoolean()) continue;

            long sourceIn = c.GetProperty("sourceIn").GetInt64();
            long sourceOut = c.GetProperty("sourceOut").GetInt64();
            long start = c.GetProperty("start").GetInt64();

            foreach (var (a0, b0) in sessiz)
            {
                long a = Math.Max(a0, sourceIn);
                long b = Math.Min(b0, sourceOut);
                long x = Snap(start + a - sourceIn);
                long y = Snap(start + b - sourceIn);
                if (y - x >= kare) isler.Add((x, y));
            }
        }

        if (isler.Count == 0)
            throw new InvalidOperationException(
                $"Video 1'de '{ad}' için kesilecek yer bulunamadı.");

        JsonElement? FindClipAt(List<JsonElement> clips, long t)
        {
            foreach (var c in clips)
            {
                long cs = c.GetProperty("start").GetInt64();
                long ce = c.GetProperty("end").GetInt64();
                if (cs + kare / 2 < t && t < ce - kare / 2)
                    return c;
            }
            return null;
        }

        int sayac = 0, silinen = 0;
        var currentClips = initialClips;

        foreach (var (x, y) in isler.OrderByDescending(z => z.x))
        {
            ct.ThrowIfCancellationRequested();
            sayac++;

            bool razored = false;
            foreach (var t in new[] { y, x })
            {
                var c = FindClipAt(currentClips, t);
                if (c is not null)
                {
                    await client.CmdAsync("timeline.razor", new
                    {
                        time = t,
                        clip = c.Value.GetProperty("clip")
                    }, ct);
                    razored = true;
                    currentClips = await GetClipsAsync();
                }
            }

            if (!razored)
                currentClips = await GetClipsAsync();

            var hedef = currentClips.FirstOrDefault(c =>
                Math.Abs(c.GetProperty("start").GetInt64() - x) < kare / 2 &&
                c.GetProperty("end").GetInt64() <= y + kare / 2);

            if (hedef.ValueKind != JsonValueKind.Undefined)
            {
                await client.CmdAsync("edit.rippleDelete", new
                {
                    clips = new[] { hedef.GetProperty("clip") }
                }, ct);
                silinen++;
                currentClips = await GetClipsAsync();
            }

            progress?.Report($"{sayac}/{isler.Count}");
            if (delayMs > 0)
                await Task.Delay(delayMs, ct);
        }

        return silinen;
    }

    private static List<JsonElement> VideoOne(JsonElement sequence)
    {
        var tracks = sequence.GetProperty("video");
        if (tracks.GetArrayLength() == 0)
            throw new InvalidOperationException("Sequence'ta video kanalı yok.");
        return tracks[0].GetProperty("items").EnumerateArray().ToList();
    }
}