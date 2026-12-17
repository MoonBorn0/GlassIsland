# GlassIsland adasına yapay zeka durumu gönderir.
# Kullanım:
#   .\send-status.ps1 -State running -Text "Model eğitiliyor" -Tokens 12000
#   .\send-status.ps1 -State done -Source "Codex"
param(
    [ValidateSet('running', 'done', 'error')] [string] $State = 'running',
    [string] $Source = 'Script',
    [string] $Text = '',
    [long] $Tokens = -1
)

$body = @{ source = $Source; state = $State; text = $Text }
if ($Tokens -ge 0) { $body.tokens = $Tokens }

Invoke-RestMethod -Method Post -Uri 'http://localhost:47821/status' `
    -ContentType 'application/json; charset=utf-8' `
    -Body ([System.Text.Encoding]::UTF8.GetBytes(($body | ConvertTo-Json -Compress)))
