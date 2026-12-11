<div align="center">
  <img src="Assets/onyxcolor-logo.png" alt="OnyxColor Logo" width="84" />
  <h1>OnyxColor — Evrensel Digital Vibrance &amp; Ekran Renk Ayarlama Programı</h1>
  <p><strong>NVIDIA, AMD ve Intel için açık kaynaklı VibranceGUI alternatifi ve Windows ekran doygunluk (%0–300) motoru.</strong></p>
  <p>
    <a href="README.md">English</a> · <strong>Türkçe</strong> · <a href="README.es.md">Español</a>
  </p>
  <p>
    <strong>NVIDIA</strong>, <strong>AMD</strong> ve <strong>Intel</strong> ekran kartlarının tamamında doğrudan Windows grafik API'leri ile çalışır.<br />
    Siyah minimalist arayüz · %0–300 Digital Vibrance · Sağ Panel Oyun Tespiti · ~5 MB RAM · %0 Boşta CPU
  </p>

  <p>
    <a href="https://github.com/0x10e/OnyxColor/releases/latest">
      <img src="https://img.shields.io/github/v/release/0x10e/OnyxColor?style=flat-square&color=18181f&labelColor=09090c" alt="Son Sürüm" />
    </a>
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-18181f?style=flat-square&labelColor=09090c" alt="Windows 10/11" />
    <img src="https://img.shields.io/badge/GPU-NVIDIA%20%C2%B7%20AMD%20%C2%B7%20Intel-18181f?style=flat-square&labelColor=09090c" alt="Tüm GPU'lar" />
    <img src="https://img.shields.io/badge/Diller-8%20Dil-18181f?style=flat-square&labelColor=09090c" alt="8 Dil" />
    <img src="https://img.shields.io/badge/Lisans-MIT-18181f?style=flat-square&labelColor=09090c" alt="MIT Lisansı" />
  </p>

  <br />
  <img src="docs/images/onyxcolor-launch.gif" alt="OnyxColor Tanıtım" width="860" />
</div>

---

## Neden OnyxColor?

Ekran kartı kontrol panelleri renk ayarlarını tek bir markaya kilitler, doygunluğu sınırlı tutar veya arkaplanda ağır servisler çalıştırır. **OnyxColor**, doğrudan Windows'un yerel grafik ve görüntüleme API'lerini kullanarak NVIDIA, AMD veya Intel fark etmeksizin her bilgisayarda `%0–300` Digital Vibrance, 16-bit donanım LUT eğrileri, gerçek ikonlu oyun tespiti ve fiziksel monitör kontrolünü sistemi yormadan sunar.

- **Her GPU ile Uyumlu & 0 FPS Kaybı** — Monitör bazlı GPU donanım renk motoru (`AMD ADL` / `NVIDIA NVAPI` — overlay penceresi olmadan 180Hz/360Hz+ ve Exclusive Fullscreen uyumlu), DWM 5×5 GPU renk matrisi (`Magnification.dll`), monitör bazlı 16-bit donanım LUT (`gdi32.dll`), DXVA2 DDC/CI (`dxva2.dll`) ve DXGI (`dxgi.dll`) kullanır.
- **Ekran Kartı Ayarlarını Temizce Ezer & Geri Yükler** — OnyxColor aktifken mevcut GPU sürücü LUT/matris eğrilerini devre dışı bırakıp yalnızca kendi ayarlarını uygular. Devre dışı bırakıldığında veya kapatıldığında orijinal ekran kartı ayarlarınızı birebir geri yükler.
- **Sistemi Kullanmaz** — Tepsiye küçültüldüğünde görsel katmanları serbest bırakır (**~5 MB RAM**, **%0.0 boşta CPU**).
- **8 Dil Desteği** — Windows dilinizi otomatik tanır (**Türkçe, English, Español, Deutsch, Français, Português, Русский, 日本語**).

---

## Kurulum & Hızlı Başlangıç

1. [**Son Sürüm (Releases)**](https://github.com/0x10e/OnyxColor/releases/latest) sayfasından **`OnyxColor.exe`** dosyasını indirin.
2. Doğrudan çalıştırın ([.NET 8 Windows Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/8.0) gerektirir).
3. Pencereyi kapattığınızda görev çubuğu tepsisinde sessizce çalışmaya devam eder. Sol tık pencereyi açar, sağ tık özel siyah hızlı menüyü açar.

---

## Ayarlar Ne İşe Yarar?

### 1. Temel Renk & Digital Vibrance (`Renk` Sekmesi)
- **Digital Vibrance (`%0 – %300`):** Rec.709 parlaklık korumalı GPU doygunluk artışı. `%100` nötr, `%200` NVIDIA maksimumu, `%300` ise oyunlar için genişletilmiş canlılık seviyesidir; gri tonları bozmaz.
- **Parlaklık & Kontrast:** Dengeli parlaklık ve orta nokta eksenli kontrast kontrolü.
- **Donanım Gama (`0.40 – 2.80`):** Monitör donanımına 256 noktalı 16-bit LUT eğrisi yazar.
- **Renk Sıcaklığı (`2500K – 10000K`), Hue, Tint & Mavi Işık Filtresi:** Tam beyaz dengesi ve gece konforu.
- **Otomatik Karanlık Sahne Aydınlatma (Dinamik / Adaptive):** Açılıp kapatılabilen gerçek zamanlı karanlık sahne algılayıcı; oyunda karanlık bölgelere girdiğinizde 16-bit LUT ile gölgeleri otomatik yumuşakça aydınlatır, aydınlık sahnede tekrar `0%`'a iner.
- **Manuel Karanlık Aydınlatma & Etki Aralığı:** Parlak alanları patlatmadan sabit karanlık alan aydınlatma.

> **İpucu:** Herhangi bir kaydırıcıya **çift tıklayarak** tek tıkla sıfırlayabilir, sağ paneldeki **"Basılı Tut: Orijinal Ekran"** tuşu ile anlık farkı görebilirsiniz.

### 2. RGB & Ton Eğrisi (`RGB & Eğri` Sekmesi)
- **Gölge Yükseltme (FPS Black Equalizer):** Parlak alanları patlatmadan karanlık köşeleri 16-bit LUT içinde açar.
- **Sinematik S-Eğrisi Kontrastı, Siyah/Beyaz Seviyesi:** Kırpma olmadan derin kontrast.
- **Kanal Bazlı R / G / B Gama, Kazanç ve Ofset:** Kırmızı, Yeşil ve Mavi kanalların bağımsız kalibrasyonu.

### 3. Ayrı Oyun Tespiti Sekmesi (`Oyunlar` — Yalnızca Yüklü Oyunlar, İkonlar & Pencere İzolasyonu)
- **Yalnızca PC'de Yüklü Oyunlar & Dosya Konumu:** **`Oyunları Tespit Et`** tuşu sadece diskinizde fiziksel olarak kurulu **Steam**, **Epic Games** ve **Riot Games** oyunlarını (doğrulanmış `.exe` ve resmi oyun ikonlarıyla) listeler; kaldırılmış oyunları ve araçları otomatik temizler. Her oyunun yanında **`Dosya Konumunu Aç`** butonu bulunur.
- **Sadece Oyun Penceresine Uygula:** Varsayılan olarak açıktır — doygunluk ve renk ayarları tıklama geçiren DWM Pencere Kapsamı ile yalnızca açık oyunun penceresine uygulanır; ikinci monitörünüz ve diğer pencereler etkilenmez.
- **Sadece Oyun Açıkken Aktif Et:** Masaüstünde orijinal Windows/GPU renklerini korur; yalnızca ayarladığınız oyun açıldığında renk profili otomatik devreye girer.
- **Zorla Otomatik Ayar Dayatmaz:** Hiçbir oyuna siz istemeden ayar atanmaz. İstediğiniz oyunun yanındaki **`Ayarla`** butonuna basarak o oyuna özel profilinizi oluşturabilirsiniz.

### 4. Fiziksel Monitör Parlaklık & Kontrast (DDC/CI), Yedekleme & Sıfırlama (`Ekran` Sekmesi)
- **Sade ve Güvenli Donanım Kontrolü:** Seçili monitörün yalnızca fiziksel **Arka Işık Parlaklığı** ve **Donanım Kontrastı** ayarlarını kontrol eder; panelin renk sıcaklığı/RGB firmware kayıtlarına dokunmadığı için monitör renklerini asla bozmaz.
- **Otomatik Kalıcı Yedekleme, Onaylı Kayıt & Fabrika Sıfırlama:** Monitörün orijinal parlaklık ve kontrastı `%LOCALAPPDATA%\OnyxColor\monitor-backups.json` içine yedeklenir. Sürgüleri değiştirdiğinizde değişiklikler önce sıraya alınır; **`Kaydet ve Uygula`** ile monitöre tek seferde yazılır, **`Yedeğe Geri Al`** ile yedeğe dönersiniz veya **`Fabrika Sıfırla`** ile monitör görüntü/renk varsayılanlarını sıfırlarsınız.
- **Renk Filtreleri:** `Normal`, `Düşman Vurgulama (FPS)`, `Monokrom`, `Ters Çevir`, `Sepya`, `Protanopi`, `Deuteranopi`, `Tritanopi` modları anında çalışır.

### 5. Kaydettiğiniz Profillere Özel Tuş Atama (`Kısayollar` Sekmesi)
- Üstteki **`+ Kaydet`** butonuyla oluşturduğunuz kendi özel profillerinize (`Default` dahil) **istediğiniz tuş veya kombinasyonu** (örn. `Alt+1`, `Alt+2`, `F8`) atayıp oyun içinde tek tuşla geçiş yapabilirsiniz.

### 6. Düzenli Yerel Depolama & Otomatik GitHub Güncellemesi (`Ayarlar` Sekmesi)
- Tüm ayarlar `%LOCALAPPDATA%\OnyxColor` klasöründe düzenli ayrı dosyalar (`settings.json`, `games.json`, `profiles.json`, `monitor-backups.json`) olarak saklanır.
- Uygulama her açıldığında GitHub Releases üzerinden yeni sürüm olup olmadığını arka planda (`%0 CPU`) kontrol eder, doğrular ve güvenli şekilde günceller.

---

## Ekran Görüntüleri

<table>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-color.png" alt="Renk ve Oyun Tespiti" /></td>
    <td width="50%"><img src="docs/images/screenshot-rgb.png" alt="RGB ve Ton Eğrisi" /></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-display.png" alt="Ekran ve Filtreler" /></td>
    <td width="50%"><img src="docs/images/screenshot-settings.png" alt="Ayarlar ve Diller" /></td>
  </tr>
  <tr>
    <td width="50%"><img src="docs/images/screenshot-hotkeys.png" alt="Özelleştirilebilir Renk Modu Kısayolları" /></td>
    <td width="50%" align="center"><img src="docs/images/screenshot-tray.png" alt="Özel Görev Çubuğu Menüsü" width="250" /></td>
  </tr>
</table>

---

## Lisans

[MIT Lisansı](LICENSE)
