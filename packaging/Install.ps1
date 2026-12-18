# GlassIsland'ı kullanıcının program klasörüne kurar ve her Windows açılışında başlatır.
# Yeniden çalıştırmak güncelleme yapar: çalışan GlassIsland kapatılır, yeni sürüm kopyalanıp başlatılır.
# Kullanım (depo kökünden):  powershell -ExecutionPolicy Bypass -File packaging\Install.ps1
$ErrorActionPreference = 'Stop'

$repo  = Split-Path $PSScriptRoot -Parent
$dest  = Join-Path $env:LOCALAPPDATA 'Programs\GlassIsland'
$stage = Join-Path $env:TEMP 'GlassIsland-publish'

# Çalışan kopya (ve görev çubuğu yardımcısı) dosyaları kilitler. Yeni sürüm açılınca Windows çubuğunu yine gizler.
Get-Process GlassIsland -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Seconds 1

Write-Host 'Derleniyor...'
if (Test-Path $stage) { Remove-Item $stage -Recurse -Force }
dotnet publish (Join-Path $repo 'src\GlassIsland.App') -c Release -o $stage --nologo -v q
if ($LASTEXITCODE -ne 0) {
    # Görev çubuğu gizli kalmasın: varsa eski kurulu sürümü yeniden başlat.
    $old = Join-Path $dest 'GlassIsland.exe'
    if (Test-Path $old) { Start-Process $old }
    throw 'dotnet publish başarısız oldu.'
}

New-Item -ItemType Directory -Force $dest | Out-Null
robocopy $stage $dest /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
if ($LASTEXITCODE -ge 8) { throw "Kopyalama başarısız oldu (robocopy $LASTEXITCODE)." }
Remove-Item $stage -Recurse -Force

$exe = Join-Path $dest 'GlassIsland.exe'
# Uygulamanın "Windows ile başlat" ayarıyla aynı kayıt (uygulama açılışta yolu kendisi de günceller).
Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'GlassIsland' -Value "`"$exe`""

Start-Process $exe
Write-Host "Kuruldu ve başlatıldı: $exe"
Write-Host 'Her Windows açılışında otomatik başlayacak.'
