using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace SesKirp.Services;

public static class ExeFinder
{
    public static string? Find(string exeName)
    {
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, exeName),
            Path.Combine(local, "Microsoft", "WinGet", "Links", exeName),
            Path.Combine(local, "Programs", "ArtCraft", "FilmCraft", exeName),
            Path.Combine(pf, "ArtCraft", "FilmCraft", exeName)
        };

        foreach (var c in candidates)
            if (File.Exists(c)) return c;

        // "where" süreci başlatmak yerine PATH'i doğrudan tara.
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var full = Path.Combine(dir.Trim().Trim('"'), exeName);
            if (File.Exists(full)) return full;
        }

        return null;
    }

    public static void EnrichPath(ProcessStartInfo psi)
    {
        var links = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Microsoft", "WinGet", "Links");

        if (!Directory.Exists(links)) return;

        var current = psi.Environment.TryGetValue("PATH", out var p) && !string.IsNullOrEmpty(p)
            ? p
            : Environment.GetEnvironmentVariable("PATH") ?? "";

        if (!current.Contains(links, StringComparison.OrdinalIgnoreCase))
            psi.Environment["PATH"] = links + ";" + current;
    }

    public static string? FindFilmCraftApp() => Find("filmcraft.exe");
    public static string? FindFilmCraftCli() => Find("filmcraft-cli.exe");
}