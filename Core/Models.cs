using System;
using System.Collections.Generic;
using System.Text;

namespace SesKirp.Core
{
    public record Segment(long StartFrame, long EndFrame);

    public record SilenceResult(
        List<Segment> Keep,
        double Fps,
        double Total,
        long FpsNum,
        long FpsDen
        );
}
