[CmdletBinding()]
param([switch]$Test)

$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
if (-not [Environment]::Is64BitOperatingSystem) {throw 'Windows x64 required'}
$csc = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw '.NET Framework 4.8 compiler required' }
$version = '1.0.4402.50'
$hash = 'CE932A5FC2E49A050839434EEC3D31F8FF0B7CB8E2FFCC79CB541B256F4B1F2B'
$pkg = "build\microsoft.web.webview2.$version.nupkg"
$out = 'dist\SteamBlue'
New-Item -ItemType Directory -Force -Path 'build',"$out\Edge" | Out-Null
if (!(Test-Path -LiteralPath $pkg)) {
    $url = "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg"
    $options = @{}
    if ($env:HTTPS_PROXY) { $options.Proxy = $env:HTTPS_PROXY }
    Invoke-WebRequest -UseBasicParsing -TimeoutSec 60 -Uri $url -OutFile "$pkg.tmp" @options
    if ((Get-FileHash -LiteralPath "$pkg.tmp").Hash -ne $hash) {throw 'Invalid WebView2 package hash'}
    Move-Item -LiteralPath "$pkg.tmp" -Destination $pkg
}
if ((Get-FileHash -LiteralPath $pkg).Hash -ne $hash) {throw 'Invalid WebView2 package hash'}
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$libs = @('lib/net462/Microsoft.Web.WebView2.Core.dll','lib/net462/Microsoft.Web.WebView2.WinForms.dll','runtimes/win-x64/native/WebView2Loader.dll')
$package = [IO.Compression.ZipFile]::OpenRead((Resolve-Path -LiteralPath $pkg).Path)
try {
    foreach($path in $libs) {
        $entry=$package.GetEntry($path)
        $dll=Join-Path $out $entry.Name
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $PSScriptRoot $dll),$true)
        Copy-Item -LiteralPath $dll -Destination build -Force
    }
} finally { $package.Dispose() }

$assets = @('使用说明.txt','Register-Edge.cmd','Unregister-Edge.cmd','EdgeHost.ps1','Edge/manifest.json','Edge/worker.js','Edge/bridge.js')
foreach($name in $assets) {
    Copy-Item -LiteralPath (Join-Path app $name) -Destination (Join-Path $out $name) -Force
}
Copy-Item -LiteralPath 'third-party\WebView2-LICENSE.txt' -Destination "$out\WebView2-LICENSE.txt" -Force
$common = @('/nologo','/codepage:65001','/platform:x64','/optimize+','/r:System.Web.Extensions.dll',"/r:$out\Microsoft.Web.WebView2.Core.dll","/r:$out\Microsoft.Web.WebView2.WinForms.dll","/resource:$out\Edge\bridge.js,bridge.js",'src\Switch.cs','src\Bridge.cs','src\RetryBridge.cs','src\Hotkeys.cs')
& $csc /nologo /out:build\Artwork.exe src\Artwork.cs
if ($LASTEXITCODE) {throw 'Icon build failed'}
& .\build\Artwork.exe
if ($LASTEXITCODE) {throw 'Icon generation failed'}
$icons = 'blue','busy','warn','off' | ForEach-Object {"/resource:build\$_.ico,$_.ico"}
& $csc /target:winexe "/out:$out\SteamBlue.exe" @common @icons /win32icon:build\blue.ico src\Tray.cs
if ($LASTEXITCODE) {throw 'Build failed'}

if ($Test) {
    foreach($testName in @('Checks','KeysChecks')) {
        & $csc /target:exe "/out:build\$testName.exe" /r:System.Web.dll @common "tests\$testName.cs"
        if ($LASTEXITCODE) {throw "$testName build failed"}
        & ".\build\$testName.exe"
        if ($LASTEXITCODE) {throw "$testName failed"}
    }
}

# Only these files go into the ZIP. Never collect the working directory or user profiles.
$files = $assets + @('SteamBlue.exe','WebView2-LICENSE.txt') + @($libs | ForEach-Object { [IO.Path]::GetFileName($_) })
$bundle = Join-Path $PSScriptRoot 'dist\SteamBlue-Windows-x64.zip'
$stream = [IO.File]::Open($bundle,[IO.FileMode]::Create)
try {
    $zip = New-Object IO.Compression.ZipArchive($stream,[IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in $files) {
            $full = Join-Path (Join-Path $PSScriptRoot $out) $name
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$full,"SteamBlue/$name") | Out-Null
        }
    } finally { $zip.Dispose() }
} finally { $stream.Dispose() }
$sha = (Get-FileHash -LiteralPath $bundle).Hash.ToLowerInvariant()
"$sha  SteamBlue-Windows-x64.zip" | Set-Content -Encoding ascii "$bundle.sha256"
Write-Output "Built $bundle"
