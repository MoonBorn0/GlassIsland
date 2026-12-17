# GlassIsland — Tasarım

## Amaç
Windows 11'de ekranın üst ortasında duran, iPhone Dynamic Island gibi büyüyüp küçülen,
Liquid Glass'a benzeyen cam görünümlü bir uygulama. Kullanıcı müzik kontrolü ve
yapay zeka işlemlerinin durumunu (çalışıyor mu, kaç token harcandı) buradan görmek istiyor.

## Hedefler
- Üst ortada küçük, koyu, yuvarlak bir hap; her pencerenin üstünde, tıklamaları engellemiyor.
- **Müzik:** Windows'un medya oturumundan (Spotify, tarayıcı, vb.) albüm kapağı, başlık,
  sanatçı; üstüne gelince oynat/durdur, önceki, sonraki.
- **Yapay zeka durumu:** Claude Code çalışırken ada "Claude çalışıyor" + token sayısı gösterir.
  Ayrıca başka araçların durum gönderebileceği yerel bir adres (`http://localhost:47821/status`).
- **Ses/parlaklık:** değişince adada cam çubuk. Windows'un kendi ses kutusunu gizleme seçeneği (varsayılan kapalı).
- **Pil:** şarj takılınca/çıkınca yüzde kısa süre görünür.
- Bildirim alanı simgesi: açık/koyu cam, cam efekti aç/kapa, Windows ile başlat, çıkış.
- Tek .exe; GitHub'da kaynak kod + otomatik derlenen sürüm.

## Hedef dışı
- Diğer uygulamaların bildirimleri (WhatsApp, Discord) — ilk sürümde yok.
- Mac/Linux desteği.

## Başarısızlık sayılacaklar
- Ada tıklamaları ya da tam ekran oyunları engellerse.
- Sürekli işlemci yerse (boştayken ~%0 olmalı).

## Yaklaşımlar
1. **C# + WPF (.NET 8)** — seçilen. Hafif, tek exe, Windows'un medya ve ses API'lerine doğrudan erişim.
   Cam efekti Windows'un akrilik bulanıklığı + WPF ile parlama/kenar ışığı.
2. WinUI 3 — modern ama paketleme ve şeffaf/şekilli pencere zahmetli.
3. Electron/Tauri — web teknolojisiyle kolay görünüm ama ağır (Electron) ve cam bulanıklığı zayıf.

## Teknik kararlar (Claude'un kararları)
- Pencere şekli `SetWindowRgn` ile adanın o anki boyutunu izler; bu hem bulanıklığı keser hem
  ada dışındaki tıklamaların alttaki pencerelere geçmesini sağlar.
- Akrilik: `SetWindowCompositionAttribute` (ACCENT_ENABLE_ACRYLICBLURBEHIND). Kapatılırsa yarı saydam koyu dolgu.
- Medya: `Windows.Media.Control` (GlobalSystemMediaTransportControlsSessionManager).
- Ses: NAudio.Wasapi `AudioEndpointVolume` bildirimleri. Parlaklık: WMI `WmiMonitorBrightnessEvent`.
- Claude Code: `%USERPROFILE%\.claude\projects\**\*.jsonl` dosyaları izlenir; son 15 sn içinde
  değişen dosya = "çalışıyor". Oturumdaki `usage` alanları toplanarak token gösterilir.
- Yerel durum adresi: `POST /status` JSON `{source, state: "running"|"done"|"error", text, tokens}`.
- Öncelik: ses/parlaklık > pil > yapay zeka (çalışıyor) > müzik > boş.
- Durum mantığı, token hesabı ve biçimlendirme ayrı bir kütüphanede (Linux'ta test edilebilir).
- GitHub Actions: Windows'ta derler, `GlassIsland.exe` dosyasını sürüm olarak yayınlar.

## Kısıt
Geliştirme ortamı Linux: arayüz burada çalıştırılamaz; test kullanıcının Windows bilgisayarında yapılır.
