# Baut den ATAS-Indikator „FOB Tick-Recorder (nur lesend)“. Der Kern src/TradingBot.TickStore wird als Quelltext mit eingebaut
# (eine DLL, keine Zusatzbibliothek). Gegen .NET-10-Laufzeit + installierte ATAS-Bibliotheken (nicht im Repo). Kopiert NICHTS nach ATAS.
#   powershell -ExecutionPolicy Bypass -File research\atas-tick-recorder\build.ps1
param(
    [string]$AtasDir = 'C:\Program Files (x86)\ATAS Platform',
    [string]$DotnetRoot = 'C:\Program Files\dotnet',
    [string]$OutDir = (Join-Path $PSScriptRoot 'out')
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
function Latest([string]$dir, [string]$pattern) {
    $d = Get-ChildItem -Path $dir -Directory -Filter $pattern -ErrorAction SilentlyContinue |
        Sort-Object { [version]($_.Name -replace '-.*$', '') } | Select-Object -Last 1
    if (-not $d) { throw "Nicht gefunden: $dir\$pattern" }
    $d.FullName
}
$core = Latest (Join-Path $DotnetRoot 'shared\Microsoft.NETCore.App') '10.*'
$sdk = Latest (Join-Path $DotnetRoot 'sdk') '*'
$csc = Join-Path $sdk 'Roslyn\bincore\csc.dll'
if (-not (Test-Path $csc)) { throw "csc.dll nicht gefunden: $csc" }
$atas = 'ATAS.Indicators', 'ATAS.DataFeedsCore', 'ATAS.Types', 'OFT.Core', 'OFT.Attributes', 'Utils.Common' | ForEach-Object { Join-Path $AtasDir "$_.dll" }
foreach ($a in $atas) { if (-not (Test-Path $a)) { throw "ATAS-Bibliothek fehlt: $a" } }
$refs = @()
foreach ($f in (Get-ChildItem $core -Filter *.dll)) { try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName); $refs += $f.FullName } catch { } }
$refs += $atas
New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$sha = (& git -C $repo rev-parse --short HEAD 2>$null); if (-not $sha) { $sha = 'unbekannt' }
if (& git -C $repo status --porcelain 2>$null) { $sha = "$sha-geaendert" }
$ver = (Select-String -Path (Join-Path $PSScriptRoot 'FobTickRecorder.cs') -Pattern 'RecorderVersion = "([^"]+)"').Matches[0].Groups[1].Value
$gen = Join-Path $OutDir 'Version.g.cs'
Set-Content -Path $gen -Encoding UTF8 -Value @"
[assembly: System.Reflection.AssemblyVersion("$ver.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$ver+$sha")]
[assembly: System.Reflection.AssemblyTitle("FOB Tick-Recorder (nur lesend)")]
"@
$src = @((Join-Path $PSScriptRoot 'FobTickRecorder.cs'), (Join-Path $PSScriptRoot 'GlobalUsings.cs'), $gen) + (Get-ChildItem (Join-Path $repo 'src\TradingBot.TickStore') -Filter *.cs).FullName
$out = Join-Path $OutDir 'FobTickRecorder.dll'
$rsp = Join-Path $OutDir 'build.rsp'
# CME-Rollkalender eingebettet: exakt die Datei, die Adapter, Backend und Startskript lesen.
$rolls = Join-Path $repo 'config\calendars\cme-equity-rolls.json'
if (-not (Test-Path $rolls)) { throw "Rollkalender fehlt: $rolls" }
$lines = @('-nologo', '-target:library', '-deterministic', '-optimize+', '-nullable:enable', '-langversion:latest', '-nowarn:CS1701,CS1702,CS8632', "-out:`"$out`"", "-resource:`"$rolls`",cme-equity-rolls.json") +
         ($refs | ForEach-Object { "-r:`"$_`"" }) + ($src | ForEach-Object { "`"$_`"" })
Set-Content -Path $rsp -Value $lines -Encoding ASCII
& (Join-Path $DotnetRoot 'dotnet.exe') $csc "@$rsp"
if ($LASTEXITCODE -ne 0) { throw "Build fehlgeschlagen ($LASTEXITCODE)" }
Write-Host "OK: $out  (Version $ver+$sha, SHA-256 $((Get-FileHash $out -Algorithm SHA256).Hash))"
Write-Host "Installieren (ATAS vorher schließen): Copy-Item `"$out`" `"$env:APPDATA\ATAS\Indicators\`""
