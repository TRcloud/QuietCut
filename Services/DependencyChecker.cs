using System;
using System.Collections.Generic;
using System.Text;

namespace SesKirp.Services;

public static class DependencyChecker
{
    public static (bool ffmpeg, bool ffprobe, bool filmcraftCli, bool filmcraftApp) Check()
    {
        return (
            ExeFinder.Find("ffmpeg.exe") != null,
            ExeFinder.Find("ffprobe.exe") != null,
            ExeFinder.Find("filmcraft-cli.exe") != null,
            ExeFinder.Find("filmcraft.exe") != null
        );
    }
}