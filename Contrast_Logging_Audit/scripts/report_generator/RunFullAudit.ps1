$ErrorActionPreference = 'Stop'
$root = 'y:\Contrast\My project\Sperush_Contrast'
$audit = Join-Path $root 'Contrast_Logging_Audit'
$binDir = Join-Path $root 'Temp\Bin\Debug'
$toolBin = Join-Path $audit 'evidence\runtime\_bin'
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$netStd = 'C:\Program Files\Unity\Hub\Editor\2019.4.40f1\Editor\Data\MonoBleedingEdge\lib\mono\4.5\Facades\netstandard.dll'

New-Item -ItemType Directory -Force -Path $toolBin | Out-Null
foreach ($dll in (Get-ChildItem $binDir -Filter '*.dll')) {
  Copy-Item $dll.FullName -Destination $toolBin -Force
}
if (Test-Path $netStd) {
  Copy-Item $netStd -Destination $toolBin -Force
}

$obsExe = Join-Path $toolBin 'IndependentGameplayObserver.exe'
$harExe = Join-Path $toolBin 'ContrastAuditHarness.exe'
$parExe = Join-Path $toolBin 'AuditLogParser.exe'
$cmpExe = Join-Path $toolBin 'AuditLogComparator.exe'

Write-Host "[1/5] Compiling audit tools..."
& $csc /nologo /target:exe /out:$obsExe (Join-Path $audit 'scripts\gameplay_observer\IndependentGameplayObserver.cs')
if ($LASTEXITCODE -ne 0) { throw "Observer compile failed" }

$refs = @(
  "/r:$netStd",
  "/r:$binDir\TrackingLogSDK.Runtime.dll",
  "/r:$binDir\Assembly-CSharp.dll",
  "/r:$binDir\UnityEngine.CoreModule.dll",
  "/r:$binDir\UnityEngine.JSONSerializeModule.dll"
)
& $csc /nologo /target:exe /out:$harExe @refs (Join-Path $audit 'scripts\test_harness\ContrastAuditHarness.cs')
if ($LASTEXITCODE -ne 0) { throw "Harness compile failed" }

& $csc /nologo /target:exe /out:$parExe (Join-Path $audit 'scripts\log_parser\AuditLogParser.cs')
if ($LASTEXITCODE -ne 0) { throw "Parser compile failed" }

& $csc /nologo /target:exe /out:$cmpExe (Join-Path $audit 'scripts\log_comparator\AuditLogComparator.cs')
if ($LASTEXITCODE -ne 0) { throw "Comparator compile failed" }

Write-Host "[2/5] Running IndependentGameplayObserver..."
& $obsExe
if ($LASTEXITCODE -ne 0) { throw "Observer run failed" }

Write-Host "[3/5] Starting MockTelemetryServer & running ContrastAuditHarness..."
$srvScript = Join-Path $audit 'scripts\test_harness\MockTelemetryServer.ps1'
$srvProc = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile','-ExecutionPolicy','Bypass','-File',"`"$srvScript`"") -PassThru -WindowStyle Hidden
Start-Sleep -Seconds 1
try {
  $health = Invoke-RestMethod -Uri 'http://127.0.0.1:18924/health' -TimeoutSec 3
  if (-not $health.ok) { throw "Mock server unhealthy" }
  & $harExe
  if ($LASTEXITCODE -ne 0) { throw "Harness run failed" }
} finally {
  try { Invoke-RestMethod -Uri 'http://127.0.0.1:18924/control/shutdown' -Method Post -TimeoutSec 2 | Out-Null } catch {}
  if ($srvProc -and -not $srvProc.HasExited) { $srvProc.Kill() }
}

Write-Host "[4/5] Running AuditLogParser..."
& $parExe
if ($LASTEXITCODE -ne 0) { throw "Parser run failed" }

Write-Host "[5/5] Running AuditLogComparator..."
& $cmpExe
if ($LASTEXITCODE -ne 0) { throw "Comparator run failed" }

Write-Host "FULL_AUDIT_PIPELINE_COMPLETE"
