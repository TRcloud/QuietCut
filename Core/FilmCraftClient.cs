using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace SesKirp.Core;

public class FilmCraftClient : IDisposable
{
    private TcpClient? _tcp;
    private StreamReader? _r;
    private StreamWriter? _w;
    private string _token = "";
    private int _id;

    public async Task ConnectAsync(int port, string token, CancellationToken ct = default)
    {
        _token = token;
        for (int i = 0; i < 60 && _tcp is null; i++)
        {
            var tcp = new TcpClient();
            try
            {
                await tcp.ConnectAsync("127.0.0.1", port, ct);
                _tcp = tcp;
            }
            catch (SocketException)
            {
                tcp.Dispose();
                await Task.Delay(1000, ct);
            }
            catch
            {
                tcp.Dispose();
                throw;
            }
        }

        if (_tcp is null)
            throw new InvalidOperationException("FilmCraft'a bağlanılamadı.");

        var s = _tcp.GetStream();
        _r = new StreamReader(s, Encoding.UTF8);
        _w = new StreamWriter(s, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };

        // Yeni FilmCraft sürümleri ilk mesajda "auth" bekler. Eski sürümler her mesajda
        // üst düzeyde "token" bekler ve "auth" komutunu tanımaz. SendAsync ikisini de gönderir.
        try
        {
            await SendAsync("auth", new { token }, ct);
        }
        catch (InvalidOperationException ex)
            when (!ex.Message.Contains("authentication", StringComparison.OrdinalIgnoreCase))
        {
            // Eski sürüm: "bilinmeyen komut" cevabı normal, bağlantı açık kalır.
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            throw new InvalidOperationException(
                "FilmCraft bağlantıyı reddetti. FilmCraft'ı tamamen kapatıp tekrar dene. (" + ex.Message + ")");
        }
    }

    public Task<JsonElement> CmdAsync(
        string command,
        object? parameters = null,
        CancellationToken ct = default) =>
        SendAsync("engine.execute", new { command, @params = parameters }, ct);

    private async Task<JsonElement> SendAsync(string method, object parameters, CancellationToken ct)
    {
        var msg = new { id = ++_id, token = _token, method, @params = parameters };

        await _w!.WriteLineAsync(JsonSerializer.Serialize(msg).AsMemory(), ct);
        var line = await _r!.ReadLineAsync(ct)
                   ?? throw new IOException("FilmCraft bağlantısı düştü.");

        using var doc = JsonDocument.Parse(line);
        var root = doc.RootElement;
        if (!root.GetProperty("ok").GetBoolean())
            throw new InvalidOperationException(
                root.TryGetProperty("error", out var err) ? err.ToString() : "Bilinmeyen FilmCraft hatası.");

        return root.TryGetProperty("result", out var result) ? result.Clone() : default;
    }

    public void Dispose()
    {
        // Karşı taraf kapandıysa StreamWriter.Dispose hata fırlatabilir.
        try { _w?.Dispose(); } catch (IOException) { }
        _r?.Dispose();
        _tcp?.Dispose();
    }
}