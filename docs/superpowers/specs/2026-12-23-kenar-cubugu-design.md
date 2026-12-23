# Sol kenar çubuğu, ilk paket

**Neden:** Projeler, dosyalar ve günün planı adaya sığmıyor. Fikir Tidebar'ın sol panelinden; kod baştan yazılır.

**Hedef:** Ana ekranın sol kenarında ince kulp. Tıklayınca ya da çekince 400 px dar panel açılır, bir düğmeyle 920 px'e genişler. Esc, dışına tıklama ve kulp kapatır.

- **Projeler:** seçilen kök klasörlerdeki projeler, son değişene göre. Git dalı, kaydedilmemiş değişiklik sayısı, son commitler, bağlı çalışma kopyaları. Klasör, VS Code, Terminal, Claude'u burada aç.
- **Dosyalar:** favori klasörler, son dosyalar, dosya rafı, boşlukla önizleme.
- **Bugün:** sıradaki ders, sınava kalan gün, takvim, notlar, haftalık program.

**Kısıtlar:** Git yalnızca okunur (`--no-optional-locks`, `core.fsmonitor=false`): aynı klasörde çalışan araçların kilidine karışmaz. Ağ isteği yok. Panel hiç açılmadıysa sekmeler kurulmaz. Tam ekranda kulp gizlenir. Metinler `Lang` üzerinden Türkçe ve İngilizce.

**Hedef değil:** uygulama listesi, çalışma alanları, yapay zekâ limitleri (adada ve başlatıcıda var); hazır metinler ve GitHub (sonraki paket).

**Yaklaşımlar:** (1) Tidebar kodunu uyarlamak: MIT izin verir ama kendi pencere altyapısını da getirir. (2) Adanın sayfalarını büyütmek: ada küçük kalmalı. (3) Ayrı pencere, var olan servislerin üstüne: seçilen.

**Veri:** `%APPDATA%\GlassIsland\side.json` (klasör yolları, dersler, sınavlar, son sekme). Notlar, raf ve takvim adayla ortak.
