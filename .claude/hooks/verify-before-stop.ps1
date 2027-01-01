# Stop hook: when this session changed code (marked by mark-code-change.ps1), runs the build and the fast tests before the
# turn ends. Design: docs/harness/01-stop-gate-design.md; tests: tests/Test-VerifyBeforeStop.ps1.
#
# Contract: JSON on stdin. Exit 2 + a message on stderr blocks the end of the turn; exit 0 with {"systemMessage":"..."}
# on stdout ends it with a warning to the owner; exit 0 without output ends it silently.
# State in <Temp>\salesplatform-verify: <session_id>.dirty = code changed since the last check; <session_id>.checking = a check
# has started and has no result yet (it stays when the hook is killed, and then counts as .dirty); <session_id>.red = the
# last check was red, content = number of blocks in this turn.
# Fail-open: an error of this script only prints a warning, so it can never lock the work.
# Keep this file ASCII: Windows PowerShell 5.1 reads BOM-less files with the ANSI code page.

param([int] $TimeoutSeconds = 150)    # for build and tests together; below the hook timeout in settings.json

$ErrorActionPreference = 'Stop'
$maxBlocks = 3
$maxLines = 30
# locked file, locked file after retries, compiler output held by another process, no package source
$environmentCodes = 'MSB3021', 'MSB3027', 'CS2012', 'NU1301'
$checking = $null

function Exit-WithWarning([string] $Message) {
    [Console]::Out.WriteLine((@{ systemMessage = $Message } | ConvertTo-Json -Compress))
    exit 0
}

# The check has no result: the next turn has to check again. .dirty comes first, so that there is always a mark.
function Restore-Dirty {
    [IO.File]::WriteAllText($dirty, '')
    [IO.File]::Delete($checking)
}

# Runs cmd.exe in its own hidden console, without the pipes of this hook: MSBuild nodes and the compiler server outlive
# the build, and the hook would not close while they hold a pipe. Returns $null when the time is over.
function Invoke-Dotnet([string] $Arguments, [string] $Log) {
    $left = $TimeoutSeconds * 1000 - $watch.ElapsedMilliseconds
    if ($left -le 0) { return $null }
    # chcp: dotnet and the tests write with the code page of the console. The quotes around the test filter in $Arguments
    # keep its '&' away from cmd.
    $start = New-Object System.Diagnostics.ProcessStartInfo $env:ComSpec, "/d /s /c `"chcp 65001 >nul & dotnet $Arguments > `"$Log`" 2>&1`""
    $start.WorkingDirectory = $root
    $start.UseShellExecute = $true
    $start.WindowStyle = 'Hidden'
    $process = [System.Diagnostics.Process]::Start($start)
    if (-not $process.WaitForExit([int]$left)) {
        $kill = New-Object System.Diagnostics.ProcessStartInfo "$env:SystemRoot\System32\taskkill.exe", "/T /F /PID $($process.Id)"
        $kill.UseShellExecute = $true
        $kill.WindowStyle = 'Hidden'
        [void][System.Diagnostics.Process]::Start($kill).WaitForExit(5000)
        return $null
    }
    return $process.ExitCode
}

# A process that outlives the build may still hold the log, so it is opened shared and deleted only if possible.
function Read-Log([string] $Log) {
    $stream = New-Object System.IO.FileStream($Log, 'Open', 'Read', 'ReadWrite, Delete')
    try { $text = (New-Object System.IO.StreamReader($stream, (New-Object System.Text.UTF8Encoding($false)))).ReadToEnd() }
    finally { $stream.Dispose() }
    return @($text -split '\r?\n' | Where-Object { $_.Trim() })
}

# The names of the failed tests, each with as many lines of its message as fit.
function Get-TestFailures([string[]] $Lines) {
    $pattern = '^\s*Failed (.+) \[[^\]]+\]\s*$'
    $count = @($Lines -cmatch $pattern).Count
    if ($count -eq 0) { return }
    $perTest = [math]::Max(0, [math]::Floor($maxLines / $count) - 1)
    $room = 0
    foreach ($line in $Lines) {
        if ($line -cmatch $pattern) { $line.Trim(); $room = $perTest }
        elseif ($line -match '^\s*(Stack Trace:|Standard Output Messages:|Passed!|Failed!)') { $room = 0 }
        elseif ($room -gt 0 -and $line -notmatch '^\s*Error Message:\s*$') { "    $($line.Trim())"; $room-- }
    }
}

try {
    [Console]::OutputEncoding = New-Object System.Text.UTF8Encoding($false)
    $reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), (New-Object System.Text.UTF8Encoding($false)))
    $callInput = $reader.ReadToEnd() | ConvertFrom-Json
    if ($null -eq $callInput) { throw 'empty input' }

    # The id becomes a file name, so anything that could leave the state folder is refused.
    $session = [string]$callInput.session_id
    if ($session -notmatch '\A[A-Za-z0-9_-]+\z') { exit 0 }

    $state = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'salesplatform-verify')
    if (-not [IO.Directory]::Exists($state)) { exit 0 }
    $dirty = [IO.Path]::Combine($state, "$session.dirty")
    $red = [IO.Path]::Combine($state, "$session.red")
    $checking = [IO.Path]::Combine($state, "$session.checking")
    Get-ChildItem -LiteralPath $state -File | Where-Object { $_.LastWriteTimeUtc -lt [DateTime]::UtcNow.AddDays(-7) } |
        Remove-Item -Force -ErrorAction SilentlyContinue

    if (-not [IO.File]::Exists($dirty) -and -not [IO.File]::Exists($checking)) {
        if (-not [IO.File]::Exists($red)) { exit 0 }
        [IO.File]::Delete($red)
        Exit-WithWarning 'VERIFY RED: the last check was red, and no other check has run since.'
    }

    $blocks = 0
    if ($callInput.stop_hook_active -and [IO.File]::Exists($red)) { $blocks = [int][IO.File]::ReadAllText($red) }

    # Before the build, so that an edit during the check (a background subagent) creates a new .dirty, which stays.
    if ([IO.File]::Exists($checking)) { [IO.File]::Delete($dirty) } else { [IO.File]::Move($dirty, $checking) }

    $root = [IO.Path]::GetFullPath("$PSScriptRoot\..\..")
    $skipped = $null
    $failure = $null
    if (-not (Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue)) { $skipped = 'dotnet was not found in PATH' }
    else {
        $env:DOTNET_CLI_UI_LANGUAGE = 'en'    # the patterns below match the English output
        $env:DOTNET_NOLOGO = '1'
        $log = [IO.Path]::Combine($state, "$session.$([guid]::NewGuid().ToString('N')).log")
        $watch = [System.Diagnostics.Stopwatch]::StartNew()
        $details = @()

        $step = 'dotnet build'
        $exitCode = Invoke-Dotnet 'build SalesPlatform.slnx --nologo -v q' $log
        if ($exitCode) {
            $output = @(Read-Log $log)
            $details = @($output -cmatch 'error ([A-Z]+[0-9]+)' | ForEach-Object { $_.Trim() } | Select-Object -Unique)
            $codes = @($details | ForEach-Object { [regex]::Match($_, 'error ([A-Z]+[0-9]+)').Groups[1].Value } | Select-Object -Unique)
            if ($codes.Count -gt 0 -and @($codes | Where-Object { $_ -notin $environmentCodes }).Count -eq 0) {
                $skipped = "the build could not run because of the environment ($($codes -join ', ')): $($details[0])"
            }
        }
        elseif ($exitCode -eq 0) {
            $step = 'dotnet test'
            $exitCode = Invoke-Dotnet ('test SalesPlatform.slnx --no-build --nologo --filter ' +
                '"FullyQualifiedName!~Ordering.IntegrationTests&FullyQualifiedName!~Ordering.WebApi.Tests.Observability.ExportTests"') $log
            if ($exitCode) {
                $output = @(Read-Log $log)
                $details = @(Get-TestFailures $output)
            }
        }

        if ($null -eq $exitCode) { $skipped = "$step did not finish within $TimeoutSeconds seconds" }
        elseif ($exitCode -and -not $skipped) {
            if ($details.Count -eq 0) { $details = @($output | Select-Object -Last $maxLines) }
            $failure = "$step failed.`n" + (($details | Select-Object -First $maxLines) -join "`n")
            if ($details.Count -gt $maxLines) { $failure += "`n... and $($details.Count - $maxLines) more lines" }
        }
        Remove-Item -LiteralPath $log -Force -ErrorAction SilentlyContinue
    }

    if ($skipped) {
        Restore-Dirty
        Exit-WithWarning "VERIFY SKIPPED: $skipped. The code is checked again at the end of the next turn."
    }
    if (-not $failure) {
        [IO.File]::Delete($red)
        [IO.File]::Delete($checking)
        exit 0
    }
    if ($blocks -ge $maxBlocks) {
        [IO.File]::Delete($red)
        [IO.File]::Delete($checking)
        Exit-WithWarning "VERIFY RED: still failing after $blocks attempts in this turn. $failure"
    }
    [IO.File]::WriteAllText($red, [string]($blocks + 1))
    [IO.File]::Delete($checking)
    [Console]::Error.WriteLine("BLOCKED by .claude/hooks/verify-before-stop.ps1: $failure`n`n" +
        'Fix only what your own changes broke. Do not weaken, skip or delete a test or an architecture rule. ' +
        "If the failure comes from the owner's unfinished code, or a red test was requested, change nothing, say so and stop.")
    exit 2
}
catch {
    $problem = $_.Exception.Message
    try { if ($checking -and [IO.File]::Exists($checking)) { Restore-Dirty } } catch { }    # .checking left behind works too
    Exit-WithWarning "VERIFY SKIPPED: .claude/hooks/verify-before-stop.ps1 failed: $problem"
}
