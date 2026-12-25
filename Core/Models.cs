using System;
using System.Collections.Generic;
using System.Linq;

namespace SesKirp.Core;

public record Segment(long StartFrame, long EndFrame)
{
    public long FrameCount => Math.Max(0, EndFrame - StartFrame);
}

public record SilenceResult(
    List<Segment> Keep,
    double Fps,
    double Total,
    long FpsNum,
    long FpsDen)
{
    public long KeptFrames => Keep.Sum(x => x.FrameCount);
    public double KeptSeconds => Fps > 0 ? KeptFrames / Fps : 0;
    public double SavedSeconds => Math.Max(0, Total - KeptSeconds);
    public double SavedPercent => Total > 0 ? (SavedSeconds / Total) * 100.0 : 0;
}

public record BatchItem(string VideoPath, string Status = "Bekliyor", string? OutputPath = null, string? Error = null);