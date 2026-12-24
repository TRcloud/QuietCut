using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using SesKirp.Services;

namespace SesKirp.Core;

/// <summary>Videonun ses seviyelerine bakıp sessizlik eşiği önerir.</summary>
public static class AutoThreshold
{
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
        var psi = new System.Diagnostics.ProcessStartInfo(
            ffmpeg,
            $"-hide_banner -nostats -i \"{video}\" -vn -af " +
            "aresample=48000,asetnsamples=n=2400," +
            "astats=metadata=1:reset=1:measure_perchannel=none:measure_overall=Peak_level," +
            "ametadata=print:key=lavfi.astats.Overall.Peak_level -f null -");
        ExeFinder.EnrichPath(psi);

        var (exit, _, log) = await ProcessRunner.RunAsync(psi, null, ct);
        if (exit != 0)
            throw new InvalidOperationException($"Ses analizi başarısız (ffmpeg kod {exit}).");

        var levels = Regex.Matches(log, @"Peak_level=(-inf|-?[\d.]+)")
            .Select(m => m.Groups[1].Value == "-inf"
                ? -90
                : Math.Max(-90, double.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture)))
            .ToList();

        return FromLevels(levels, sensitivity);
    }

    public static Result FromLevels(List<double> levels, double sensitivity)
    {
        if (levels.Count == 0)
            throw new InvalidOperationException("Ses seviyesi okunamadı.");

        levels.Sort();
        double At(double p) => levels[(int)Math.Round(p * (levels.Count - 1))];

        var floor = At(0.10);
        var loud = At(0.95);
        var db = Math.Clamp(Math.Round(floor + (loud - floor) * sensitivity), -60, -10);
        return new Result(db, floor, loud);
    }
}