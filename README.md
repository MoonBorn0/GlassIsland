# GlassIsland

Windows 11 için ekranın üst ortasında duran, iPhone'daki **Dynamic Island** gibi büyüyüp küçülen,
**Liquid Glass** havasında cam görünümlü küçük bir uygulama.

## Neler gösterir?

| Durum | Adada görünen |
|---|---|
| Müzik çalıyor | Albüm kapağı, şarkı adı, hareketli ses çubukları. Fareyle üstüne gelince sanatçı ve ◀◀ ▶ ▶▶ tuşları. Spotify, YouTube, tarayıcı… Windows'un medya kontrolüne düşen her şey. |
| Claude Code çalışıyor | "Claude çalışıyor" + harcanan token sayısı. İş bitince kısa süre "Claude bitti". |
| Başka bir yapay zeka aracı / script | Yerel durum adresine gönderdiği metin, durum ve token sayısı (aşağıya bakın). |
| Ses / parlaklık değişti | 2 saniyelik cam çubuk ve yüzde. |
| Şarj takıldı / çıkarıldı | 3 saniye pil yüzdesi. |

Aynı anda birden fazla şey olursa sıra: ses/parlaklık → pil → yapay zeka → müzik.
Tam ekran oyun, video ya da sunum açıkken ada kendini gizler.

## Kurulum

1. [Releases](../../releases) sayfasından ya da **Actions** sekmesindeki son derlemeden `GlassIsland.exe` dosyasını indirin.
2. Çift tıklayın. Kurulum gerekmez, .NET de kurulu olmak zorunda değil.
3. Windows SmartScreen uyarısı çıkarsa **Ek bilgi → Yine de çalıştır** deyin (dosya imzasız).

Bildirim alanındaki (saatin yanındaki) simgeye sağ tıklayarak ayarları değiştirebilirsiniz:

- **Cam efekti (bulanıklık)** — kapalıyken düz koyu/açık dolgu.
- **Açık renk cam**
- **Windows ses kutusunu gizle** *(deneysel; bazı Windows 11 sürümlerinde işe yaramayabilir)*
- **Windows ile başlat**
- **Çıkış**

Ayarlar `%APPDATA%\GlassIsland\settings.json` dosyasında tutulur.

## Claude Code nasıl algılanıyor?

Claude Code, konuşma kayıtlarını `%USERPROFILE%\.claude\projects\` altına `.jsonl` dosyaları olarak yazar
(`CLAUDE_CONFIG_DIR` ayarlıysa oradaki `projects` klasörü kullanılır). GlassIsland 2 saniyede bir en son
değişen kaydı okur:

- Son 15 saniyede yazıldıysa → **çalışıyor**. Claude bir araç çalıştırıyorsa (uzun derleme, test) 5 dakikaya kadar
  sessiz kalsa da çalışıyor sayılır; böylece arada yanlışlıkla "bitti" görünmez.
- Token sayısı, oturumdaki yanıtların `input + output + önbellek yazma` toplamıdır. Önbellekten tekrar okunan
  tokenlar sayılmaz (yoksa uzun oturumlarda milyonlar görünürdü). Alt ajanlar ana oturuma eklenir; aynı anda
  birden fazla oturum çalışıyorsa tokenlar toplanır ve "(2 oturum)" yazar.
- Hiçbir şey internete gönderilmez; sadece kendi bilgisayarınızdaki dosyalar okunur.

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

- Apple'ın Liquid Glass'ındaki "arkadaki görüntüyü kırma" efekti Windows'ta yok; burada Windows'un akrilik
  bulanıklığı + parlama ve kenar ışığıyla yakın bir görünüm elde ediliyor.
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
