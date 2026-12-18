param([string]$Publisher = 'CN=GlassIsland', [string]$MakeAppx, [switch]$UnsignedTest)
$ErrorActionPreference = 'Stop'
if (!$MakeAppx) {
    $MakeAppx = (Get-Command makeappx.exe -ErrorAction SilentlyContinue).Source
}
if (!$MakeAppx) {
    $sdk = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
    $MakeAppx = Get-ChildItem "$sdk\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$MakeAppx) {
    $MakeAppx = Get-ChildItem "$env:USERPROFILE\.nuget\packages\microsoft.windows.sdk.buildtools\*\bin\*\x64\makeappx.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName -Descending | Select-Object -First 1 -ExpandProperty FullName
}
if (!$MakeAppx) { throw 'Windows SDK makeappx.exe bulunamadi. -MakeAppx ile tam yolu belirtin.' }
$app = Join-Path $PSScriptRoot '..\src\GlassIsland.App'
$output = Join-Path $app 'bin\msix'
$stage = Join-Path $output ([guid]::NewGuid().ToString('N'))
$package = Join-Path $output 'GlassIsland-x64-unsigned.msix'
if ($UnsignedTest) {
    $Publisher += ', OID.2.25.311729368913984317654407730594956997722=1'
    $package = Join-Path $output 'GlassIsland-x64-test.msix'
}
dotnet publish "$app\GlassIsland.App.csproj" -c Release -r win-x64 --self-contained true -o $stage
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed' }
[xml]$manifest = Get-Content "$PSScriptRoot\AppxManifest.xml" -Raw -Encoding UTF8
$manifest.Package.Identity.SetAttribute('Publisher', $Publisher)
$manifest.Save("$stage\AppxManifest.xml")
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Path "$stage\Assets" -Force | Out-Null
$icon = [System.Drawing.Icon]::new("$app\app.ico", 256, 256)
try {
    foreach ($size in 44, 50, 150) {
        $image = [System.Drawing.Bitmap]::new($size, $size)
        $graphics = [System.Drawing.Graphics]::FromImage($image)
        try {
            $graphics.DrawIcon($icon, [System.Drawing.Rectangle]::new(0, 0, $size, $size))
            $image.Save("$stage\Assets\Logo$size.png", [System.Drawing.Imaging.ImageFormat]::Png)
        } finally {
            $graphics.Dispose()
            $image.Dispose()
        }
    }
} finally { $icon.Dispose() }
& $MakeAppx pack /d $stage /p $package /o
if ($LASTEXITCODE -ne 0) { throw 'MakeAppx pack failed' }
Write-Output $package
