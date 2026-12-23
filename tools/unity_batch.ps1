# Runs one of the Unity project's batch tools (recording training data, testing the trained model) with the
# editor closed, and watches the machine's memory while it runs: if free memory falls under the floor, the
# run is stopped (exit code 99) rather than left to take the whole machine down with it.
#
#   tools\unity_batch.ps1 -Method OctoDrive.EditorTools.DataRecorder.Record -Log rec.log -UnityArgs "-seeds","201,202","-minutes","3"
param(
    [Parameter(Mandatory = $true)][string]$Method,
    [Parameter(Mandatory = $true)][string]$Log,
    [int]$FloorMB = 900,
    [int]$TimeoutMin = 90,
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.6.12f1\Editor\Unity.exe",
    [string[]]$UnityArgs = @()
)
if (Get-Process Unity -ErrorAction SilentlyContinue) { "Unity is open: close it first"; exit 98 }
$project = Join-Path (Split-Path $PSScriptRoot -Parent) "unity"
$all = @("-batchmode", "-quit", "-projectPath", $project, "-executeMethod", $Method, "-logFile", $Log) + $UnityArgs
$p = Start-Process $Unity -ArgumentList $all -PassThru -WindowStyle Hidden
$until = (Get-Date).AddMinutes($TimeoutMin)
while (-not $p.HasExited) {
    Start-Sleep -Seconds 5
    # (What is free now and what the page file can still grow by, to its 16 GB here.)
    $o = Get-CimInstance Win32_OperatingSystem
    $free = [int](($o.TotalVisibleMemorySize + 16384 * 1024 - ($o.TotalVirtualMemorySize - $o.FreeVirtualMemory)) / 1024)
    if ($free -lt $FloorMB -or (Get-Date) -gt $until) {
        "stopping Unity: free memory $free MB (floor $FloorMB), or out of time"
        & taskkill /PID $p.Id /T /F | Out-Null
        exit 99
    }
}
"exit $($p.ExitCode)"
exit $p.ExitCode
