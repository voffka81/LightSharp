param(
    [Parameter(Mandatory=$true)][string]$LightSharpExe,
    [Parameter(Mandatory=$true)][string]$VSCodeExe,
    [Parameter(Mandatory=$true)][string]$Workspace,
    [int]$Runs = 5,
    [int]$WarmupSeconds = 30,
    [int]$SampleSeconds = 60,
    [string]$OutputDirectory = 'benchmark-results'
)
$ErrorActionPreference = 'Stop'
if ($Runs -lt 1 -or $SampleSeconds -lt 2 -or $WarmupSeconds -lt 0) { throw 'Invalid timing parameters' }
$LightSharpExe = (Resolve-Path $LightSharpExe).Path
$VSCodeExe = (Resolve-Path $VSCodeExe).Path
$Workspace = (Resolve-Path $Workspace).Path
if (Get-Process Code,LightSharp -ErrorAction SilentlyContinue) { throw 'Close both editors before benchmarking.' }
New-Item -ItemType Directory -Force $OutputDirectory | Out-Null
$OutputDirectory = (Resolve-Path $OutputDirectory).Path
function Get-Tree([int]$RootId) {
    $all = @(Get-CimInstance Win32_Process)
    $ids = [System.Collections.Generic.HashSet[int]]::new()
    [void]$ids.Add($RootId)
    do {
        $count = $ids.Count
        foreach ($p in $all) {
            if ($ids.Contains([int]$p.ParentProcessId)) { [void]$ids.Add([int]$p.ProcessId) }
        }
    } while ($ids.Count -ne $count)
    @(Get-Process -Id @($ids) -ErrorAction SilentlyContinue)
}
function Measure-Editor($Name,$Exe,$Iteration) {
    $processName = [IO.Path]::GetFileNameWithoutExtension($Exe)
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $p = Start-Process -FilePath $Exe -PassThru
    try {
        $window = $null
        do {
            Start-Sleep -Milliseconds 100
            $window = Get-Process -Name $processName -ErrorAction SilentlyContinue |
                Where-Object { $_.MainWindowHandle -ne 0 } |
                Select-Object -First 1
        } until ($null -ne $window -or $watch.Elapsed.TotalSeconds -ge 60)
        if ($null -eq $window) { throw "$Name window timeout (launcher may have exited)" }
        $startup = $watch.Elapsed.TotalMilliseconds
        Write-Host "Open the same workspace in ${Name}: $Workspace"
        Read-Host 'Wait until language services are ready, then press Enter' | Out-Null
        Start-Sleep -Seconds $WarmupSeconds
        $samples = @()
        $previous = @{}
        $clock = [Diagnostics.Stopwatch]::StartNew()
        $last = 0.0
        while ($clock.Elapsed.TotalSeconds -lt $SampleSeconds) {
            $roots = @(Get-Process -Name $processName -ErrorAction SilentlyContinue)
            $tree = @(foreach ($root in $roots) { Get-Tree $root.Id })
            $tree = @($tree | Sort-Object Id -Unique)
            if (-not $tree.Count) { throw 'Editor process tree disappeared' }
            $now = $clock.Elapsed.TotalSeconds
            $delta = 0.0
            $current = @{}
            foreach ($proc in $tree) {
                try {
                    $key = "$($proc.Id):$($proc.StartTime.Ticks)"
                    $current[$key] = [double]$proc.CPU
                    if ($previous.ContainsKey($key)) { $delta += [Math]::Max(0, $current[$key] - $previous[$key]) }
                } catch { }
            }
            $cpu = if ($samples.Count -gt 0 -and $now -gt $last) { 100 * $delta / ($now - $last) / [Environment]::ProcessorCount } else { $null }
            $samples += [pscustomobject]@{
                PrivateMB = ($tree | Measure-Object PrivateMemorySize64 -Sum).Sum / 1MB
                WorkingSetMB = ($tree | Measure-Object WorkingSet64 -Sum).Sum / 1MB
                CpuPercent = $cpu
                Processes = $tree.Count
            }
            $previous = $current
            $last = $now
            Start-Sleep -Seconds 1
        }
        [pscustomobject]@{
            Editor = $Name; Run = $Iteration; WindowMs = [Math]::Round($startup)
            PrivateMB = [Math]::Round(($samples | Measure-Object PrivateMB -Average).Average,2)
            WorkingSetMB = [Math]::Round(($samples | Measure-Object WorkingSetMB -Average).Average,2)
            CpuPercent = [Math]::Round(($samples | Where-Object {$null -ne $_.CpuPercent} | Measure-Object CpuPercent -Average).Average,3)
            ProcessCount = ($samples | Measure-Object Processes -Maximum).Maximum
        }
    } finally {
        Write-Host "Close $Name normally (save any work first)."
        Read-Host 'Press Enter after closing the editor' | Out-Null
        $shutdown = [Diagnostics.Stopwatch]::StartNew()
        while ((Get-Process Code,LightSharp -ErrorAction SilentlyContinue) -and $shutdown.Elapsed.TotalSeconds -lt 30) {
            Start-Sleep -Milliseconds 500
        }
        if (Get-Process Code,LightSharp -ErrorAction SilentlyContinue) { throw 'Editor still running; close all editor instances and retry.' }
    }
}
$rows = @()
function Median($Values) {
    $v = @($Values | Sort-Object)
    $m = [int][Math]::Floor($v.Count / 2)
    if ($v.Count % 2) { return $v[$m] }
    return ($v[$m-1]+$v[$m])/2
}
function Save-Results {
$rows | Export-Csv (Join-Path $OutputDirectory 'runs.csv') -NoTypeInformation
$summary = foreach ($g in ($rows | Group-Object Editor)) {
    [pscustomobject]@{
        Editor=$g.Name; Runs=$g.Count
        WindowMs=Median ($g.Group.WindowMs)
        PrivateMB=Median ($g.Group.PrivateMB)
        WorkingSetMB=Median ($g.Group.WorkingSetMB)
        CpuPercent=Median ($g.Group.CpuPercent)
    }
}
$metadata = [ordered]@{
    Date=(Get-Date -Format o)
    OS=(Get-CimInstance Win32_OperatingSystem).Caption
    CPU=@((Get-CimInstance Win32_Processor).Name)
    LogicalProcessors=[Environment]::ProcessorCount
    RAMBytes=(Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory
    LightSharpVersion=(Get-Item $LightSharpExe).VersionInfo.FileVersion
    VSCodeVersion=(Get-Item $VSCodeExe).VersionInfo.FileVersion
    Workspace=(Split-Path $Workspace -Leaf)
    WarmupSeconds=$WarmupSeconds; SampleSeconds=$SampleSeconds
}
@{Metadata=$metadata; Runs=$rows; Summary=@($summary)} | ConvertTo-Json -Depth 6 | Set-Content (Join-Path $OutputDirectory 'results.json') -Encoding UTF8
$report = @('# Editor benchmark', '', '| Editor | Runs | Window ms | Private MB | Working set MB | CPU % |','|---|---:|---:|---:|---:|---:|')
foreach ($s in $summary) { $report += "| $($s.Editor) | $($s.Runs) | $($s.WindowMs) | $($s.PrivateMB) | $($s.WorkingSetMB) | $($s.CpuPercent) |" }
$report += '', 'Window time is a first-window proxy, not language-service readiness. CPU is sampled process-tree CPU normalized by logical processor count.'
$report | Set-Content (Join-Path $OutputDirectory 'summary.md') -Encoding UTF8
$summary | Format-Table
}
for ($i=1; $i -le $Runs; $i++) {
    $order = if ($i % 2 -eq 1) { @('LightSharp','VSCode') } else { @('VSCode','LightSharp') }
    foreach ($editor in $order) {
        $exe = if ($editor -eq 'LightSharp') { $LightSharpExe } else { $VSCodeExe }
        $rows += Measure-Editor $editor $exe $i
        Save-Results
    }
}
