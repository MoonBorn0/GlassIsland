# GlassIsland

Windows 11 için ekranın üst ortasında duran, iPhone'daki **Dynamic Island** gibi büyüyüp küçülen,
**Liquid Glass** havasında cam görünümlü küçük bir uygulama.

## Neler gösterir?

| Durum | Adada görünen |
|---|---|
| Müzik çalıyor | Albüm kapağı, şarkı adı, hareketli ses çubukları. Fareyle üstüne gelince sanatçı ve ◀◀ ▶ ▶▶ tuşları. Spotify, YouTube, tarayıcı… Windows'un medya kontrolüne düşen her şey. |
| Claude Code | "Claude çalışıyor" ve token sayısı. Kancalar kuruluysa "Claude onay bekliyor". İş bitince "Claude bitti". |
| Codex CLI | "Codex çalışıyor" ve token sayısı. İş bitince "Codex bitti" veya "Codex: hata". `CODEX_HOME` desteklenir. |
| Antigravity CLI (`agy`) | "Gemini çalışıyor" ve token sayısı. 20 saniye yeni kayıt gelmeyince "Gemini bitti". |
| Başka bir yapay zeka aracı / script | Yerel durum adresine gönderdiği metin, durum ve token sayısı (aşağıya bakın). |
| Ses / parlaklık değişti | 2 saniyelik cam çubuk ve yüzde. |
| Şarj takıldı / çıkarıldı | 3 saniye pil yüzdesi. |

Aynı anda birden fazla şey olursa sıra: ses/parlaklık → pil → yapay zeka → müzik.
Müzik ve çalışan yapay zeka yeni bir olayda (müzik başladı, şarkı değişti, durum değişti) 5 saniye görünür, sonra ada
ince bir çizgiye çekilir; fareyle üstüne gelince açılır. Onay bekleyen ya da biten yapay zeka çekilmez.
Tam ekran oyun, video ya da sunum açıkken ada kendini gizler.

## Token çubuğu

Fareyi ekranın sağ kenarına götürünce token çubuğu açılır. Limitleri ve token kullanımını burada
görebilirsiniz. Çubuğu açık tutmak için üzerindeki sabitleme düğmesini veya bildirim alanındaki
**Token çubuğunu sabitle** seçeneğini kullanın. Tam ekranda çubuk sabitlenmiş olsa bile gizlenir.

Çubuğun ayarlarında **Token maliyetleri** tablosunu bulabilirsiniz. API fiyatlarıyla hesaplanan
tutarlar tahminidir ve abonelik ücretinizi göstermez.

## Başlatıcı

**Ctrl+Space** ile başlatıcıyı açıp kapatın. Uygulama veya açık pencere adını yazıp
**Enter** ile uygulamayı başlatın ya da pencereye geçin. Türkçe karakterleri sade
yazabilir veya baş harflerle arayabilirsiniz (örneğin `vsc` ile Visual Studio Code).
Kısayol başka bir programdaysa tepsi menüsünden **Başlatıcıyı aç** seçeneğini kullanın.

Sık kullanılanları sıralamak için uygulama kimliği, açılma sayısı ve son açılış zamanı
yerel olarak `%APPDATA%\GlassIsland\launch-history.json` dosyasında tutulur.

## Dock ve görev çubuğu

Görev çubuğunu renklendirme seçeneği (`TaskbarTint`) Windows çubuğuna GlassIsland’ın cam rengini uygular. Dock seçeneği (`Dock`) bundan bağımsızdır. Dock açıldığında ana ekranın altındaki 64 DIP alan ayrılır ve Windows görev çubuğu otomatik gizlenir. Dock kapatıldığında veya GlassIsland’dan çıkıldığında önceki otomatik gizleme ayarı geri yüklenir. Beklenmedik bir kapanıştan sonra geri yükleme bilgisi `%APPDATA%\GlassIsland\dock-taskbar.json` dosyasında tutulur ve Dock kapalıysa sonraki başlangıçta uygulanır.

Dock önce görev çubuğuna sabitlenmiş `.lnk` kısayollarını dosya adına göre, ardından çalışan diğer uygulamaları ilk görüldükleri sırayla gösterir. Kısayol dosyası olmayan bazı Store uygulamaları yalnızca çalışırken görünür. **Win+B** Windows bildirim alanına odaklanır. Tepsi simgelerine buradan ulaşabilirsiniz.

## Kurulum

1. [Releases](../../releases) sayfasından ya da **Actions** sekmesindeki son derlemeden `GlassIsland.exe` dosyasını indirin.
2. Çift tıklayın. Kurulum gerekmez, .NET de kurulu olmak zorunda değil.
3. Windows SmartScreen uyarısı çıkarsa **Ek bilgi → Yine de çalıştır** deyin (dosya imzasız).

Bildirim alanındaki (saatin yanındaki) simgeye sağ tıklayarak ayarları değiştirebilirsiniz:

- **Cam efekti (yarı saydam)** — kapalıyken düz koyu/açık dolgu.
- **Açık renk cam**
- **Token çubuğunu sabitle**
- **Windows ses kutusunu gizle** *(deneysel; bazı Windows 11 sürümlerinde işe yaramayabilir)*
- **Windows ile başlat**
- **Çıkış**

Ayarlar `%APPDATA%\GlassIsland\settings.json` dosyasında tutulur.

## Limitler

GlassIsland, Antigravity (Gemini) kotasını 5 dakikada bir `agy usage --output-format json` ile okur (5 saatlik ve haftalık).
GlassIsland, Codex limitlerini oturum kayıtlarından otomatik olarak okur.
GlassIsland, Claude limitlerini 3 dakikada bir Claude Code'un `/usage` ekranının kullandığı
`api.anthropic.com/api/oauth/usage` adresinden okur. Bunun için `.claude\.credentials.json` içindeki
giriş anahtarını kullanır; anahtar yalnızca Anthropic'e gönderilir. Bu adres belgelenmemiştir ve ileride değişebilir.
Anahtar yoksa ya da istek başarısız olursa terminaldeki `claude` oturumlarının durum satırı yedek olarak kullanılır
(bildirim alanından **Claude Code kancalarını kur**; mevcut özel durum satırınız varsa GlassIsland onu değiştirmez).

## Claude Code nasıl algılanıyor?

Claude Code, konuşma kayıtlarını `%USERPROFILE%\.claude\projects\` altına `.jsonl` dosyaları olarak yazar
(`CLAUDE_CONFIG_DIR` ayarlıysa oradaki `projects` klasörü kullanılır). GlassIsland 2 saniyede bir en son
değişen kayıtları okur:

- Son 15 saniyede yazıldıysa → **çalışıyor**. Claude bir araç çalıştırıyorsa (uzun derleme, test) 5 dakikaya kadar
  sessiz kalsa da çalışıyor sayılır; böylece arada yanlışlıkla "bitti" görünmez.
- Token sayısı, oturumdaki yanıtların `input + output + önbellek yazma` toplamıdır. Önbellekten tekrar okunan
  tokenlar sayılmaz (yoksa uzun oturumlarda milyonlar görünürdü). Alt ajanlar ana oturuma eklenir; aynı anda
  birden fazla oturum çalışıyorsa tokenlar toplanır ve "(2 oturum)" yazar.
- Hiçbir şey internete gönderilmez; sadece kendi bilgisayarınızdaki dosyalar okunur.

**İsteğe bağlı kancalar** için bildirim alanındaki simgeye sağ tıklayıp **Claude Code kancalarını kur** seçeneğini kullanın.
İzin istekleri ve işin bitişi hemen görünür. Adaya tıklayınca bekleyen oturumun penceresi öne gelir.
Mevcut `settings.json` ilk değişiklikten önce `settings.json.glassisland.bak` olarak yedeklenir.
Aynı menüden **Claude Code kancalarını kaldır** seçeneğiyle GlassIsland kancalarını silebilirsiniz.

## Kendi aracınızdan durum göndermek

GlassIsland, yalnızca sizin bilgisayarınızdan erişilebilen bir adres açar: `http://localhost:47821/status`

```powershell
# PowerShell
.\examples\send-status.ps1 -Source "Codex" -State running -Text "Testler yazılıyor" -Tokens 12000
.\examples\send-status.ps1 -Source "Codex" -State done
```

```bash
# curl
curl -X POST http://localhost:47821/status -H "Content-Type: application/json" \
     -d '{"source":"Benim botum","state":"running","text":"Veri işleniyor","tokens":3400}'
```

| Alan | Zorunlu | Açıklama |
|---|---|---|
| `state` | evet | `running`, `done` ya da `error` |
| `source` | hayır | Aracın adı (varsayılan "Uygulama") |
| `text` | hayır | Adada yazacak metin |
| `tokens` | hayır | Token sayısı |

Her `source` kendi durumunu tutar; Claude ile kendi aracınız birbirini silmez. `running` siz `done`/`error`
gönderene kadar ya da 10 dakika güncelleme gelmeyene kadar kalır; `done` ve `error` 5 saniye görünür.

## Bilinen sınırlar

- Apple'ın Liquid Glass'ındaki "arkadaki görüntüyü kırma" efekti Windows'ta yok. Windows'un akrilik bulanıklığı da
  kullanılmıyor: adanın yuvarlak şeklini yok sayıp arkasına koyu bir dikdörtgen çiziyor. Cam havası yarı saydam dolgu,
  parlama ve kenar ışığıyla veriliyor; arkadaki görüntü bulanık değil, soluk görünür.
- Ada yalnızca ana ekranda görünür.
- Parlaklık çubuğu yalnızca dizüstü ekranlarında çalışır (harici monitörler Windows'a parlaklık bildirmez).

## Geliştirme

```bash
dotnet test                                  # mantık testleri (Linux/macOS/Windows)
dotnet build src/GlassIsland.App -c Release  # Windows uygulaması
dotnet publish src/GlassIsland.App -c Release -r win-x64 -p:PublishSingleFile=true --self-contained true -o publish
```

- `src/GlassIsland.Core` — platformdan bağımsız mantık: durum önceliği, token hesabı, ayarlar.
- `src/GlassIsland.App` — WPF penceresi, cam efekti ve Windows servisleri.
