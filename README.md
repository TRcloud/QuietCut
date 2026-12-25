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
![Version](https://img.shields.io/badge/s%C3%BCr%C3%BCm-v0.3.1-2EA043)
![PRs](https://img.shields.io/badge/PR-bekliyoruz-brightgreen)

<img src="docs/ekran.png?v=2" alt="QuietCut arayüzü" width="640">

</div>

---

## Neden?

2 dakikalık oyun klibi, yarısı "eee..." ve sessizlik. Her birini elle kesmek dakikalar alır.
QuietCut sesi analiz eder, boş yerleri bulur ve [FilmCraft](https://github.com/storytold/filmcraft) için kesimi hazırlar.

## ✨ Neler yapıyor?

- 🗂️ **3 sekmeli sade arayüz (`1. Video`, `2. Kesim & Önizleme`, `3. Günlük`)** ve her sekmede görünen **sabit canlı alt özet şeridi**.
- 📦 **Tek tıkla eksik kurulum:** FFmpeg veya FFprobe eksikse uygulama içinden `winget` ile kurulabilir; FilmCraft eksikse indirme sayfasına yönlendirir.
- 🎚️ **Otomatik eşik:** videonun ses seviyesine bakıp sessizlik sınırını kendi seçer. İstersen elle ayarlarsın.
- 🧠 **Daha akıcı kesim:** yakın kesimleri birleştirip (`mergeGap`) çok kısa gürültü parçalarını eleyen (`minKeep`) mantıkla "tak tak tak" atlamalarını yumuşatır.
- 🎬 **Üç çalışma şekli** (2. sekmede ayarlarla tek ekranda):
  - **Proje dosyası:** FilmCraft açılmadan `.fcproj` üretir.
  - **Canlı dizme:** parçalar gözünün önünde timeline'a dizilir.
  - **Yerinde kes:** timeline'daki videodan sessizlikleri siler.
- ⚡ **Hazır tarzlar:** Nazik, Dengeli ve yumuşatılmış Sıkı.
- 📊 **Canlı önizleme & özet:** önceki süre, yeni süre, yüzde kaç kısaldığı anında hesaplanır.
- 🖱️ **Sürükle-bırak** ve koyu tema.

## 📦 Gerekenler

| Araç | Nereden |
|---|---|
| Windows 10/11 (64 bit) | |
| FFmpeg + FFprobe | `winget install Gyan.FFmpeg` (eksikse uygulama içinden de kurulabilir) |
| FilmCraft + `filmcraft-cli` | [FilmCraft deposu](https://github.com/storytold/filmcraft) |
| .NET 10 SDK (yalnızca derlemek için) | [dotnet.microsoft.com](https://dotnet.microsoft.com/download) |

## 🚀 Başlangıç

```bash
git clone [https://github.com/TRcloud/QuietCut.git](https://github.com/TRcloud/QuietCut.git)
cd QuietCut
dotnet run
