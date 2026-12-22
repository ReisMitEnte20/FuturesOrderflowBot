$root=Join-Path $env:APPDATA 'FOB\pulse-guard'
while($true){
 Clear-Host
 Write-Host 'PULSE R5 GUARD 125 | ATAS SIM | Strg+C beendet nur die Anzeige'
 $files=@(Get-ChildItem $root -Filter 'run-*.json' -ErrorAction SilentlyContinue | Sort-Object LastWriteTimeUtc -Descending)
 $active=0
 foreach($file in $files){
  try{$s=Get-Content $file.FullName -Raw -Encoding UTF8 | ConvertFrom-Json -ErrorAction Stop}catch{continue}
  if(([DateTimeOffset]::UtcNow-[DateTimeOffset]::Parse($s.utc)).TotalSeconds -gt 5){continue}
  $active++
  Write-Host $file.BaseName
  if($s.armed -and $s.started -and !$s.blocker){Write-Host 'SCHARF (nur Sim) - Setup und Risiko separat' -ForegroundColor Green}
  else {Write-Host 'KEINE BESTÄTIGTE FREIGABE' -ForegroundColor Yellow}
  $s | Format-List
 }
 if(!$active){Write-Host 'Kein aktueller Status. ATAS und Orders direkt prüfen!' -ForegroundColor Yellow}
 Start-Sleep -Seconds 2
}
