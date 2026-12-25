using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SesKirp.Services;

namespace SesKirp.Core;

/// <summary>Videonun ses seviyelerine bakıp sessizlik eşiği önerir.</summary>
public static partial class AutoThreshold
{
    [GeneratedRegex(@"Peak_level=(-inf|-?[\d.]+)")]
    private static partial Regex PeakLevelRegex();

    public record Result(double Db, double Floor, double Loud)
    {
        /// <summary>Kısık ve yüksek sesler birbirine çok yakınsa sonuç güvenilmezdir.</summary>
        public bool LowContrast => Loud - Floor < 10;
    }

    /// <param name="sensitivity">0 = arka plan gürültüsü, 1 = yüksek ses seviyesi.</param>
    public static async Task<Result> AnalyzeAsync(
        string video, double sensitivity, CancellationToken ct = default)
    {
        var ffmpeg = ExeFinder.Find("ffmpeg.exe") ?? "ffmpeg";

        // 50 ms'lik pencerelerin tepe seviyesi (silencedetect de tepe değerine bakar).
        var psi = new ProcessStartInfo(ffmpeg);
        psi.ArgumentList.Add("-hide_banner");
        psi.ArgumentList.Add("-nostats");
        psi.ArgumentList.Add("-i");
        psi.ArgumentList.Add(video);
        psi.ArgumentList.Add("-vn");
        psi.ArgumentList.Add("-af");
        psi.ArgumentList.Add(
            "aresample=48000,asetnsamples=n=2400," +
            "astats=metadata=1:reset=1:measure_perchannel=none:measure_overall=Peak_level," +
            "ametadata=print:key=lavfi.astats.Overall.Peak_level");
        psi.ArgumentList.Add("-f");
        psi.ArgumentList.Add("null");
        psi.ArgumentList.Add("-");
        ExeFinder.EnrichPath(psi);

        var levels = new List<double>(2048);
        var exit = await ProcessRunner.RunStreamingAsync(
            psi,
            onStdErr: line =>
            {
                var m = PeakLevelRegex().Match(line);
                if (!m.Success) return;

                var val = m.Groups[1].Value;
                levels.Add(val == "-inf"
                    ? -90
                    : Math.Max(-90, double.Parse(val, CultureInfo.InvariantCulture)));
            },
            ct: ct);

        if (exit != 0)
            throw new InvalidOperationException($"Ses analizi başarısız (ffmpeg kod {exit}).");

        return FromLevels(levels, sensitivity);
    }

    public static Result FromLevels(IReadOnlyList<double> levels, double sensitivity)
    {
        if (levels.Count == 0)
            throw new InvalidOperationException("Ses seviyesi okunamadı.");

        var sorted = levels.OrderBy(x => x).ToArray();
        double At(double p) => sorted[(int)Math.Round(p * (sorted.Length - 1))];

        var floor = At(0.10);
        var loud = At(0.95);
        var db = Math.Clamp(Math.Round(floor + (loud - floor) * sensitivity), -60, -10);
        return new Result(db, floor, loud);
    }
}