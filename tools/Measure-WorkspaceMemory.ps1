param(
    [Parameter(Mandatory=$true)][int]$RootProcessId,
    [Parameter(Mandatory=$true)][string]$Phase,
    [int]$Seconds = 30,
    [int]$IntervalMs = 1000,
    [string]$Output = "workspace-memory.csv"
)
$ErrorActionPreference = "Stop"
if ($Seconds -lt 1 -or $IntervalMs -lt 100) { throw "Invalid sampling interval or duration" }
$root = Get-Process -Id $RootProcessId
$rootStart = $root.StartTime
$clock = [Diagnostics.Stopwatch]::StartNew()
while ($clock.Elapsed.TotalSeconds -lt $Seconds) {
    $root = Get-Process -Id $RootProcessId -ErrorAction SilentlyContinue
    if (!$root -or $root.StartTime -ne $rootStart) { break }
    $processes = @(Get-CimInstance Win32_Process)
    $ids = [System.Collections.Generic.HashSet[int]]::new()
    [void]$ids.Add($RootProcessId)
    do {
        $added = $false
        foreach ($p in $processes) {
            if ($ids.Contains([int]$p.ParentProcessId) -and $ids.Add([int]$p.ProcessId)) { $added = $true }
        }
    } while ($added)
    $rows = @(foreach ($id in $ids) {
        $p = Get-Process -Id $id -ErrorAction SilentlyContinue
        if ($p) {
            [pscustomobject]@{
                TimestampUtc = [DateTime]::UtcNow.ToString("o")
                ElapsedMs = $clock.ElapsedMilliseconds
                Phase = $Phase
                RootProcessId = $RootProcessId
                ProcessId = $id
                Name = $p.ProcessName
                WorkingSetBytes = $p.WorkingSet64
                PrivateBytes = $p.PrivateMemorySize64
            }
        }
    })
    $rows | Export-Csv -Path $Output -NoTypeInformation -Append
    Start-Sleep -Milliseconds $IntervalMs
}
Write-Host "Samples saved to $Output"
