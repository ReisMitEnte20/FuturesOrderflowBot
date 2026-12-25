param(
    [string]$AtasDir = 'C:\Program Files (x86)\ATAS Platform',
    [string]$DotnetRoot = 'C:\Program Files\dotnet',
    [string]$OutDir = (Join-Path $PSScriptRoot 'out'),
    [switch]$BuildOnly   # 1.1.0: nur bauen, Kernprüfung und Byte-Ladeprüfung – nichts installieren
)
$ErrorActionPreference = 'Stop'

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

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$dotnet = Join-Path $DotnetRoot 'dotnet.exe'
Push-Location $PSScriptRoot
try {
Write-Host "Compiler: $sdk | Laufzeit: $core | Desktop: $desktop"
if ([int]((Split-Path $sdk -Leaf).Split('.')[0]) -lt 8) { throw 'SDK 8 oder neuer erforderlich.' }
$refs = @()
foreach ($f in (Get-ChildItem $core, $desktop -Filter *.dll)) {
    try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName); $refs += $f.FullName } catch { }
}
foreach ($f in (Get-ChildItem $AtasDir -Filter *.dll | Where-Object { $_.Name -match '^(ATAS|OFT|Utils)\.' })) {
    try { [void][Reflection.AssemblyName]::GetAssemblyName($f.FullName); $refs += $f.FullName } catch { }
}

function Compile([string]$name,[string]$kind,[string[]]$files) {
 $dest = Join-Path $OutDir $name
 $argsFile = "$dest.rsp"
 $lines = @('-nologo', "-target:$kind", '-deterministic', '-optimize+', '-nullable:enable', '-langversion:latest', '-nowarn:CS1701,CS1702', ('-out:"'+$dest+'"'))
 $lines += $refs | ForEach-Object { '-r:"'+$_+'"' }
 $lines += '-resource:rolls.json,rolls.json'
 $lines += $files | ForEach-Object { '"'+$_+'"' }
 Set-Content -Path $argsFile -Value $lines -Encoding UTF8
 & $dotnet $csc "@$argsFile"
 if ($LASTEXITCODE -ne 0) {throw "Compilerfehler $name"}
}
# Keine MSBuild-Zielprüfung: lokaler Roslyn-Compiler mit denselben Laufzeitbibliotheken wie der Adapter.
$testFiles = @((Get-ChildItem .\Core -Filter '*.cs').FullName) + @('Tests\Program.cs')
Compile 'GuardTests.dll' 'exe' $testFiles
'{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}' | Set-Content (Join-Path $OutDir 'GuardTests.runtimeconfig.json') -Encoding ASCII
& $dotnet (Join-Path $OutDir 'GuardTests.dll')
if ($LASTEXITCODE -ne 0) {throw 'Kernprüfung fehlgeschlagen. Keine Installation.'}
$sources = (Get-ChildItem .\Adapter, .\Core -Filter '*.cs').FullName
Compile 'FobPulseGuard.dll' 'library' $sources
Compile 'Check.dll' 'exe' @('Check.cs')
'{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.WindowsDesktop.App","version":"10.0.0"}}}' | Set-Content (Join-Path $OutDir 'Check.runtimeconfig.json') -Encoding ASCII
$dll=Join-Path $OutDir 'FobPulseGuard.dll'
& $dotnet (Join-Path $OutDir 'Check.dll') $AtasDir $dll
if($LASTEXITCODE -ne 0){throw 'Ladeprüfung fehlgeschlagen. Keine Installation.'}
Write-Host ("Gebaut: $dll  SHA256 " + (Get-FileHash $dll).Hash)
if ($BuildOnly) { Write-Host 'Nur gebaut und geprüft (-BuildOnly). Nichts installiert.' -ForegroundColor Yellow; return }
# 1.1.0: nie während PULSE scharf ist oder eine Position verwaltet (frischer Status <= 10 s)
$st = Join-Path $env:APPDATA 'FOB\pulse-guard\status.json'
if (Test-Path $st) {
  try { $fs=[IO.File]::Open($st,'Open','Read','ReadWrite,Delete'); $sr=New-Object IO.StreamReader($fs); $s=$sr.ReadToEnd() | ConvertFrom-Json; $sr.Close() } catch { $s=$null }
  if ($s -and ([DateTimeOffset]::UtcNow - [DateTimeOffset]::Parse($s.utc)).TotalSeconds -le 10 -and ($s.armed -or ($s.phase -and $s.phase -ne 'Flat'))) {
    throw 'PULSE ist in ATAS scharf oder verwaltet eine Position/Order. Erst flach und „Neue Einstiege stoppen“, dann installieren.'
  }
}
if (Get-Process -Name 'OFT.Platform' -ErrorAction SilentlyContinue) {
  Write-Host 'Hinweis: ATAS läuft. Die neue DLL wird erst nach „Strategien neu laden“ (Symbol in der Statusleiste) oder einem ATAS-Neustart aktiv.' -ForegroundColor Yellow
  Write-Host '         Neu laden nur, wenn B/R0 und PULSE flach sind und keine Orders offen sind.' -ForegroundColor Yellow
}
$folder = Join-Path $env:APPDATA 'ATAS\Strategies'
New-Item -ItemType Directory -Force -Path $folder | Out-Null
$target = Join-Path $folder 'FobPulseGuard.dll'
$tmp=$target+'.new'
Copy-Item $dll $tmp -Force
if ((Get-FileHash $tmp).Hash -ne (Get-FileHash $dll).Hash){throw 'Kopierfehler'}
if(Test-Path $target){
 $save=Join-Path $env:APPDATA ('FOB\pulse-backup\'+(Get-Date -Format 'yyyyMMdd-HHmmss'))
 New-Item -ItemType Directory -Path $save | Out-Null
 [IO.File]::Replace($tmp,$target,(Join-Path $save 'FobPulseGuard.dll'))
}else{[IO.File]::Move($tmp,$target)}
Write-Host "Installiert: $target" -ForegroundColor Green
Write-Host "ATAS neu laden, PULSE im M1-Chart hinzufügen. Start immer AUS."
} finally { Pop-Location }

