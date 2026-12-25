param([string]$Player = "$PSScriptRoot\..\Builds\Windows-x64\CrownMarch.exe")

$ErrorActionPreference = "Stop"
$log = Join-Path (Split-Path $PSScriptRoot) "Builds\Benchmark.log"
$process = Start-Process -FilePath $Player -ArgumentList "-kingdomBenchmark -logFile `"$log`"" -PassThru -WindowStyle Hidden
$peak = 0
while (-not $process.WaitForExit(500)) {
    $process.Refresh()
    $peak = [Math]::Max([long]$peak, $process.WorkingSet64)
    if ((Test-Path -LiteralPath $log) -and (Select-String -LiteralPath $log -Pattern 'Exception:|Error:' -Quiet)) {
        throw "Benchmark failed. See $log"
    }
    if (((Get-Date) - $process.StartTime).TotalSeconds -gt 180) { throw "Benchmark timed out. See $log" }
}
if ($process.ExitCode -ne 0 -or !(Select-String -LiteralPath $log -Pattern '^Benchmark complete' -Quiet)) {
    throw "Benchmark did not finish. See $log"
}
Add-Content -LiteralPath $log -Value ("Peak working set at 500 ms intervals: {0:F1} MiB" -f ($peak/1MB))
Get-Content -LiteralPath $log | Select-String '^(Benchmark|Contact|Wave |Sample:|Restart |Match |Peak working set)'
