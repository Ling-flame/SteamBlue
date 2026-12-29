$ErrorActionPreference = 'Stop'
$key = 'HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\local.steamblue.tray'
$folder = Join-Path $env:LOCALAPPDATA 'SteamBlue'
$file = Join-Path $folder 'edge-host.json'
$exe = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot 'SteamBlue.exe')).Path
if ($args[0] -eq 'remove') {
    if ((Test-Path -LiteralPath $key) -and ((Get-Item -LiteralPath $key).GetValue('') -eq $file)) {
        Remove-Item -LiteralPath $key
    }
    if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    Write-Host 'SteamBlue Edge host unregistered.'
    exit
}
if ((Test-Path -LiteralPath $key) -and ((Get-Item -LiteralPath $key).GetValue('') -ne $file)) {
    throw 'The native messaging name is already in use.'
}
New-Item -ItemType Directory -Path $folder -Force | Out-Null
$manifest = [ordered]@{
    name = 'local.steamblue.tray'
    description = 'SteamBlue tray'
    path = $exe
    type = 'stdio'
    allowed_origins = @('chrome-extension://egaepghafkoappejecpjjaagalfheilb/')
} | ConvertTo-Json
[IO.File]::WriteAllText($file,$manifest,(New-Object Text.UTF8Encoding($false)))
New-Item -Path $key -Force | Out-Null
Set-Item -LiteralPath $key -Value $file
Write-Host 'Registered. Load this unpacked folder on edge://extensions/'
Write-Host (Join-Path $PSScriptRoot 'Edge')
