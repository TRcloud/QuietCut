using System;
using System.IO;
using System.Text.Json;

namespace SesKirp.Services;

public class AppSettings
{
    public double Esik { get; set; } = -35;
    public double Min { get; set; } = 0.5;
    public double Pay { get; set; } = 0.1;
    public bool Otomatik { get; set; } = true;
    public double Hassasiyet { get; set; } = 0.35;
}

public static class SettingsService
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SesKirp");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(
                           System.IO.File.ReadAllText(FilePath)) ?? new();
        }
        catch { }
        return new AppSettings();
    }

    public static void Save(AppSettings s)
    {
        // Ayar kaydedilemese bile pencere kapanırken uygulama çökmesin.
        try
        {
            Directory.CreateDirectory(Dir);
            System.IO.File.WriteAllText(
                FilePath,
                JsonSerializer.Serialize(s, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}