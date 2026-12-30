<div align="center">

# 🪟 GlassIsland

**Windows 11 için Dynamic Island, cam görünümlü dock ve yapay zekâ kontrol merkezi**

Windows'un görev çubuğunun yerini alan, koyu cam görünümlü, akıcı animasyonlu bir masaüstü katmanı.

[![build](https://github.com/MoonBorn0/GlassIsland/actions/workflows/build.yml/badge.svg)](https://github.com/MoonBorn0/GlassIsland/actions/workflows/build.yml)
![.NET 8](https://img.shields.io/badge/.NET-8-512BD4?logo=dotnet&logoColor=white)
![WPF](https://img.shields.io/badge/UI-WPF-0C54C2)
![Windows 11](https://img.shields.io/badge/Windows-11-0078D4?logo=windows11&logoColor=white)
[![MIT](https://img.shields.io/badge/lisans-MIT-green)](LICENSE)

</div>

<p align="center"><img src="docs/images/dock.jpg" width="900" alt="GlassIsland dock"></p>

## ✨ Öne çıkanlar

| | |
|---|---|
| 🏝️ **Dinamik Ada** | Ekranın üst kenarına yapışık bir çentik: boştayken pil ve saat, bir şey olunca müzik, ses/parlaklık ya da yapay zekâ durumu. Fareyle üstüne gelince müzik, kontrol merkezi ve yapay zekâ sayfaları açılır. |
| 🧊 **Cam Dock** | Windows görev çubuğunun yerini alır. Her monitörde ayrı çalışır, alta gelince ince bir tutamaçtan açılır, pencere önizlemesi ve sürükle-bırak sıralama vardır. |
| 💬 **Oda sohbeti** | dock'taki sohbet simgesi arkadaş odanızı küçük bir pencerede açar: yazışma, fotoğraf ve sesli konuşma. Odaya yalnızca davet bağlantısıyla girilir. Pencere kapanınca sesli konuşma sürer. Simge ayarlardan kaldırılabilir. |
| 🖱️ **Uygulamaların kendi menüleri** | Sağ tıkta uygulamanın atlama listesi: Chrome → *Yeni Gizli pencere*, son kapatılanlar; Not Defteri → son dosyalar; Terminal → profiller. |
| 🤖 **Yapay zekâ kontrol merkezi** | Claude Code, Codex ve Gemini (Antigravity) çalışırken / onay beklerken / bitince adada görünür. Claude'un çoktan seçmeli sorularını adadan yanıtlayabilir, biten işin son mesajını ve sizi bekleyen oturumları görebilirsiniz. Adanın yapay zekâ sayfasında kalan kullanım limitleri halkalarla izlenir, limit dolmadan uyarı gelir. |
| ⚡ **Başlatıcı (Ctrl+Space)** | Uygulama, pencere ve dosya arama; hesap, birim ve döviz çevirme; sık kullanılanlar, canlı CPU/RAM ve medya kartları. |
| 🗂️ **Çalışma düzenleri** | "Ders" ya da "Kod" gibi bir düzen seçince uygulamalar açılır ve kaydettiğiniz yerlere yerleşir. |
| ✂️ **Ekran görüntüsü (Ctrl+PrtScn)** | Alan seçin; kopyalayın, dosya rafına atın ya da görüntüdeki yazıyı alın. |
| 🎮 **Oyun modu** | Oyun öne gelince ada gizlenir, bildirimler susar; oyundan çıkınca eski hâline döner. |
| 🔕 **Rahatsız Etmeyin** | Windows'un kendi modunu açıp kapatır; bu modun susturamadığı uygulamaların (Claude, Codex) sesini de kısar. |
| 👆 **Dokunmatik yüzey kenarları** | Sağ kenarda kaydırmak sesi, sol kenarda kaydırmak parlaklığı ayarlar; alt kenar videoyu sarar, tek dokunuşla duraklatır; sağ üst köşeye çift dokunmak sesi kapatır. Ayarlar → Dokunmatik yüzey sayfasından açılır (varsayılan kapalı). |
| 🛎️ **Hızlı ayarlar ve tepsi** | Ses, ağ, pil, sistem tepsisi uygulamaları, takvim ve bildirimler dock'tan. |

## 🚀 Kurulum

**Hazır derleme:** [Actions](https://github.com/MoonBorn0/GlassIsland/actions/workflows/build.yml) sekmesindeki son başarılı derlemeden **GlassIsland** dosyasını indirip `GlassIsland.exe`'yi çalıştırın. Tek dosyadır; .NET kurulu olması gerekmez. İmzasız olduğu için SmartScreen uyarısında **Ek bilgi → Yine de çalıştır** deyin.

**Kaynaktan kurulum** (her açılışta otomatik başlar, tekrar çalıştırmak günceller):

```powershell
powershell -ExecutionPolicy Bypass -File packaging\Install.ps1
```

Uygulama `%LOCALAPPDATA%\Programs\GlassIsland` klasörüne kurulur. Ayarlar penceresi bildirim alanındaki simgenin sağ tık menüsünden, Başlat panelindeki fırça düğmesinden ya da başlatıcıya "ayarlar" yazarak açılır; seçimler `%APPDATA%\GlassIsland\settings.json` dosyasında tutulur.

GlassIsland günde bir kez GitHub'daki yayınlara bakar; yeni sürüm varsa adada bir kez haber verir ve bildirim alanı menüsüne indirme bağlantısı ekler. Kendiliğinden bir şey indirmez. Ayarlardaki **Yeni sürümü haber ver** ile kapatılabilir.

## 🛠️ Teknik

- **C# / .NET 8 / WPF**, ~230 birim testi, GitHub Actions ile otomatik derleme.
- `src/GlassIsland.Core` — platformdan bağımsız mantık (durum önceliği, token hesabı, arama sıralaması, ayarlar); Linux/macOS'ta da test edilir.
- `src/GlassIsland.App` — pencereler, cam çizimi ve Windows servisleri.

Windows'un belgelenmemiş birçok yüzeyiyle konuşur:

- **Atlama listeleri:** `customDestinations-ms` dosyaları (AppID'nin CRC-64'üyle adlandırılır) çözülür, son kullanılanlar `IApplicationDocumentLists` ile okunur.
- **Rahatsız Etmeyin:** `IQuietHoursSettings` COM arayüzü; uygulama sesleri WASAPI ses oturumlarıyla kısılır.
- **Dock:** DWM pencere önizlemeleri, kendi sistem tepsisi sunucusu ([ManagedShell](https://github.com/cairoshell/ManagedShell)), görev çubuğunu gizleme ve çökmede geri getiren koruyucu süreç.
- **Medya:** Windows medya oturumu (`GlobalSystemMediaTransportControls`).

```bash
dotnet test                                  # mantık testleri
dotnet build src/GlassIsland.App -c Release  # Windows uygulaması
```

## 📖 Ayrıntılar

<details>
<summary><b>Adada neler görünür?</b></summary>

| Durum | Adada görünen |
|---|---|
| Müzik çalıyor | Albüm kapağı, şarkı adı, hareketli ses çubukları. Fareyle üstüne gelince sanatçı ve ◀◀ ▶ ▶▶ tuşları. Spotify, YouTube, tarayıcı… Windows'un medya kontrolüne düşen her şey. |
| Claude Code | "Claude çalışıyor" ve token sayısı. Kancalar kuruluysa "Claude onay bekliyor". İş bitince "Claude bitti". |
| Codex CLI | "Codex çalışıyor" ve token sayısı. İş bitince "Codex bitti" veya "Codex: hata". `CODEX_HOME` desteklenir. |
| Antigravity CLI (`agy`) | "Gemini çalışıyor" ve token sayısı. 20 saniye yeni kayıt gelmeyince "Gemini bitti". |
| Başka bir araç / script | Yerel durum adresine gönderdiği metin, durum ve token sayısı (aşağıya bakın). |
| Ses / parlaklık değişti | 2 saniyelik cam çubuk ve yüzde. |
| Şarj takıldı / çıkarıldı | 3 saniye pil yüzdesi. |
| Bluetooth aygıtı bağlandı | 4 saniye aygıtın adı ve bildiriyorsa pil yüzdesi; pil %20 ve altına indiğinde uyarı verir. |
| Limit dolmak üzere | Hangi aracın limitinin dolduğunu gösteren uyarı. |

Öncelik sırası: ses/parlaklık → pil → yapay zekâ → müzik. Müzik ve çalışan yapay zekâ yeni bir olayda 5 saniye görünür, sonra ada pil ve saate döner. Fareyle üstüne gelince sayfalı panel açılır; sayfalar tekerlekle ya da alttaki simgelerle değişir. Altta müzik, yapay zekâ ve kontrol merkezi durur; yandaki ok kalan sayfaları açar. Ada tam ekran uygulamalarda da üstte kalır (ekranı tek başına kullanan "exclusive" oyunlar hariç); boştaki ada orada ince bir çizgiye iner.
</details>

<details>
<summary><b>Ses, dosya rafı, pano, notlar, takvim, hava ve zamanlayıcı</b></summary>

- **Ses:** ses çalan her uygulamanın sesi ayrı ayrı ayarlanır ya da kapatılır; alttaki düğme çıkış cihazını değiştirir.
- **Dosya rafı:** dosyaları adaya sürükleyip bırakın, sonra raftan başka bir uygulamaya sürükleyin. Birkaç dosyaya tıklayıp seçerseniz birlikte sürüklenir. Çift tıklama dosyayı açar. Raf yalnızca yolları tutar; dosyalar taşınmaz, kopyalanmaz, raftan kaldırınca silinmez.
- **Telefondan dosya alma:** rafta **Telefondan al**'a basın, karekodu telefonun kamerasıyla okutun, açılan sayfadan dosya seçin. Dosyalar İndirilenler'e yeni adla kaydedilir ve rafa eklenir; hiçbiri kendiliğinden açılmaz. Alıcı yalnızca siz başlatınca çalışır, 5 dakika dosya gelmezse (en geç 20 dakikada) kapanır, dosya başına sınır 1 GB'tır. Telefon ve bilgisayar aynı ağda olmalıdır. İlk kullanımda Windows Güvenlik Duvarı izin sorabilir. Aktarım yerel ağda şifresizdir (HTTP); ortak ağlarda kullanmayın.
- **Pano:** kopyalanan son 20 metin; tıklayınca yeniden kopyalanır, 10 taneye kadar sabitlenebilir. Yalnızca bellekte durur. Parola yöneticilerinin gizli işaretlediği metinler alınmaz. Ayarlardan kapatılabilir.
- **Notlar:** kutuya tıklayıp yazın, **Enter** ekler, **Esc** bitirir. Tıklanan not yapıldı sayılıp alta iner. Notlar yalnızca bu bilgisayarda, `%APPDATA%\GlassIsland\notes.json` dosyasında durur. Hatırlatma için nota `@18:30`, `@yarın 9:00`, `@10dk` ya da `@2saat` ekleyin veya satırdaki zile basın; saati gelince ada Rahatsız Etmeyin açıkken de haber verir.
- **Takvim:** ay görünümü ve yaklaşan etkinlikler. Kendi takviminizin `https` bağlantısını ya da bir `.ics` dosyasının yolunu yapıştırın; vermeden hiçbir yere bağlanmaz. Bağlantı yalnızca bu bilgisayarda, Windows hesabınıza bağlı şifrelenmiş olarak saklanır.
- **Hava ve saatler:** seçtiğiniz şehirlerin saati (internetsiz) ve yazdığınız tek bir şehrin havası. Konum algılanmaz, şehir yazılmadan istek gönderilmez. Hava verisi [Open-Meteo.com](https://open-meteo.com/) (CC BY 4.0), şehir araması [GeoNames](https://www.geonames.org/) verisidir; şehir adı ve koordinatları Open-Meteo'ya gönderilir, sunucu kayıtlarında 90 güne kadar kalabilir.
- **Zamanlayıcı:** hazır süreler, pomodoro (25 dk çalışma, 5 dk mola) ve kronometre. Kalan süre boştaki adada görünür. Süre dolunca Rahatsız Etmeyin açıkken de uyarır.
- **Mikrofon ve kamera:** biri kullanılırken boştaki adada turuncu (mikrofon) ya da yeşil (kamera) nokta yanar.
- **Bilgisayarı ne yoruyor?** İşlemci ya da bellek 1 dakika boyunca %90'ın üstünde kalırsa ada en çok kullanan uygulamayı gösterir, tıklayınca Görev Yöneticisi açılır. Aynı konuda yarım saat içinde tekrar uyarmaz; Rahatsız Etmeyin açıkken susar, ayarlardan kapatılabilir.
- **Chrome'daki video adada:** YouTube ve diğer sitelerdeki video, hareket eden alanından bulunur. Chrome'da video oynarken başka bir pencereye geçerseniz video adada canlı sürer, Chrome'a dönünce kendiliğinden kapanır. Videoya tıklayınca Chrome öne gelir, × o videoyu gizler. Chrome örtülünce görüntüyü durdurduğu için bir kez yönetici olarak `reg add HKLM\Software\Policies\Google\Chrome /v WindowOcclusionEnabled /t REG_DWORD /d 0 /f` çalıştırıp Chrome'u yeniden başlatmak gerekir. Chrome simge durumuna küçültülürse ya da video arka sekmedeyse video görünmez.
- **Medya Oynatıcı'daki video adada:** Windows'un Medya Oynatıcı'sında video oynarken pencerenin üstü başka bir pencereyle örtülürse video adada sürer; oynatıcı yeniden görününce kapanır. Oynatıcı simge durumuna küçültülürse video görünmez. VLC desteklenmez.
- **Video boyu:** adadaki videonun üstünde tekerleği çevirmek (dokunmatik yüzeyde iki parmakla kaydırmak) ya da altındaki − ve + düğmeleri videoyu küçültür, büyütür; seçilen boy hatırlanır.
- **Şarkı sözleri:** ayarlardan açılırsa çalan şarkının o anki satırı kapalı adada, sıradaki satır da müzik sayfasında görünür. Sözler [LRCLIB](https://lrclib.net/)'den gelir; bunun için şarkı ve sanatçı adı bu siteye gönderilir. Sözü bulunamayan şarkıda ada yine uzar ve şarkının adını gösterir. Tarayıcıda yalnızca adı "Sanatçı - Şarkı" biçiminde olan ya da müzik kanalından gelen videolar aranır. Kapalı gelir, sözler diske yazılmaz.
- **Bildirimler:** ayarların **Kişiselleştir** sayfasından **Windows bildirimleri** eklenirse diğer uygulamaların yeni Windows bildirimleri 6 saniye adada görünür, tıklayınca uygulama açılır. Bu uygulamaların Windows kutusu ve bildirim sesi kapatılır (bir uygulamanın ilk bildirimi ikisinde de çıkabilir), bildirimler merkezde kalır; özellik kapanınca ya da GlassIsland'dan çıkınca kutular ve sesler geri açılır. Kapalı gelir. İçerik saklanmaz; Rahatsız Etmeyin açıkken gösterilmez.
- **İndirmeler:** tarayıcı İndirilenler klasörüne indirirken adada dosya adı, inen boyut ve hız, bitince onay görünür; biten karta tıklayınca dosya klasöründe gösterilir. Yalnızca dosya adı ve boyutu okunur. Tarayıcı toplam boyutu yarım dosyaya yazmadığı için yüzde gösterilmez. Ayarlardan kapatılabilir.
- **Kenar çubuğu:** ekranın sol kenarındaki kulba tıklayın ya da onu içeri çekin. **Projeler** seçtiğiniz klasördeki git projelerini ve son commitleri, **Dosyalar** favori klasörleri ve son dosyaları önizlemesiyle, **Bugün** ders programını, sınavları, takvimi ve notları gösterir. Yaklaşan ders veya sınav geri sayımı kapalı adada görünür. Bugün sekmesine eklediğiniz `.md` dosyalarının işaretsiz maddeleri (`- [ ]`) sarı yapışkan notlarda durur; tıklayıp onaylayınca dosyada işaretlenir. Ok paneli genişletir, **Esc** kapatır; ayarlardan kapatılabilir.
- **Kişiselleştirme:** ayarların **Kişiselleştir** sayfasında ada, dock ve kenar çubuğunun parçaları tek tıkla çıkarılır, geri eklenir ya da barın tamamı kapatılır. Hiçbir barın kullanmadığı servis arkada çalışmaz. Başlatıcıya "kişiselleştir" yazarak da açılır.
- **Görünüm:** ayarların **Ada** sayfasında beş vurgu rengi, üç boy ve üç köşe yuvarlaklığı seçilir. Kapalı adada oturan, ada açılınca içinde gezen, zıplayan ve süzülen bıçaklı küçük evcil hayvan (Civciv) **Kişiselleştir** sayfasından eklenir; kapalı gelir. Kapalı adada arada yanındaki boş yere yürüyüp döner; Rahatsız Etmeyin açıkken orada uyur, ada açılınca yine gezer.
- **Cam rengi:** ayarların **Ada** sayfasında varsayılan Füme camın yanında yedi renkli cam (Safir, Ametist, Gül, Kehribar, Zümrüt, Turkuaz, Kutup ışığı) ve tamamen saydam Şeffaf cam seçilebilir; ada, dock, başlatıcı, kenar çubuğu ve açılır menülerin tamamı bu görünüme bürünür.
- **Dil / Language:** ada, uyarılar ve menü Türkçe ya da İngilizce; yeniden başlatmadan değişir. Dock, Başlat ve başlatıcı şimdilik yalnızca Türkçedir.
</details>

<details>
<summary><b>Başlatıcı, çalışma düzenleri, ekran görüntüsü ve oyun modu</b></summary>

- **Dosyalar:** kullanıcı klasörünüzdeki dosyalar Windows'un kendi arama dizininden bulunur; hiçbir şey dışarı gönderilmez. Sağ tık: klasörde göster, rafa at, yolu kopyala.
- **Hesap ve çevirme:** `250*1,2`, `200+%18`, `50 km mil`, `72 f c`, `100 dolar`. **Enter** sonucu kopyalar. Döviz için Merkez Bankası'nın (TCMB) günlük kurları yalnızca döviz sorulduğunda indirilir; yazdığınız tutar gönderilmez. Kur, alış ve satışın ortasıdır.
- **Çalışma düzenleri:** pencerelerinizi yerleştirin, başlatıcıya `düzen Ders` yazıp **Enter**'a basın. Sonra düzene tıklamak uygulamaları açar ve yerlerine koyar. Uygulamaların içindeki belge ya da sekmeler kaydedilmez. Ayarlar penceresinden adı değiştirilir, güncellenir, silinir.
- **Ekran görüntüsü:** **Ctrl+PrtScn**, kontrol merkezindeki düğme ya da başlatıcı. Alanı sürükleyerek ya da pencereye tıklayarak seçin. Rafa atılanlar `Resimler\GlassIsland` klasörüne kaydedilir. Yazı tanıma Windows'un kendi motoruyla bu bilgisayarda yapılır.
- **Oyun modu:** Windows'un oyun olarak tanıdığı ya da Steam, Epic gibi mağaza klasörlerindeki uygulamalar tam ekranda öndeyken çalışır. Zamanlayıcı ve hatırlatmalar yine görünür. Rahatsız Etmeyin'i oyundan önce siz açtıysanız açık kalır.
</details>

<details>
<summary><b>Dock ve görev çubuğu</b></summary>

- Dock açıldığında her ekranın altında ayrı bir dock oluşur; ekrandan alan ayırmaz, uygulamalar tam ekranı kullanır. Gizliyken altta ince bir tutamaç görünür; fare alt kenara gelince dock açılır.
- Ekranda açık uygulama varken dock alt kenara yapışık bir çentiktir: açık uygulamalar solda büyük, yalnızca sabitlenmiş olanlar sağda küçük durur, etkin uygulama pencere başlığıyla genişler. Hiçbir uygulama açık değilken üç ayrı kapsüle ayrılır. Eski yüzen cam görünümü ayarlardan seçilebilir.
- Üstteki ada aynı ekranda saati ve pili gösterirken alt çentik bunları tekrarlamaz.
- Her dock yalnızca kendi ekranındaki açık pencereleri gösterir; sabitler ortaktır ve sürükleyerek sıralanabilir.
- **Windows görev çubuğunun yerini al** seçeneği Windows çubuğunu gizli tutar. Görev çubuğu GlassIsland kapanınca, hatta beklenmedik bir çökmede bile ayrı bir koruyucu süreçle geri getirilir. Uygulama çökerse Windows onu yeniden başlatır.
- Bu modda **Windows** tuşuna tek başına basmak GlassIsland Başlat menüsünü açar; Win+E, Win+L gibi birleşimler Windows'a iletilir.
- Dock ilk kullanımda Windows sabitlerini bir kez içe aktarır (`%APPDATA%\GlassIsland\Dock`). Windows'taki sabitleriniz değişmez.
- **Başlat** yüklü uygulamaları listeler ve arar; güç menüsünden kilitleme, yeniden başlatma, kapatma yapılır.
- **Hızlı ayarlar** ses, Rahatsız Etmeyin, ağ, pil ve sistem tepsisi uygulamalarını içerir. Yalnızca çift tıklamayla açılan tepsi uygulamaları da tek tıkla açılır.
- **Saat** takvimi açar. Windows bildirim geçmişi için [MSIX sürümü](packaging/README.md) gerekir; bildirimler diske kaydedilmez.
</details>

<details>
<summary><b>Yapay zekâ limitleri</b></summary>

Fareyle adanın üstüne gelip yapay zekâ sayfasını açınca her aracın durumu, 5 saatlik ve haftalık limitinden kalan yüzde ve sıfırlanmasına kalan süre görünür; kullanım hızıyla tahmini bitiş de gösterilir. **Oturumlar** sekmesi açık Claude ve Codex oturumlarını proje klasörünün adıyla sıralar: önce sizi bekleyenler, sonra çalışanlar, sonra son bir saatte bitenler. Biten oturumda **Son mesaj** yanıtın tamamını açar; mesaj yalnızca bellekte tutulur ve kapalı adada görünmez. Satıra tıklayınca, kancalar kuruluysa ve oturumun penceresi biliniyorsa o pencere öne gelir.

Üstteki **Bugün / 7 gün / 30 gün** seçenekleri token sayısını ve Claude için API fiyatlarıyla hesaplanan tahmini maliyeti gösterir.

- **Gemini (Antigravity):** 5 dakikada bir `agy usage --output-format json` (5 saatlik ve haftalık kota).
- **Codex:** oturum kayıtlarından otomatik.
- **Claude:** 3 dakikada bir Claude Code'un `/usage` ekranının kullandığı adresten, `.claude\.credentials.json` içindeki giriş anahtarıyla (anahtar yalnızca Anthropic'e gönderilir). Anahtarın süresi dolduysa GlassIsland `claude -p /usage` komutunu çalıştırır, Claude Code girişini kendisi yeniler (token harcamaz). Bu adres belgelenmemiştir; başarısız olursa terminaldeki `claude` oturumlarının durum satırı yedek olarak kullanılır.
</details>

<details>
<summary><b>Başlatıcı</b></summary>

**Ctrl+Space** ile açılır. Uygulama veya pencere adını yazıp **Enter** ile açın ya da pencereye geçin. Türkçe karakterleri sade yazabilir veya baş harflerle arayabilirsiniz (`vsc` → Visual Studio Code). Sık kullanılanlara sağ tıklayarak uygulamanın kendi menüsüne ulaşabilir ya da listeden kaldırabilirsiniz. Açılış geçmişi yalnızca yerelde (`%APPDATA%\GlassIsland\launch-history.json`) tutulur.
</details>

<details>
<summary><b>Claude Code nasıl algılanıyor?</b></summary>

Claude Code konuşma kayıtlarını `%USERPROFILE%\.claude\projects\` altına `.jsonl` olarak yazar (`CLAUDE_CONFIG_DIR` desteklenir). GlassIsland 2 saniyede bir en son değişen kayıtları okur:

- Son 15 saniyede yazıldıysa **çalışıyor**; bir araç çalışıyorsa 5 dakikaya kadar sessizlik de çalışıyor sayılır.
- Token sayısı `input + output + önbellek yazma` toplamıdır; önbellekten okunanlar sayılmaz. Alt ajanlar ve paralel oturumlar toplanır.
- Hiçbir şey internete gönderilmez.

İsteğe bağlı **Claude Code kancaları** (ayarların **Yapay zekâ** sayfasından kurulur/kaldırılır) onay isteklerini ve işin bitişini anında gösterir; adaya tıklayınca bekleyen oturumun penceresi öne gelir. Mevcut `settings.json` önce yedeklenir.
</details>

<details>
<summary><b>İzinleri adadan onaylamak</b></summary>

Kancalar kuruluyken Claude Code'un izin istekleri adada açılır: çalışacak komutun tamamı, **İzin ver**, **Reddet** ve **Terminalde yanıtla** düğmeleri görünür. Codex için aynı sayfadan **Codex izin kancası**nı kurun ve Codex'te `/hooks` yazıp kancayı bir kez onaylayın.

- Claude çoktan seçmeli bir soru sorarsa kart soruyu, bütün seçenekleri ve açıklamalarını gösterir. Hiçbiri önceden seçili gelmez; yanıt yalnızca **Gönder** deyince gider. Listede olmayan bir yanıt yazmak için **Terminalde yanıtla** deyin.
- 90 saniye yanıt verilmezse ya da GlassIsland kapalıysa karar verilmez; araç kendi sorusunu gösterir. Hiçbir şey kendiliğinden onaylanmaz.
- Claude'un ana oturumunda soru terminalde de görünür, ilk yanıt geçerlidir. Codex ve arka plandaki alt ajanlar önce adayı bekler; hemen terminale geçmek için **Terminalde yanıtla** deyin.
- Kart belirdikten sonraki 0,6 saniyede tıklama sayılmaz. Uzun komutlarda **İzin ver**, metnin sonuna inilince açılır. Görünmez karakterler `\u202E` gibi yazılır.
- Plan onayı, okunamayan sorular ve 20.000 karakterden uzun istekler terminalde kalır. Rahatsız Etmeyin açıkken kart çıkmaz.
- Kancalar, GlassIsland'ın ürettiği bir anahtar taşır; anahtarsız istekler reddedilir.
</details>

<details>
<summary><b>Kendi aracınızdan durum göndermek</b></summary>

GlassIsland yalnızca bu bilgisayardan erişilebilen bir adres açar: `http://localhost:47821/status`

```powershell
.\examples\send-status.ps1 -Source "Codex" -State running -Text "Testler yazılıyor" -Tokens 12000
.\examples\send-status.ps1 -Source "Codex" -State done
```

```bash
curl -X POST http://localhost:47821/status -H "Content-Type: application/json" \
     -d '{"source":"Benim botum","state":"running","text":"Veri işleniyor","tokens":3400}'
```

| Alan | Zorunlu | Açıklama |
|---|---|---|
| `state` | evet | `running`, `done` ya da `error` |
| `source` | hayır | Aracın adı (varsayılan "Uygulama") |
| `text` | hayır | Adada yazacak metin |
| `tokens` | hayır | Token sayısı |

Her `source` kendi durumunu tutar. `running`, `done`/`error` gelene ya da 10 dakika güncelleme olmayana kadar kalır; `done` ve `error` 5 saniye görünür.
</details>

<details>
<summary><b>Bilinen sınırlar</b></summary>

- Apple'ın Liquid Glass'ındaki kırılma efekti Windows'ta yok; Windows'un akrilik bulanıklığı da yuvarlak şekilleri yok saydığı için kullanılmıyor. Cam havası yarı saydam dolgu, parlama ve kenar ışığıyla veriliyor.
- Ada aynı anda tek ekranda görünür. Hangi ekran olacağı ayarlardaki **Adanın ekranı** ile seçilir; o ekran takılı değilse ana ekrana döner.
- Parlaklık çubuğu yalnızca dizüstü ekranlarında çalışır.
- Rahatsız Etmeyin, uygulamaların kendi çizdiği bildirim kutularını gizleyemez; yalnızca seslerini kısar.
</details>

## 📄 Lisans

[MIT](LICENSE) — özgürce kullanabilir, değiştirebilir ve dağıtabilirsiniz.
