> [!WARNING]
> **🚧 Daha çok başında!** QuietCut'ı geliştirmeye yeni başladım. Hata, eksik ve yarım kalmış şeyler olabilir.
> Önemli projelerinde önce yedek al. Fikrin ya da bulduğun hata varsa [Issue aç](../../issues), birlikte büyütelim. 🌱

<div align="center">

# ✂️ QuietCut

### Kayıttaki sessizlikleri sen uğraşma, o kırpsın.

Videonu sürükle, düğmeye bas, kahveni al. ☕

![.NET](https://img.shields.io/badge/.NET-10-512BD4)
![Platform](https://img.shields.io/badge/platform-Windows-0078D6)
![WPF](https://img.shields.io/badge/UI-WPF--UI-blue)
![Version](https://img.shields.io/badge/s%C3%BCr%C3%BCm-v0.3.2-2EA043)
![PRs](https://img.shields.io/badge/PR-bekliyoruz-brightgreen)

<img src="docs/ekran.png?v=4" alt="QuietCut arayüzü" width="640">

</div>

---

## Neden?

2 dakikalık oyun klibi, yarısı "eee..." ve sessizlik. Her birini elle kesmek dakikalar alır.
QuietCut sesi analiz eder, boş yerleri bulur ve [FilmCraft](https://github.com/storytold/filmcraft) için kesimi hazırlar.

## ✨ Neler yapıyor?

- 🎚️ **Otomatik eşik:** videonun ses seviyesine bakıp sessizlik sınırını kendi seçer. İstersen elle ayarlarsın.
- 🧠 **Akıcı kesim:** yakın parçaları birleştirir, tek başına kalan tıkırtıları eler.
- 🎬 **Üç çalışma şekli**
  - **Proje dosyası:** FilmCraft açılmadan `.fcproj` üretir.
  - **Canlı dizme:** parçalar gözünün önünde timeline'a dizilir.
  - **Yerinde kes:** timeline'daki videodan sessizlikleri siler.
- ⚡ **Hazır tarzlar:** Nazik, Dengeli, Sıkı.
- 📊 **Canlı önizleme:** kesmeden önce yeni süreyi ve yüzde kaç kısalacağını gösterir.
- 📦 **Kolay kurulum:** FFmpeg eksikse uygulama içinden kurulur, FilmCraft eksikse indirme sayfası açılır.
- 🖱️ **Sürükle-bırak**, üç sekmeli koyu arayüz.

## 📦 Gerekenler

| Araç | Nereden |
|---|---|
| Windows 10/11 (64 bit) | |
| FFmpeg + FFprobe | `winget install Gyan.FFmpeg` (eksikse uygulama içinden de kurulabilir) |
| FilmCraft + `filmcraft-cli` | [FilmCraft deposu](https://github.com/storytold/filmcraft) |
| .NET 10 SDK (yalnızca derlemek için) | [dotnet.microsoft.com](https://dotnet.microsoft.com/download) |

## 🚀 Başlangıç

```bash
git clone https://github.com/TRcloud/QuietCut.git
cd QuietCut
dotnet run
```

Tek dosyalık `.exe` üretmek için:

```bash
dotnet publish -c Release
```

## 🕹️ Kullanım

1. Videoyu pencereye sürükle.
2. **Kesim & Önizleme** sekmesinde tarzı ve çıktı yöntemini seç (ya da hiç dokunma).
3. Sağ alttaki mavi düğmeye bas.

> **İpucu:** Canlı dizme ve yerinde kesme için FilmCraft'ı QuietCut açmalı. Açıksa önce kapat.

## ⚙️ Nasıl çalışıyor?

```
video ──► FFmpeg (seviye analizi + silencedetect) ──► sesli parçalar ──► FilmCraft
```

## 🗺️ Yapılacaklar

Proje henüz genç. Birini seç, senin olsun:

- [ ] Dalga formu üzerinde kesilecek yerleri gösterme
- [ ] Birden fazla videoyu sırayla işleme
- [ ] Mikrofon ve oyun sesi ayrı kanaldaysa kanal seçimi
- [ ] İngilizce arayüz
- [ ] Konuşma algılama (oyun sesini sessizlik sayabilmek için)
- [ ] Testler

## 🤝 Katkı

Hata mı buldun, aklında bir fikir mi var? [Issue aç](../../issues) ya da doğrudan PR gönder.
Küçük bir yazım düzeltmesi bile makbul.

1. Fork'la
2. Dal aç: `git checkout -b yeni-ozellik`
3. Değişikliğini yap ve commit'le
4. Pull Request gönder

İşine yaradıysa bir ⭐ bırak, motivasyon oluyor.

## 📄 Lisans

MIT. Ayrıntı için `LICENSE` dosyasına bak.