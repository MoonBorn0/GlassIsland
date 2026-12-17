# GlassIsland Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Windows 11 için üst ortada duran, cam görünümlü, Dynamic Island benzeri bir WPF uygulaması (müzik, yapay zeka durumu/token, ses/parlaklık, pil).

**Architecture:** Platformdan bağımsız mantık (`GlassIsland.Core`, net8.0) Linux'ta xUnit ile test edilir. WPF uygulaması (`GlassIsland.App`) Windows API'lerini servislerle sarar, olayları `IslandStateMachine`'e besler ve 60 fps'lik bir döngüyle pencereyi/bölgeyi (`SetWindowRgn`) hedef boyuta yaklaştırır.

**Tech Stack:** .NET 8, WPF + WinForms NotifyIcon, Windows.Media.Control (TFM `net8.0-windows10.0.19041.0`), NAudio.Wasapi, System.Management, xUnit, GitHub Actions (windows-latest).

**Spec:** `docs/superpowers/specs/2026-12-17-glass-island-design.md`

## Global Constraints
- Kullanıcıya görünen metinler Türkçe.
- Durum adresi: `http://localhost:47821/status`, `POST` JSON `{source, state: "running"|"done"|"error", text, tokens}`.
- Öncelik: Level (ses/parlaklık) > Battery > Ai > Media > Idle.
- Claude Code "çalışıyor" eşiği: transcript son 15 sn içinde değişti.
- Windows ses kutusunu gizleme varsayılan **kapalı**.
- Tek dosya exe: `dotnet publish -r win-x64 -p:PublishSingleFile=true --self-contained true`.
- Linux'ta derleme için `EnableWindowsTargeting=true`.

## Review Focus
- Claude Code JSONL aynı mesajı birden çok satırda tekrarlar → tokenlar `message.id` ile tekilleştirilmeli (Task 2 testi).
- Bozuk/yarım yazılmış JSONL satırı (dosya yazılırken okunur) → satır atlanır, çökme yok (Task 2 testi).
- Geçersiz/boş JSON veya bilinmeyen `state` ile POST → 400, ada değişmez (Task 3 testi).
- Müzik yokken ve yapay zeka bittikten sonra ada boş hale dönmeli; Done/Error 5 sn sonra kaybolur (Task 4 testi).
- Medya oturumu olmayan / ses aygıtı olmayan / parlaklık desteklemeyen (masaüstü monitör) sistem → servis sessizce devre dışı (Task 6: try/catch, build).

---

### Task 1: Çözüm iskeleti + TokenFormatter

**Files:**
- Create: `GlassIsland.sln`, `src/GlassIsland.Core/GlassIsland.Core.csproj`, `src/GlassIsland.Core/TokenFormatter.cs`, `tests/GlassIsland.Core.Tests/GlassIsland.Core.Tests.csproj`, `tests/GlassIsland.Core.Tests/TokenFormatterTests.cs`, `.gitignore`

**Interfaces:** Produces `static string TokenFormatter.Format(long tokens)`.

- [ ] Step 1: `git init`, dotnet new sln/classlib/xunit, referanslar.
- [ ] Step 2: Test `Format_UsesCompactUnits`: `0→"0"`, `950→"950"`, `1234→"1.2K"`, `45200→"45.2K"`, `1000000→"1M"`, `1350000→"1.4M"`; kültürden bağımsız nokta.
- [ ] Step 3: `dotnet test` → FAIL. Step 4: Uygula (bir ondalık, sondaki `.0` atılır, InvariantCulture). Step 5: PASS. Step 6: Commit.

### Task 2: Claude Code transcript token toplama

**Files:** Create `src/GlassIsland.Core/ClaudeTranscript.cs`, `tests/.../ClaudeTranscriptTests.cs`

**Interfaces:** Produces `record TokenUsage(long Input, long Output, long CacheCreation, long CacheRead) { long Total => Input+Output+CacheCreation+CacheRead; }` and `static TokenUsage ClaudeTranscript.SumUsage(IEnumerable<string> lines)`.

- [ ] Test `SumUsage_AddsAssistantUsage`: iki farklı `message.id` → alanlar toplanır.
- [ ] Test `SumUsage_DedupesByMessageId`: aynı `message.id` üç satır → bir kez sayılır.
- [ ] Test `SumUsage_SkipsMalformedAndNonAssistant`: `"{bad"`, `""`, `type:"user"` satırları → sayılmaz.
- [ ] FAIL → System.Text.Json `JsonDocument` ile uygula (`type=="assistant"`, `message.usage.input_tokens/output_tokens/cache_creation_input_tokens/cache_read_input_tokens`, eksik alan 0) → PASS → Commit.

### Task 3: Durum adresi gövdesi

**Files:** Create `src/GlassIsland.Core/AiStatus.cs`, `tests/.../AiStatusTests.cs`

**Interfaces:** Produces `enum AiState { Running, Done, Error }`, `record AiStatus(string Source, AiState State, string Text, long? Tokens, DateTime UpdatedAt)`, `static bool AiStatus.TryParse(string json, DateTime now, out AiStatus? status)`.

- [ ] Testler: geçerli gövde → alanlar dolu; `source` yoksa `"Uygulama"`; `text` yoksa boş; `state` büyük/küçük harf duyarsız; geçersiz JSON / bilinmeyen state / state yok → false.
- [ ] FAIL → uygula → PASS → Commit.

### Task 4: Ada durum makinesi + boyutlar

**Files:** Create `src/GlassIsland.Core/IslandStateMachine.cs`, `src/GlassIsland.Core/IslandLayout.cs`, tests.

**Interfaces:** Produces
- `record MediaInfo(string Title, string Artist, bool IsPlaying)`
- `enum LevelKind { Volume, Brightness }`, `enum IslandViewKind { Idle, Media, Ai, Battery, Level }`
- `record IslandView(IslandViewKind Kind, MediaInfo? Media = null, AiStatus? Ai = null, LevelKind Level = default, double Value = 0, bool Charging = false)`
- `IslandStateMachine`: `SetMedia(MediaInfo?)`, `SetAi(AiStatus?)`, `ShowLevel(LevelKind, double value0to1, DateTime now)` (2 sn), `ShowBattery(int percent, bool charging, DateTime now)` (3 sn, `Value`=percent), `IslandView Current(DateTime now)`.
- `static (double Width, double Height) IslandLayout.SizeFor(IslandViewKind kind, bool hovered)`: Idle 120×32, Media 300×40 (hover 340×120), Ai 300×40 (hover 340×80), Level 300×40, Battery 220×40.

- [ ] Testler: boş → Idle; medya → Media; duraklatılmış medya da Media; Ai Running medyayı ezer; Level her şeyi ezer ve 2 sn sonra biter; Battery 3 sn; Ai Done `UpdatedAt+5sn` sonra görünmez; Running süresiz; boyut tablosu.
- [ ] FAIL → uygula → PASS → Commit.

### Task 5: WPF uygulaması — cam pencere, animasyon, tepsi simgesi

**Files:** Create `src/GlassIsland.App/GlassIsland.App.csproj`, `App.xaml(.cs)`, `IslandWindow.xaml(.cs)`, `Native/Win32.cs`, `Native/Glass.cs`, `Settings/AppSettings.cs`, `TrayIcon.cs`, `app.ico`

**Interfaces:** Consumes Task 1–4. Produces `IslandWindow.Machine` (IslandStateMachine), `AppSettings { bool Acrylic=true; bool LightGlass=false; bool HideNativeOsd=false; bool StartWithWindows=false; Load(); Save(); }` (`%APPDATA%\GlassIsland\settings.json`).

- [ ] Pencere: `WindowStyle=None`, `AllowsTransparency=True`, `Topmost`, `ShowInTaskbar=False`, `WS_EX_TOOLWINDOW|WS_EX_NOACTIVATE`, genişlik 360×140, birincil ekranın üst ortasında y=6.
- [ ] `Glass.EnableAcrylic(hwnd, tintArgb)` (`SetWindowCompositionAttribute`, ACCENT_ENABLE_ACRYLICBLURBEHIND=4) ve `Glass.SetRoundRegion(hwnd, x,y,w,h,radius)` (`CreateRoundRectRgn`+`SetWindowRgn`, DPI ölçekli).
- [ ] `CompositionTarget.Rendering` döngüsü: mevcut boyut hedefe yay benzeri yumuşatma ile yaklaşır (`cur += (target-cur)*0.22`); eşik altında döngü bölge güncellemeyi bırakır (boşta işlemci ~0). İçerik katmanları (Idle/Media/Ai/Level/Battery) opaklık geçişi ile değişir.
- [ ] Cam görünümü XAML: yarı saydam koyu dolgu, üstte beyaz→şeffaf parlama gradyanı, 1px açık kenar ışığı; `LightGlass` ise açık renk.
- [ ] Hover: `MouseEnter/Leave` → `SizeFor(kind, hovered)`.
- [ ] Tepsi: NotifyIcon menüsü "Cam efekti", "Açık cam", "Windows ses kutusunu gizle", "Windows ile başlat" (HKCU Run), "Çıkış".
- [ ] Doğrula: `dotnet build src/GlassIsland.App -c Release` → 0 hata. Commit.

### Task 6: Servisler

**Files:** Create `src/GlassIsland.App/Services/MediaService.cs`, `VolumeService.cs`, `BrightnessService.cs`, `BatteryService.cs`, `ClaudeWatcher.cs`, `StatusServer.cs`, `NativeOsdHider.cs`; Modify `App.xaml.cs` (bağlama).

**Interfaces:** Her servis `IDisposable`, `Start()`; olayları UI thread'ine `Dispatcher` ile iletir ve `IslandStateMachine`'i çağırır. `MediaService` ayrıca `Task PlayPauseAsync()/NextAsync()/PreviousAsync()` ve `event Action<BitmapImage?> ThumbnailChanged`.

- [ ] Media: `GlobalSystemMediaTransportControlsSessionManager.RequestAsync()`, `CurrentSessionChanged`, `MediaPropertiesChanged`, `PlaybackInfoChanged`; küçük resim akışı → BitmapImage.
- [ ] Volume: NAudio `MMDeviceEnumerator` varsayılan render aygıtı, `OnVolumeNotification` → `ShowLevel(Volume, mute?0:scalar)`.
- [ ] Brightness: `ManagementEventWatcher` `root\WMI` `SELECT * FROM WmiMonitorBrightnessEvent` → `ShowLevel(Brightness, Brightness/100)`; desteklenmezse sessizce kapanır.
- [ ] Battery: `SystemEvents.PowerModeChanged` + `SystemInformation.PowerStatus`; şarj durumu değişince `ShowBattery`. Pil yoksa çalışmaz.
- [ ] ClaudeWatcher: 2 sn'lik zamanlayıcı; `%USERPROFILE%\.claude\projects` altındaki en son değişen `*.jsonl`; 15 sn içindeyse `SetAi(Running, "Claude çalışıyor", tokens)`, önceden Running idiyse ve artık değilse `Done, "Claude bitti"`. Dosya paylaşımlı okunur (`FileShare.ReadWrite`); token toplamı dosya boyutu değişince yeniden hesaplanır.
- [ ] StatusServer: `HttpListener` `http://localhost:47821/`; `POST /status` → `AiStatus.TryParse` → 200/400; `GET /` → kısa yardım metni. Port doluysa sessizce kapanır.
- [ ] NativeOsdHider: `HideNativeOsd` açıksa `FindWindow("NativeHWNDHost", null)` içindeki `DirectUIHWND` penceresini `ShowWindow(SW_HIDE)` ile gizler (ses tuşuna ilk basıştan sonra oluştuğu için 1 sn'lik denemeler); kapatılınca `SW_SHOW` değil, sadece gizlemeyi bırakır.
- [ ] Media görünümünde hover kontrolleri (◀◀ ▶/❚❚ ▶▶) `MediaService`'e bağlanır.
- [ ] Doğrula: `dotnet build -c Release` 0 hata; `dotnet test` PASS. Commit.

### Task 7: CI + README

**Files:** Create `.github/workflows/build.yml`, `README.md`, `examples/send-status.ps1`

- [ ] Workflow: `windows-latest`, `dotnet test`, `dotnet publish` (Global Constraints'teki komut), `GlassIsland.exe` artifact; `v*` etiketinde GitHub Release'e ekler.
- [ ] README (Türkçe): ne yapar, indirme, durum adresine nasıl gönderilir (PowerShell ve curl örneği), Claude Code nasıl algılanır, bilinen sınırlar (Liquid Glass yaklaşık).
- [ ] Commit.
