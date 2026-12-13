# Baut den ATAS-Demo-Adapter „FOB · NY-POC + Eröffnungs-Pullback · DEMO“ (ChartStrategy, B/R0).
#   powershell -ExecutionPolicy Bypass -File research\atas-demo-strategy\build.ps1
# Voraussetzungen (NICHT im Repo, nicht im öffentlichen Standard-Build): installierte ATAS-Plattform (Bibliotheken unter $AtasDir),
# .NET-10-Laufzeit (Microsoft.NETCore.App + WindowsDesktop 10.*), ein .NET-SDK (Roslyn csc). Der Kern (src/TradingBot.AtasDemo, net8) wird
# OHNE privates Modul gebaut (-p:FobNoPrivate=true). Ergebnis: out\FobBr0DemoStrategy.dll + out\FOB-Demo-lib\*.dll. Kopiert NICHTS nach ATAS.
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
if (-not (Test-Path (Join-Path $AtasDir 'ATAS.Strategies.dll'))) { throw "ATAS nicht gefunden: $AtasDir (Parameter -AtasDir)" }
$core = Latest (Join-Path $DotnetRoot 'shared\Microsoft.NETCore.App') '10.*'
$desktop = Latest (Join-Path $DotnetRoot 'shared\Microsoft.WindowsDesktop.App') '10.*'
$sdk = Latest (Join-Path $DotnetRoot 'sdk') '*'
$csc = Join-Path $sdk 'Roslyn\bincore\csc.dll'
if (-not (Test-Path $csc)) { throw "csc.dll nicht gefunden: $csc" }

# 1) Kern (net8, ohne privates Modul) in den Lib-Ordner
$lib = Join-Path $OutDir 'FOB-Demo-lib'
if (Test-Path $lib) { Remove-Item -Recurse -Force $lib }
New-Item -ItemType Directory -Force -Path $lib | Out-Null
& (Join-Path $DotnetRoot 'dotnet.exe') build (Join-Path $repo 'src\TradingBot.AtasDemo\TradingBot.AtasDemo.csproj') -c Release -p:FobNoPrivate=true -o $lib -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "Kern-Build fehlgeschlagen ($LASTEXITCODE)" }
Get-ChildItem $lib -Include *.pdb, *.deps.json -Recurse | Remove-Item -Force

# 1b) Konfiguration (keine Tickgrößen/Sessionzeiten im Code): lokale Datei vor Beispiel
$cfgOut = Join-Path $lib 'config'
New-Item -ItemType Directory -Force -Path $cfgOut | Out-Null
function Pick([string]$dir, [string]$name) {
    foreach ($n in @("$name.local.json", "$name.example.json", "$name.json")) { $p = Join-Path $dir $n; if (Test-Path $p) { return $p } }
    throw "Konfiguration fehlt: $dir\$name(.local|.example).json"
}
$instSrc = Pick (Join-Path $repo 'config\instruments') 'mnq'
$sessSrc = Pick (Join-Path $repo 'config\sessions') 'london-newyork'
Copy-Item $instSrc (Join-Path $cfgOut 'instrument.json') -Force
Copy-Item $sessSrc (Join-Path $cfgOut 'sessions.json') -Force
# CME-Rollkalender: dieselbe Datei nutzen Recorder (eingebettet), Backend und Startskript.
Copy-Item (Join-Path $repo 'config\calendars\cme-equity-rolls.json') (Join-Path $cfgOut 'rolls.json') -Force
Write-Host "Konfiguration: $(Split-Path $instSrc -Leaf), $(Split-Path $sessSrc -Leaf)"

# 2) Version stempeln (Adapter-Version + Git-Stand)
$sha = (& git -C $repo rev-parse --short HEAD 2>$null); if (-not $sha) { $sha = 'unbekannt' }
$dirty = (& git -C $repo status --porcelain 2>$null); if ($dirty) { $sha = "$sha-geaendert" }
$ver = (Select-String -Path (Join-Path $PSScriptRoot 'FobBr0DemoStrategy.cs') -Pattern 'AdapterVersion = "([^"]+)"').Matches[0].Groups[1].Value
$gen = Join-Path $OutDir 'Version.g.cs'
Set-Content -Path $gen -Encoding UTF8 -Value @"
[assembly: System.Reflection.AssemblyVersion("$ver.0")]
[assembly: System.Reflection.AssemblyInformationalVersion("$ver+$sha")]
[assembly: System.Reflection.AssemblyTitle("FOB · NY-POC + Eröffnungs-Pullback · DEMO")]
"@

# 3) Adapter gegen .NET 10 + ATAS + Kern
$refs = @()
foreach ($f in (Get-ChildItem $core, $desktop -Filter *.dll)) {
    try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName); $refs += $f.FullName } catch { }
}
foreach ($f in (Get-ChildItem $AtasDir -Filter *.dll | Where-Object { $_.Name -match '^(ATAS|OFT|Utils)\.' })) {
    try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName); $refs += $f.FullName } catch { }
}
$refs += (Get-ChildItem $lib -Filter 'TradingBot.*.dll').FullName
$out = Join-Path $OutDir 'FobBr0DemoStrategy.dll'
$rsp = Join-Path $OutDir 'build.rsp'
$lines = @('-nologo', '-target:library', '-deterministic', '-optimize+', '-nullable:enable', '-langversion:latest', '-nowarn:CS1701,CS1702,CS8632', "-out:`"$out`"") +
         ($refs | ForEach-Object { "-r:`"$_`"" }) + @("`"$(Join-Path $PSScriptRoot 'FobBr0DemoStrategy.cs')`"", "`"$gen`"")
Set-Content -Path $rsp -Value $lines -Encoding ASCII
& (Join-Path $DotnetRoot 'dotnet.exe') $csc "@$rsp"
if ($LASTEXITCODE -ne 0) { throw "Adapter-Build fehlgeschlagen ($LASTEXITCODE)" }

$manifest = [ordered]@{
    name = 'FOB · NY-POC + Eröffnungs-Pullback · DEMO'; adapterVersion = $ver; git = $sha; builtUtc = (Get-Date).ToUniversalTime().ToString('o')
    atasVersion = (Get-Item (Join-Path $AtasDir 'OFT.Platform.exe') -ErrorAction SilentlyContinue).VersionInfo.ProductVersion
    files = @(@{ path = 'FobBr0DemoStrategy.dll'; sha256 = (Get-FileHash $out -Algorithm SHA256).Hash }) +
            @(Get-ChildItem $lib -Filter *.dll | ForEach-Object { @{ path = "FOB-Demo-lib\$($_.Name)"; sha256 = (Get-FileHash $_.FullName -Algorithm SHA256).Hash } })
}
$manifest | ConvertTo-Json -Depth 4 | Set-Content -Path (Join-Path $OutDir 'manifest.json') -Encoding UTF8
Write-Host "OK: $out  (Version $ver+$sha)"
Write-Host "Installieren: powershell -ExecutionPolicy Bypass -File `"$(Join-Path $PSScriptRoot 'install.ps1')`""
