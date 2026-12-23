# The whole learning loop, unattended, with Unity closed:
#   1. record the autopilot driving (pictures + what it did)            -> data\unity\<time>\
#   2. train the model on them                                          -> train\out-unity\driver_unity.bytes
#   3. let the model drive traffic and routes it never saw, count the takeovers -> train\out-unity\gen1.txt
#      and the same drive with no model at all (wheel straight, no pedal): the number to beat -> baseline.txt
#   4. record the model driving, with what the autopilot would have done there (its mistakes to learn from)
#   5. train again on everything, and test again on the same cities     -> train\out-unity\gen2.txt
#   6. the driving exam: the autopilot, no model at all, the model with its safety driver, the model alone
#                                         -> train\out-unity\exam-autopilot.txt, exam-none.txt, exam-model.txt, exam-alone.txt
#   and all of it on one page                                           -> train\out-unity\report.html
# Unity takes about 9 GB of memory here; each Unity step waits until that much is free (other work on the
# machine comes first) and is stopped if memory runs low while it runs.
#
#   tools\learn_loop.ps1                 everything
#   tools\learn_loop.ps1 -From 2         from the training on (the recording is already there)
param(
    [int]$From = 1,
    [int]$To = 6,
    [string]$RecordSeeds = ((203..218) -join ","),
    [string]$TestSeeds = "301,302,303,304,305,306,307,308",
    [string]$LearnSeeds = "401,402,403,404,405,406,407,408,409",
    [double]$Minutes = 3,
    [double]$TestMinutes = 3,
    [double]$NeedGB = 10.5,
    [double]$WaitHours = 6
)
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root "train\out-unity"
$data = Join-Path $root "data\unity"
$logs = Join-Path $out "logs"
New-Item -ItemType Directory -Force $logs | Out-Null
function Say($t) { $line = "$(Get-Date -Format HH:mm:ss)  $t"; Write-Host $line; Add-Content (Join-Path $out "loop.log") $line -Encoding utf8 }
# Memory still to be had: what is free now, and what the page file can still grow by (Windows grows it as
# needed, to 16 GB here; the "free" figure alone leaves that out).
function FreeGB {
    $o = Get-CimInstance Win32_OperatingSystem
    $most = $o.TotalVisibleMemorySize + 16384 * 1024
    [math]::Round(($most - ($o.TotalVirtualMemorySize - $o.FreeVirtualMemory)) / 1MB, 1)
}

function WaitForRoom {
    $until = (Get-Date).AddHours($WaitHours); $told = $false
    while ($true) {
        # (Room for Unity: enough free now, and Unity itself not open.)
        if ((FreeGB) -ge $NeedGB -and -not (Get-Process Unity -ErrorAction SilentlyContinue)) {
            Start-Sleep -Seconds 20
            if ((FreeGB) -ge $NeedGB) { return $true }
        }
        if (-not $told) { Say "waiting for $NeedGB GB of free memory (now $(FreeGB))"; $told = $true }
        if ((Get-Date) -gt $until) { Say "gave up waiting for memory"; return $false }
        Start-Sleep -Seconds 60
    }
}

function UnityStep($name, $method, $unityArgs) {
    for ($try = 1; $try -le 3; $try++) {
        if (-not (WaitForRoom)) { return $false }
        Say "$name (try $try)"
        $log = Join-Path $logs "$name-$try.log"
        & (Join-Path $PSScriptRoot "unity_batch.ps1") -Method $method -Log $log -TimeoutMin 100 -UnityArgs $unityArgs | ForEach-Object { Say "  $_" }
        if ($LASTEXITCODE -eq 0) { return $true }
        Say "$name failed (exit $LASTEXITCODE)"
    }
    return $false
}

function Train($name) {
    Say "training ($name)"
    $env:OCTODRIVE_DATA = ""; $env:OCTODRIVE_OUT = $out
    & python (Join-Path $root "train\train_unity.py") 2>&1 | Where-Object { $_ -match "pictures,|train \d|epoch|Best|Wrote|Error|error" } | ForEach-Object { Say "  $_" }
    if ($LASTEXITCODE -ne 0) { Say "training failed"; return $false }
    $res = Join-Path $root "unity\Assets\OctoDrive\Resources"
    New-Item -ItemType Directory -Force $res | Out-Null
    Copy-Item (Join-Path $out "driver_unity.bytes") (Join-Path $res "driver_unity.bytes") -Force
    Copy-Item (Join-Path $out "driver_unity.bytes") (Join-Path $out "driver_unity-$name.bytes") -Force
    return $true
}

function Test($name, $more = @()) {
    $report = Join-Path $out "$name.txt"
    $ok = UnityStep "test-$name" "OctoDrive.EditorTools.ModelEval.Run" (@("-seeds", $TestSeeds, "-minutes", "$TestMinutes", "-report", $report) + $more)
    if ($ok -and (Test-Path $report)) { Get-Content $report | ForEach-Object { Say "  $_" } }
    return $ok
}

Say "learning loop, steps $From to $To"
if ($From -le 1 -and $To -ge 1) { if (-not (UnityStep "record" "OctoDrive.EditorTools.DataRecorder.Record" @("-seeds", $RecordSeeds, "-minutes", "$Minutes", "-out", $data))) { exit 1 } }
if ($From -le 2 -and $To -ge 2) { if (-not (Train "gen1")) { exit 2 } }
if ($From -le 3 -and $To -ge 3) { if (-not (Test "gen1")) { exit 3 }; if (-not (Test "baseline" @("-baseline", "1"))) { exit 3 } }
if ($From -le 4 -and $To -ge 4) { if (-not (UnityStep "learn" "OctoDrive.EditorTools.ModelEval.Run" @("-seeds", $LearnSeeds, "-minutes", "$TestMinutes", "-record", $data, "-report", (Join-Path $out "learn.txt")))) { exit 4 } }
if ($From -le 5 -and $To -ge 5) { if (-not (Train "gen2")) { exit 5 }; if (-not (Test "gen2")) { exit 6 } }
if ($From -le 6 -and $To -ge 6) {
    # (none: no model at all with the safety driver, what the exam gives for nothing.)
    foreach ($who in "autopilot", "none", "model", "alone") {
        $report = Join-Path $out "exam-$who.txt"
        $forms = if ($who -eq "model" -or $who -eq "alone") { "2" } else { "1" }
        $ok = UnityStep "exam-$who" "OctoDrive.EditorTools.ModelEval.Exam" @("-driver", $who, "-forms", $forms, "-report", $report)
        if ($ok -and (Test-Path $report)) { Get-Content $report | ForEach-Object { Say "  $_" } }
        if (-not $ok) { exit 7 }
    }
}
# The results on one page (train\out-unity\report.html).
& python (Join-Path $PSScriptRoot "learn_report.py") $out | ForEach-Object { Say "  $_" }
Say "done"
