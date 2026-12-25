using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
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
    private CancellationTokenSource? _previewCts;
    private SilenceResult? _lastPreview;
    private string _lastPreviewKey = "";
    private string _token = "";
    private string? _outputPath;
    private string _videoPath = "";
    private double _sensitivity = 0.35;
    private bool _isLoaded;
    private bool _hasMissingFfmpeg;
    private bool _hasMissingFilmCraft;

    public MainWindow()
    {
        InitializeComponent();

        Width = Math.Min(Width, SystemParameters.WorkArea.Width * 0.92);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height * 0.88);
        MinWidth = Math.Min(MinWidth, Width);
        MinHeight = Math.Min(MinHeight, Height);
        Loaded += OnLoaded;
        Closing += (_, _) =>
        {
            _previewCts?.Cancel();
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
        _isLoaded = true;
        OnAutoChanged(this, e);
        OnTabChanged(this, e);

        await CheckDependenciesAsync();
    }

    private void OnTabChanged(object sender, RoutedEventArgs e)
    {
        if (PageVideo is null || PageCut is null || PageOutput is null) return;

        PageVideo.Visibility = TabVideo.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageCut.Visibility = TabCut.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
        PageOutput.Visibility = TabOutput.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void Recheck(object sender, RoutedEventArgs e) => await CheckDependenciesAsync();

    private async Task CheckDependenciesAsync()
    {
        var (ff, fp, fcCli, fcApp) = await Task.Run(DependencyChecker.Check);
        SetBadge(BadgeFfText, "FFmpeg", ff);
        SetBadge(BadgeFpText, "FFprobe", fp);
        SetBadge(BadgeFcCliText, "FilmCraft CLI", fcCli);
        SetBadge(BadgeFcAppText, "FilmCraft", fcApp);

        _hasMissingFfmpeg = !ff || !fp;
        _hasMissingFilmCraft = !fcCli || !fcApp;

        if (_hasMissingFfmpeg || _hasMissingFilmCraft)
        {
            InstallDepsButton.Visibility = Visibility.Visible;
            InstallDepsButton.Content = _hasMissingFfmpeg ? "FFmpeg Kur" : "FilmCraft İndir";
        }
        else
        {
            InstallDepsButton.Visibility = Visibility.Collapsed;
        }
    }

    private async void InstallMissingDeps(object sender, RoutedEventArgs e)
    {
        if (_hasMissingFfmpeg)
        {
            InstallDepsButton.IsEnabled = false;
            Status("FFmpeg kuruluyor (winget)... Lütfen pencereyi kapatma.");

            try
            {
                var psi = new ProcessStartInfo("winget",
                    "install --id Gyan.FFmpeg -e --accept-source-agreements --accept-package-agreements")
                {
                    UseShellExecute = false,
                    CreateNoWindow = false // Kullanıcı kurulum ilerlemesini terminalde görebilsin
                };

                var proc = Process.Start(psi)
                           ?? throw new InvalidOperationException("winget başlatılamadı.");

                await proc.WaitForExitAsync();

                if (proc.ExitCode == 0)
                {
                    Status("FFmpeg kuruldu! Kontroller yenileniyor...");
                }
                else
                {
                    Status($"FFmpeg kurulumu tamamlanamadı (kod {proc.ExitCode}).");
                }
            }
            catch (Exception ex)
            {
                Status("Hata: winget çalıştırılamadı. " + ex.Message);
            }
            finally
            {
                InstallDepsButton.IsEnabled = true;
                await CheckDependenciesAsync();
            }
        }
        else if (_hasMissingFilmCraft)
        {
            Process.Start(new ProcessStartInfo("https://github.com/storytold/filmcraft/releases")
            {
                UseShellExecute = true
            });
            Status("FilmCraft indirme sayfası tarayıcıda açıldı.");
        }
    }

    private static void SetBadge(System.Windows.Controls.TextBlock tb, string name, bool ok)
    {
        tb.Text = ok ? $"{name} ✓" : $"{name} ✗";
        tb.Opacity = ok ? 1.0 : 0.55;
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

    private void ResetSettings(object sender, RoutedEventArgs e)
    {
        AutoBox.IsChecked = true;
        EsikSlider.Value = -35;
        MinSlider.Value = 0.5;
        PaySlider.Value = 0.1;
        _sensitivity = 0.35;
        Status("Ayarlar varsayılana sıfırlandı.");
        SchedulePreview();
    }

    private void ApplyPreset(object sender, RoutedEventArgs e)
    {
        var v = ((string)((FrameworkElement)sender).Tag).Split(';');
        var db = double.Parse(v[0], CultureInfo.InvariantCulture);
        var min = double.Parse(v[1], CultureInfo.InvariantCulture);
        var pay = double.Parse(v[2], CultureInfo.InvariantCulture);
        _sensitivity = double.Parse(v[3], CultureInfo.InvariantCulture);

        if (AutoBox.IsChecked != true) EsikSlider.Value = db;
        MinSlider.Value = min;
        PaySlider.Value = pay;

        var label = ((System.Windows.Controls.ContentControl)sender).Content;
        Status($"'{label}' tarzı seçildi.");
        SchedulePreview(immediate: true);
    }

    private void OnAutoChanged(object sender, RoutedEventArgs e)
    {
        if (EsikSlider is null || EsikValue is null) return;

        var auto = AutoBox.IsChecked == true;
        EsikSlider.IsEnabled = !auto;
        EsikValue.Text = auto ? "otomatik" : $"{EsikSlider.Value:0} dB";
        SchedulePreview();
    }

    private void OnThresholdChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (EsikValue is null || AutoBox is null) return;
        EsikValue.Text = $"{e.NewValue:0} dB";
        SchedulePreview();
    }

    private void OnSettingSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e) =>
        SchedulePreview();

    private string CurrentKey() =>
        $"{_videoPath}|{AutoBox.IsChecked == true}|{EsikSlider.Value:0}|{MinSlider.Value:0.0}|{PaySlider.Value:0.00}|{_sensitivity:0.00}";

    private async void SchedulePreview(bool immediate = false)
    {
        if (!_isLoaded || _cts is not null || !File.Exists(_videoPath)) return;

        _previewCts?.Cancel();
        var cts = new CancellationTokenSource();
        _previewCts = cts;

        try
        {
            if (!immediate)
                await Task.Delay(350, cts.Token);

            var key = CurrentKey();
            if (key == _lastPreviewKey && _lastPreview is not null)
            {
                UpdateSummary(_lastPreview, "Canlı önizleme");
                return;
            }

            PreviewBadge.Text = "Hesaplanıyor...";
            BottomSummaryText.Text = $"{Path.GetFileName(_videoPath)}  ·  hesaplanıyor...";

            var db = EsikSlider.Value;
            if (AutoBox.IsChecked == true)
            {
                var auto = await AutoThreshold.AnalyzeAsync(_videoPath, _sensitivity, cts.Token);
                db = auto.Db;
                EsikValue.Text = $"otomatik: {db:0} dB";
            }

            var result = await _detector.DetectAsync(_videoPath, db, MinSlider.Value, PaySlider.Value, cts.Token);
            if (cts.IsCancellationRequested) return;

            _lastPreview = result;
            _lastPreviewKey = key;
            UpdateSummary(result, "Canlı önizleme");
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            PreviewBadge.Text = "Önizleme hatası";
            StatOld.Text = "--:--";
            StatNew.Text = "--:--";
            StatSaved.Text = "-0:00";
            StatPercent.Text = "%0";
            StatParts.Text = "0";
            BottomSummaryText.Text = $"{Path.GetFileName(_videoPath)}  ·  önizleme başarısız";
            Log("Önizleme: " + ex.Message);
        }
    }

    private void UpdateSummary(SilenceResult result, string badge)
    {
        var oldT = FormatTime(result.Total);
        var newT = FormatTime(result.KeptSeconds);
        var savedT = FormatTime(result.SavedSeconds);

        StatOld.Text = oldT;
        StatNew.Text = newT;
        StatSaved.Text = "-" + savedT;
        StatPercent.Text = $"%{result.SavedPercent:0}";
        StatParts.Text = result.Keep.Count.ToString();
        PreviewBadge.Text = badge;

        var name = Path.GetFileName(_videoPath);
        BottomSummaryText.Text = $"{name}  ·  {oldT} → {newT}  (-{savedT} · %{result.SavedPercent:0})";
    }

    private static string FormatTime(double seconds) =>
        TimeSpan.FromSeconds(seconds).ToString(seconds >= 3600 ? @"h\:mm\:ss" : @"m\:ss");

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
        _lastPreview = null;
        _lastPreviewKey = "";
        FileName.Text = Path.GetFileName(path);
        FileDir.Text = Path.GetDirectoryName(path) ?? "";
        ShowButton.Visibility = Visibility.Collapsed;
        BottomSummaryText.Text = $"{Path.GetFileName(path)}  ·  hesaplanıyor...";
        Status("Video seçildi. Canlı önizleme hazırlanıyor...");

        TabCut.IsChecked = true;
        SchedulePreview(immediate: true);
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
                TabCut.IsChecked = true;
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
            TabVideo.IsChecked = true;
            Status("Önce geçerli bir video seç.");
            return;
        }

        _previewCts?.Cancel();
        var mode = Mode;
        using var cts = new CancellationTokenSource();
        _cts = cts;
        _outputPath = null;

        try
        {
            SetBusy(true);
            SaveSettings();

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
        var key = CurrentKey();
        if (_lastPreview is not null && _lastPreviewKey == key)
        {
            Log("Önbellekteki canlı önizleme sonucu kullanılıyor.");
            UpdateSummary(_lastPreview, "Hazır");
            return _lastPreview;
        }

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
        BusyBar.IsIndeterminate = false;
        BusyBar.Maximum = 100;
        BusyBar.Value = 0;
        ProgressPercentText.Visibility = Visibility.Visible;
        ProgressPercentText.Text = "%0";

        var scanProgress = new Progress<double>(p =>
        {
            var pct = p * 100.0;
            BusyBar.Value = pct;
            ProgressPercentText.Text = $"%{pct:0}";
        });

        var result = await _detector.DetectAsync(video, db, MinSlider.Value, PaySlider.Value, ct, scanProgress);
        _lastPreview = result;
        _lastPreviewKey = key;

        UpdateSummary(result, "Hazır");
        Log($"{result.Keep.Count} sesli parça. Süre: {FormatTime(result.Total)} → {FormatTime(result.KeptSeconds)} (%{result.SavedPercent:0} kısaldı).");
        return result;
    }

    private async Task RunOfflineAsync(string video, CancellationToken ct)
    {
        var result = await DetectAsync(video, ct);

        BusyBar.IsIndeterminate = true;
        ProgressPercentText.Visibility = Visibility.Collapsed;
        Status("Proje yazılıyor...");
        _outputPath = await ProjectBuilder.BuildAsync(video, result, ct);
        Status($"Tamamlandı: {_outputPath}");
    }

    private static bool FilmCraftRunning() => Process.GetProcessesByName("filmcraft").Length > 0;

    private void LaunchFilmCraft()
    {
        var app = ExeFinder.FindFilmCraftApp()
                  ?? throw new InvalidOperationException("filmcraft.exe bulunamadı.");

        _token = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32))
            .ToLowerInvariant();

        var psi = new ProcessStartInfo(app, $"--control {Port}") { UseShellExecute = false };
        psi.Environment["FILMCRAFT_CONTROL_TOKEN"] = _token;
        ExeFinder.EnrichPath(psi);
        Process.Start(psi);
    }

    private async Task RunLiveAsync(string video, CancellationToken ct)
    {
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
        ProgressPercentText.Visibility = Visibility.Visible;

        long pos = 0;
        for (int i = 0; i < result.Keep.Count; i++)
        {
            var seg = result.Keep[i];
            var dur = seg.FrameCount;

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
            ProgressPercentText.Text = $"{i + 1}/{result.Keep.Count}";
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

    private void CopyLog(object sender, RoutedEventArgs e)
    {
        if (!string.IsNullOrEmpty(LogBox.Text))
        {
            Clipboard.SetText(LogBox.Text);
            Status("İşlem günlüğü panoya kopyalandı.");
        }
    }

    private void SetBusy(bool busy)
    {
        BusyBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        BusyBar.IsIndeterminate = busy;
        if (!busy) ProgressPercentText.Visibility = Visibility.Collapsed;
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