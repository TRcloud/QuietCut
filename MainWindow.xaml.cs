using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using SesKirp.Core;
using SesKirp.Services;
using Wpf.Ui.Controls;

namespace SesKirp;

public partial class MainWindow : FluentWindow
{
    private const int Port = 9886;

    private readonly SilenceDetector _detector = new();
    private CancellationTokenSource? _cts;
    private string _token = "";
    private string? _outputPath;
    private string _videoPath = "";
    private double _sensitivity = 0.35;

    public MainWindow()
    {
        InitializeComponent();

        // Windows ölçeklendirmesi açıkken (%125, %150) pencere ekrana taşmasın.
        Width = Math.Min(Width, SystemParameters.WorkArea.Width * 0.9);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height * 0.85);
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
        Loaded += OnLoaded;
        Closing += (_, _) =>
        {
            _cts?.Cancel();
            SaveSettings();
        };
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        var s = SettingsService.Load();
        EsikSlider.Value = s.Esik;
        MinSlider.Value = s.Min;
        PaySlider.Value = s.Pay;
        AutoBox.IsChecked = s.Otomatik;
        _sensitivity = s.Hassasiyet;
        OnAutoChanged(this, e);

        await CheckDependenciesAsync();
    }

    private async void Recheck(object sender, RoutedEventArgs e) => await CheckDependenciesAsync();

    private async Task CheckDependenciesAsync()
    {
        var (ff, fp, fcCli, fcApp) = await Task.Run(DependencyChecker.Check);
        static string Mark(bool ok) => ok ? "✓" : "✗";
        DepText.Text = (ff && fp && fcCli && fcApp ? "Her şey hazır   ·   " : "Eksik araç var   ·   ") +
            $"FFmpeg {Mark(ff)}   FFprobe {Mark(fp)}   FilmCraft CLI {Mark(fcCli)}   FilmCraft {Mark(fcApp)}";
    }

    private void SaveSettings() =>
        SettingsService.Save(new AppSettings
        {
            Esik = EsikSlider.Value,
            Min = MinSlider.Value,
            Pay = PaySlider.Value,
            Otomatik = AutoBox.IsChecked == true,
            Hassasiyet = _sensitivity
        });

    private void ApplyPreset(object sender, RoutedEventArgs e)
    {
        var v = ((string)((FrameworkElement)sender).Tag)
            .Split(';')
            .Select(x => double.Parse(x, CultureInfo.InvariantCulture))
            .ToArray();
        if (AutoBox.IsChecked != true) EsikSlider.Value = v[0];
        MinSlider.Value = v[1];
        PaySlider.Value = v[2];
        _sensitivity = v[3];
        Status($"'{((System.Windows.Controls.ContentControl)sender).Content}' tarzı seçildi.");
    }

    private void OnAutoChanged(object sender, RoutedEventArgs e)
    {
        // XAML yüklenirken denetimler henüz hazır olmayabilir.
        if (EsikSlider is null || EsikValue is null) return;

        var auto = AutoBox.IsChecked == true;
        EsikSlider.IsEnabled = !auto;
        EsikValue.Text = auto ? "otomatik" : $"{EsikSlider.Value:0} dB";
    }

    private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (EsikValue is null || AutoBox is null) return;
        EsikValue.Text = $"{e.NewValue:0} dB";
    }

    private void Browse(object sender, RoutedEventArgs e) => PickVideo();

    private void BrowseByClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => PickVideo();

    private void PickVideo()
    {
        var d = new OpenFileDialog
        {
            Filter = "Video|*.mp4;*.mkv;*.mov;*.avi;*.webm|Tüm dosyalar|*.*"
        };
        if (d.ShowDialog() == true) SetVideo(d.FileName);
    }

    private void BrowseProject(object sender, RoutedEventArgs e)
    {
        var d = new OpenFileDialog { Filter = "FilmCraft projesi|*.fcproj" };
        if (d.ShowDialog() == true) ProjectPath.Text = d.FileName;
    }

    private void SetVideo(string path)
    {
        _videoPath = path;
        FileName.Text = Path.GetFileName(path);
        FileDir.Text = Path.GetDirectoryName(path) ?? "";
        SummaryPanel.Visibility = Visibility.Collapsed;
        ShowButton.Visibility = Visibility.Collapsed;
        Status("Video seçildi.");
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        e.Effects = _cts is null && e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        e.Handled = true;
        if (_cts is null && e.Data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
        {
            if (files[0].EndsWith(".fcproj", StringComparison.OrdinalIgnoreCase))
            {
                ProjectPath.Text = files[0];
                ModeInPlace.IsChecked = true;
            }
            else SetVideo(files[0]);
        }
    }

    private int Mode => ModeLive.IsChecked == true ? 1 : ModeInPlace.IsChecked == true ? 2 : 0;

    private void OnModeChanged(object sender, RoutedEventArgs e)
    {
        if (RunButton is null || ProjectPanel is null) return;

        RunButton.Content = Mode switch
        {
            1 => "Başlat ve diz",
            2 => "Yerinde uygula",
            _ => "Proje üret"
        };
        ProjectPanel.Visibility = Mode == 2 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Run(object sender, RoutedEventArgs e)
    {
        var video = _videoPath;
        if (!File.Exists(video))
        {
            Status("Önce geçerli bir video seç.");
            return;
        }

        var mode = Mode;
        using var cts = new CancellationTokenSource();
        _cts = cts;
        _outputPath = null;

        try
        {
            SetBusy(true);
            SaveSettings();
            SummaryPanel.Visibility = Visibility.Collapsed;

            switch (mode)
            {
                case 1: await RunLiveAsync(video, cts.Token); break;
                case 2: await RunInPlaceAsync(video, cts.Token); break;
                default: await RunOfflineAsync(video, cts.Token); break;
            }
        }
        catch (OperationCanceledException)
        {
            Status(mode == 0
                ? "İptal edildi."
                : "İptal edildi. Yarım kalan değişiklikleri FilmCraft'ta Ctrl+Z ile geri alabilirsin.");
        }
        catch (Exception ex) { Status("Hata: " + ex.Message); }
        finally
        {
            _cts = null;
            SetBusy(false);
        }
    }

    private void Cancel(object sender, RoutedEventArgs e) => _cts?.Cancel();

    private async Task<SilenceResult> DetectAsync(string video, CancellationToken ct)
    {
        var db = EsikSlider.Value;

        if (AutoBox.IsChecked == true)
        {
            Status("Ses seviyesi analiz ediliyor...");
            var auto = await AutoThreshold.AnalyzeAsync(video, _sensitivity, ct);
            db = auto.Db;
            EsikSlider.Value = db;
            EsikValue.Text = $"otomatik: {db:0} dB";
            Log($"Otomatik eşik {db:0} dB (arka plan {auto.Floor:0} dB, yüksek ses {auto.Loud:0} dB).");
            if (auto.LowContrast)
                Log("Uyarı: ses seviyesi hep birbirine yakın, sonucu kontrol et.");
        }

        Status("Sessizlikler taranıyor...");
        var result = await _detector.DetectAsync(video, db, MinSlider.Value, PaySlider.Value, ct);

        var kept = result.Keep.Sum(k => k.EndFrame - k.StartFrame) / result.Fps;
        var percent = result.Total > 0 ? Math.Max(0, 1 - kept / result.Total) * 100 : 0;

        StatOld.Text = Time(result.Total);
        StatNew.Text = Time(kept);
        StatPercent.Text = $"%{percent:0}";
        StatParts.Text = result.Keep.Count.ToString();
        SummaryPanel.Visibility = Visibility.Visible;
        Log($"{result.Keep.Count} sesli parça. Süre: {Time(result.Total)} → {Time(kept)}.");
        return result;

        static string Time(double seconds) =>
            TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");
    }

    private async Task RunOfflineAsync(string video, CancellationToken ct)
    {
        var result = await DetectAsync(video, ct);

        Status("Proje yazılıyor...");
        _outputPath = await ProjectBuilder.BuildAsync(video, result, ct);
        Status($"Tamamlandı: {_outputPath}");
    }

    private static bool FilmCraftRunning() => Process.GetProcessesByName("filmcraft").Length > 0;

    private void LaunchFilmCraft()
    {
        var app = ExeFinder.FindFilmCraftApp()
                  ?? throw new InvalidOperationException("filmcraft.exe bulunamadı.");

        // 64 onaltılık karakter; her oturum için kriptografik olarak rastgele.
        _token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .ToLowerInvariant();

        var psi = new ProcessStartInfo(app, $"--control {Port}") { UseShellExecute = false };
        psi.Environment["FILMCRAFT_CONTROL_TOKEN"] = _token;
        ExeFinder.EnrichPath(psi);
        Process.Start(psi);
    }

    private async Task RunLiveAsync(string video, CancellationToken ct)
    {
        // Uzun taramadan önce kontrol et.
        if (FilmCraftRunning())
            throw new InvalidOperationException("Önce FilmCraft'ı kapat, sonra tekrar dene.");

        var result = await DetectAsync(video, ct);

        LaunchFilmCraft();
        Status("FilmCraft'a bağlanılıyor...");
        using var client = new FilmCraftClient();
        await client.ConnectAsync(Port, _token, ct);

        var import = await client.CmdAsync("file.import", new { paths = new[] { video } }, ct);
        var item = import.GetProperty("items")[0];

        await client.CmdAsync("file.newSequence", new { name = "Kesik", fps = result.Fps }, ct);

        BusyBar.IsIndeterminate = false;
        BusyBar.Maximum = result.Keep.Count;

        long pos = 0;
        for (int i = 0; i < result.Keep.Count; i++)
        {
            var seg = result.Keep[i];
            var dur = seg.EndFrame - seg.StartFrame;

            await client.CmdAsync("timeline.place", new
            {
                item,
                track = "V1",
                time = TickHelper.FrameToTick(pos, result.FpsNum, result.FpsDen),
                sourceIn = TickHelper.FrameToTick(seg.StartFrame, result.FpsNum, result.FpsDen),
                duration = TickHelper.FrameToTick(dur, result.FpsNum, result.FpsDen),
                matchSequence = i == 0
            }, ct);

            pos += dur;
            BusyBar.Value = i + 1;
            StatusText.Text = $"Diziliyor: {i + 1}/{result.Keep.Count}";
            await Task.Delay(150, ct);
        }

        Status("Canlı dizme tamamlandı. Kaydetmek için FilmCraft'ta Ctrl+S yap.");
    }

    private async Task RunInPlaceAsync(string video, CancellationToken ct)
    {
        var project = ProjectPath.Text.Trim().Trim('"');
        if (project.Length > 0 && !File.Exists(project))
            throw new InvalidOperationException("Proje dosyası bulunamadı.");

        var running = FilmCraftRunning();
        if (running && string.IsNullOrEmpty(_token))
            throw new InvalidOperationException(
                "FilmCraft bu uygulama tarafından açılmadı. Projeni kaydedip kapat, sonra tekrar bas.");

        var result = await DetectAsync(video, ct);

        if (!running) LaunchFilmCraft();

        Status("FilmCraft'a bağlanılıyor...");
        using (var client = new FilmCraftClient())
        {
            await client.ConnectAsync(Port, _token, ct);

            // Yeni açıldıysa projeyi ya da videoyu kendimiz yüklüyoruz; ikinci tıklama gerekmiyor.
            if (!running)
            {
                if (project.Length > 0)
                {
                    await client.CmdAsync("file.open", new { path = project }, ct);
                }
                else
                {
                    var import = await client.CmdAsync("file.import", new { paths = new[] { video } }, ct);
                    var item = import.GetProperty("items")[0];
                    await client.CmdAsync("file.newSequence", new { name = "Kesik", fps = result.Fps }, ct);
                    await client.CmdAsync("timeline.place", new
                    {
                        item,
                        track = "V1",
                        time = 0,
                        matchSequence = true
                    }, ct);
                }
            }
        }

        var progress = new System.Progress<string>(s => StatusText.Text = $"Kesiliyor: {s}");
        var count = await InPlaceEditor.ApplyAsync(video, result, _token, progress, ct);

        Status($"Tamam, {count} sessiz bölge silindi. Kaydetmek için FilmCraft'ta Ctrl+S.");
    }

    private void ShowOutput(object sender, RoutedEventArgs e)
    {
        if (_outputPath is not null && File.Exists(_outputPath))
            Process.Start("explorer.exe", $"/select,\"{_outputPath}\"");
    }

    private void SetBusy(bool busy)
    {
        BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BusyBar.IsIndeterminate = busy;
        FileCard.IsEnabled = SettingsCard.IsEnabled = ModePanel.IsEnabled = ProjectPanel.IsEnabled = !busy;
        RunButton.IsEnabled = RecheckButton.IsEnabled = !busy;
        CancelButton.IsEnabled = busy;
        ShowButton.Visibility = !busy && _outputPath is not null ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Status(string msg)
    {
        StatusText.Text = msg;
        Log(msg);
    }

    private void Log(string msg)
    {
        LogBox.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}\n");
        LogBox.ScrollToEnd();
    }
}