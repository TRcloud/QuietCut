using System;

namespace SesKirp.Core;

public static class TickHelper
{
    public const long TicksPerSecond = 254_016_000_000L;

    public static long FrameToTick(long frame, long fpsNum, long fpsDen)
    {
        if (fpsNum <= 0) return 0;
        return (long)((decimal)frame * TicksPerSecond * fpsDen / fpsNum);
    }

    public static long TicksPerFrame(long fpsNum, long fpsDen)
    {
        if (fpsNum <= 0) return 0;
        return (long)((decimal)TicksPerSecond * fpsDen / fpsNum);
    }
}