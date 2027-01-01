# Tests .claude/hooks/mark-code-change.ps1 and verify-before-stop.ps1 with sample hook input. No sample file is read or
# written, and no real build runs: a fake dotnet.cmd, first in PATH, records its arguments and plays a prepared result.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-VerifyBeforeStop.ps1
# The hooks run with their own TEMP, so the state of a real session is never touched.
# Keep this file ASCII: Windows PowerShell 5.1 reads BOM-less files with the ANSI code page.

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path

# A space and Persian letters, because a Windows user name (and so TEMP) can contain both.
$persian = -join [char[]](0x0622, 0x0632, 0x0645, 0x0648, 0x0646)
$temp = Join-Path ([IO.Path]::GetTempPath()) "verify tests $persian $([guid]::NewGuid().ToString('N'))"
$state = "$temp\salesplatform-verify"

# Output is decoded strictly from the raw bytes: invalid UTF-8 or a BOM is a failure, not something to repair here.
function Invoke-Hook([string] $Script, [string] $InputText, [string] $Arguments = '', $Environment = @{}) {
    $start = New-Object System.Diagnostics.ProcessStartInfo 'powershell.exe', "-NoProfile -ExecutionPolicy Bypass -File `"$root\.claude\hooks\$Script`" $Arguments"
    $start.UseShellExecute = $false
    $start.WorkingDirectory = $temp
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.EnvironmentVariables['TEMP'] = $temp
    $start.EnvironmentVariables['TMP'] = $temp
    # The hook has to set these itself.
    $start.EnvironmentVariables.Remove('DOTNET_CLI_UI_LANGUAGE')
    $start.EnvironmentVariables.Remove('DOTNET_NOLOGO')
    foreach ($key in $Environment.Keys) { $start.EnvironmentVariables[$key] = $Environment[$key] }
    $process = [System.Diagnostics.Process]::Start($start)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($InputText)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.Close()
    $utf8 = New-Object System.Text.UTF8Encoding($false, $true)
    $texts = foreach ($reader in $process.StandardError, $process.StandardOutput) {
        $buffer = New-Object System.IO.MemoryStream
        $reader.BaseStream.CopyTo($buffer)
        try { $utf8.GetString($buffer.ToArray()).Trim() } catch { 'INVALID UTF-8' }
    }
    $process.WaitForExit()
    [pscustomobject]@{ ExitCode = $process.ExitCode; Error = $texts[0]; Output = $texts[1] }
}

# Every test starts with an empty TEMP.
function Reset-Temp {
    if (Test-Path -LiteralPath $temp) { Remove-Item -Recurse -Force -LiteralPath $temp }
    [void][IO.Directory]::CreateDirectory($temp)
}

function New-MarkInput([string] $Tool, [string] $Path, [string] $Session = 'session-1', $Extra = @{}) {
    $call = @{ hook_event_name = 'PostToolUse'; session_id = $Session; cwd = $root; tool_name = $Tool; tool_input = @{ file_path = $Path } }
    foreach ($key in $Extra.Keys) { $call[$key] = $Extra[$key] }
    return ($call | ConvertTo-Json -Compress)
}

$lowerDrive = $root.Substring(0, 1).ToLowerInvariant() + $root.Substring(1)
$upperDrive = $root.Substring(0, 1).ToUpperInvariant() + $root.Substring(1)
$shellInput = @{ hook_event_name = 'PostToolUse'; session_id = 'session-1'; cwd = $root; tool_name = 'Bash'; tool_input = @{ command = 'echo x > src/A.cs' } } | ConvertTo-Json -Compress

# name, input, is the session marked?
$markCases = @(
    , @('cs', (New-MarkInput 'Edit' "$root\src\A.cs"), $true)
    , @('csproj', (New-MarkInput 'Write' "$root\src\A.csproj"), $true)
    , @('props', (New-MarkInput 'Write' "$root\Directory.Packages.props"), $true)
    , @('targets', (New-MarkInput 'Write' "$root\Directory.Build.targets"), $true)
    , @('slnx', (New-MarkInput 'Write' "$root\SalesPlatform.slnx"), $true)
    , @('.editorconfig', (New-MarkInput 'Write' "$root\src\Framework\.editorconfig"), $true)
    , @('appsettings.Development.json', (New-MarkInput 'Edit' "$root\src\appsettings.Development.json"), $true)
    , @('md', (New-MarkInput 'Edit' "$root\docs\x.md"), $false)
    , @('other json', (New-MarkInput 'Edit' "$root\.claude\settings.json"), $false)
    , @('outside the repository', (New-MarkInput 'Edit' 'C:\other\A.cs'), $false)
    , @('outside through ..', (New-MarkInput 'Edit' "$root\..\other\A.cs"), $false)
    , @('folder with the same prefix', (New-MarkInput 'Edit' "$root-copy\A.cs"), $false)
    , @('subagent', (New-MarkInput 'Edit' "$root\src\A.cs" 'session-1' @{ agent_id = 'agent-7'; agent_type = 'general-purpose' }), $true)
    , @('lower case drive', (New-MarkInput 'Edit' "$lowerDrive\src\A.cs"), $true)
    , @('upper case drive', (New-MarkInput 'Edit' "$upperDrive\src\A.cs"), $true)
    , @('shell without file_path', $shellInput, $false)
    , @('session_id ..\x', (New-MarkInput 'Edit' "$root\src\A.cs" '..\x'), $false)
    , @('invalid JSON', '{ not json', $false)
    , @('empty input', '', $false)
)

# --- verify-before-stop.ps1 ---

$buildCall = 'build SalesPlatform.slnx --nologo -v q'
$testCall = 'test SalesPlatform.slnx --no-build --nologo --filter "FullyQualifiedName!~Ordering.IntegrationTests&FullyQualifiedName!~Ordering.WebApi.Tests.Observability.ExportTests"'
$ruleText = "Fix only what your own changes broke. Do not weaken, skip or delete a test or an architecture rule. If the failure comes from the owner's unfinished code, or a red test was requested, change nothing, say so and stop."

$fakeDotnet = @'
@echo off
>>"%FAKE_CALLS%" echo %*
>>"%FAKE_SETTINGS%" echo %DOTNET_CLI_UI_LANGUAGE%,%DOTNET_NOLOGO%,%CD%
>>"%FAKE_MARKS%" dir /b "%FAKE_STATE%\session-1.dirty" "%FAKE_STATE%\session-1.checking" 2>nul
if defined FAKE_STDERR >&2 echo %FAKE_STDERR%
if "%~1"=="test" goto test
if defined FAKE_TOUCH type nul >"%FAKE_TOUCH%"
if defined FAKE_PAUSE ping -n 31 -w %FAKE_PAUSE% 127.0.0.1 >nul
if defined FAKE_SHORT_PAUSE ping -n 7 127.0.0.1 >nul
if exist "%FAKE_OUTPUT%.build" type "%FAKE_OUTPUT%.build"
exit %FAKE_BUILD_EXIT%
:test
if defined FAKE_TEST_PAUSE ping -n 31 -w %FAKE_TEST_PAUSE% 127.0.0.1 >nul
if exist "%FAKE_OUTPUT%.test" type "%FAKE_OUTPUT%.test"
exit %FAKE_TEST_EXIT%
'@ -replace "`r?`n", "`r`n"

$compileError = 'D:\src\A.cs(3,5): error CS0103: The name ''x'' does not exist in the current context [D:\src\A.csproj]'
$lockError = 'C:\sdk\Microsoft.Common.CurrentVersion.targets(5,5): error MSB3027: Could not copy "A.dll" to "bin\A.dll". Exceeded retry count of 10. Failed. [D:\src\A.csproj]'
$outputLockError = 'CSC : error CS2012: Cannot open ''D:\src\obj\Debug\net10.0\A.dll'' for writing -- The process cannot access the file ''D:\src\obj\Debug\net10.0\A.dll'' because it is being used by another process. [D:\src\A.csproj]'
$copyError = 'C:\sdk\Microsoft.Common.CurrentVersion.targets(5,5): error MSB3021: Unable to copy file "A.dll" to "bin\A.dll". Access to the path is denied. [D:\src\A.csproj]'
$sourceError = 'D:\src\A.csproj : error NU1301: Unable to load the service index for source https://packages.example/index.json.'
$manyErrors = 1..200 | ForEach-Object { "D:\src\A.cs($_,5): error CS0103: The name 'x$_' does not exist in the current context [D:\src\A.csproj]" }
$redTest = '  Failed Ordering.X.Y [5 ms]', '  Error Message:', '   Assert.Equal() Failure: Values differ', '  Stack Trace:', '     at Ordering.X.Y() in D:\src\XTests.cs:line 9'
$persianTest = "Ordering.X.$persian"
$pause = Get-Random -Minimum 100000 -Maximum 999999    # identifies the process of the fake build
$findPause = {
    $left = @(Get-CimInstance Win32_Process -Filter "Name = 'PING.EXE' AND CommandLine LIKE '%$pause%'")
    if ($left.Count) { 'the fake dotnet still runs'; $left | ForEach-Object { Stop-Process -Id $_.ProcessId -Force } }
}
$oldRed = 'the last check was red, and no other check has run since'
$noDotnet = "$env:SystemRoot\System32;$env:SystemRoot\System32\WindowsPowerShell\v1.0"

# Start: Dirty, Checking (left by a check that was killed), Red (content of .red), Active (stop_hook_active), Json (replaces the input), Arguments, Environment.
# Fake dotnet: Build and Test are exit codes, BuildOutput and TestOutput its lines.
# Expected: Ends (Silent, Block, VERIFY RED:, VERIFY SKIPPED:), Calls, DirtyAfter, RedAfter ('' = no file),
#           MessageHas (texts), Check (returns a text for each problem). No case may leave .checking behind.
$stopCases = @(
    @{ Name = 'clean'; Ends = 'Silent'; Calls = @() }
    @{ Name = 'green'; Dirty = $true; Ends = 'Silent'; Calls = $buildCall, $testCall
        Check = {
            foreach ($line in $settings) { if ($line -ne "en,1,$root") { "dotnet ran with $line" } }
            # A killed hook leaves exactly these files, so the next turn has to find a mark.
            if (($marks -join ',') -cne 'session-1.checking,session-1.checking') { "marks during build and test: $($marks -join ',')" }
        } }
    @{ Name = 'killed check'; Checking = $true; Ends = 'Silent'; Calls = $buildCall, $testCall }
    @{ Name = 'killed check, then an edit'; Dirty = $true; Checking = $true; Ends = 'Silent'; Calls = $buildCall, $testCall }
    @{ Name = 'killed check, red'; Checking = $true; Build = 1; BuildOutput = , $compileError; Ends = 'Block'; Calls = , $buildCall; RedAfter = '1' }
    @{ Name = 'killed check, skipped'; Checking = $true; Build = 1; BuildOutput = , $lockError; Ends = 'VERIFY SKIPPED:'; Calls = , $buildCall; DirtyAfter = $true }
    @{ Name = 'green after red'; Dirty = $true; Red = '1'; Active = $true; Ends = 'Silent'; Calls = $buildCall, $testCall }
    @{ Name = 'build-red'; Dirty = $true; Build = 1; BuildOutput = $compileError, $compileError; Ends = 'Block'; Calls = , $buildCall; RedAfter = '1'
        Check = { $count = [regex]::Matches($message, 'CS0103').Count; if ($count -ne 1) { "CS0103 $count times" } } }
    @{ Name = 'test-red'; Dirty = $true; Test = 1; TestOutput = $redTest; Ends = 'Block'; Calls = $buildCall, $testCall; RedAfter = '1'
        MessageHas = 'Ordering.X.Y', 'Assert.Equal() Failure: Values differ' }
    @{ Name = 'rule-text'; Dirty = $true; Build = 1; BuildOutput = , $compileError; Ends = 'Block'; Calls = , $buildCall; RedAfter = '1'; MessageHas = , $ruleText }
    @{ Name = 'long'; Dirty = $true; Build = 1; BuildOutput = $manyErrors; Ends = 'Block'; Calls = , $buildCall; RedAfter = '1'
        Check = { $count = [regex]::Matches($message, 'error CS0103').Count; if ($count -lt 1 -or $count -gt 30) { "$count error lines" } } }
    @{ Name = 'no pattern'; Dirty = $true; Test = 1; TestOutput = 1..50 | ForEach-Object { "line $_." }; Ends = 'Block'; Calls = $buildCall, $testCall; RedAfter = '1'
        MessageHas = 'line 21.', 'line 50.'; Check = { if ($message.Contains('line 20.')) { 'more than the last 30 lines' } } }
    @{ Name = 'no-new-edit'; Red = '1'; Active = $true; Ends = 'VERIFY RED:'; Calls = @(); MessageHas = , $oldRed }
    @{ Name = 'red from an earlier turn'; Red = '1'; Ends = 'VERIFY RED:'; Calls = @(); MessageHas = , $oldRed }
    @{ Name = 'third'; Dirty = $true; Red = '2'; Active = $true; Build = 1; BuildOutput = , $compileError; Ends = 'Block'; Calls = , $buildCall; RedAfter = '3' }
    @{ Name = 'cap'; Dirty = $true; Red = '3'; Active = $true; Build = 1; BuildOutput = , $compileError; Ends = 'VERIFY RED:'; Calls = , $buildCall }
    @{ Name = 'new-turn'; Dirty = $true; Red = '3'; Build = 1; BuildOutput = , $compileError; Ends = 'Block'; Calls = , $buildCall; RedAfter = '1' }
    @{ Name = 'locked'; Dirty = $true; Build = 1; BuildOutput = , $lockError; Ends = 'VERIFY SKIPPED:'; Calls = , $buildCall; DirtyAfter = $true }
    @{ Name = 'locked-output'; Dirty = $true; Build = 1; BuildOutput = , $outputLockError; Ends = 'VERIFY SKIPPED:'; Calls = , $buildCall; DirtyAfter = $true }
    @{ Name = 'copy-failed'; Dirty = $true; Build = 1; BuildOutput = , $copyError; Ends = 'VERIFY SKIPPED:'; Calls = , $buildCall; DirtyAfter = $true }
    @{ Name = 'no-package-source'; Dirty = $true; Build = 1; BuildOutput = , $sourceError; Ends = 'VERIFY SKIPPED:'; Calls = , $buildCall; DirtyAfter = $true }
    @{ Name = 'mixed'; Dirty = $true; Build = 1; BuildOutput = $lockError, $compileError; Ends = 'Block'; Calls = , $buildCall; RedAfter = '1'; MessageHas = , 'CS0103' }
    @{ Name = 'stderr'; Dirty = $true; Environment = @{ FAKE_STDERR = 'some text on stderr' }; Ends = 'Silent'; Calls = $buildCall, $testCall }
    @{ Name = 'timeout'; Dirty = $true; Arguments = '-TimeoutSeconds 2'; Environment = @{ FAKE_PAUSE = "$pause" }; Ends = 'VERIFY SKIPPED:'; Calls = , $buildCall; DirtyAfter = $true
        Check = { if ($seconds -ge 10) { "took $seconds s" }; . $findPause } }
    # The build takes 6 s of the 8 s, so a separate limit for the tests would end after 14 s.
    @{ Name = 'timeout-shared'; Dirty = $true; Arguments = '-TimeoutSeconds 8'; Environment = @{ FAKE_SHORT_PAUSE = '1'; FAKE_TEST_PAUSE = "$pause" }
        Ends = 'VERIFY SKIPPED:'; Calls = $buildCall, $testCall; DirtyAfter = $true; MessageHas = , 'dotnet test did not finish within 8 seconds'
        Check = { if ($seconds -ge 13) { "took $seconds s" }; . $findPause } }
    @{ Name = 'edit-during-check'; Dirty = $true; Environment = @{ FAKE_TOUCH = "$state\session-1.dirty" }; Ends = 'Silent'; Calls = $buildCall, $testCall; DirtyAfter = $true }
    @{ Name = 'missing'; Dirty = $true; Environment = @{ PATH = $noDotnet }; Ends = 'VERIFY SKIPPED:'; Calls = @(); DirtyAfter = $true }
    @{ Name = 'persian'; Dirty = $true; Red = '3'; Active = $true; Test = 1; TestOutput = , "  Failed $persianTest [5 ms]"; Ends = 'VERIFY RED:'; Calls = $buildCall, $testCall
        MessageHas = , $persianTest }
    # No cmd.exe: starting dotnet throws after the check has begun.
    @{ Name = 'script-error'; Dirty = $true; Environment = @{ ComSpec = "$temp\missing.exe" }; Ends = 'VERIFY SKIPPED:'; Calls = @(); DirtyAfter = $true
        MessageHas = , 'verify-before-stop.ps1 failed' }
    @{ Name = 'bad-input'; Json = '{ not json'; Ends = 'VERIFY SKIPPED:'; Calls = @() }
    @{ Name = 'session_id ..\x'; Json = '{"session_id":"..\\x","stop_hook_active":false}'; Ends = 'Silent'; Calls = @() }
    @{ Name = 'old state files'; OldFile = $true; Ends = 'Silent'; Calls = @() }
)

function Invoke-StopCase($Case) {
    Reset-Temp
    $bin = "$temp\bin"
    $fake = "$temp\fake"
    foreach ($folder in $state, $bin, $fake) { [void][IO.Directory]::CreateDirectory($folder) }
    [IO.File]::WriteAllText("$bin\dotnet.cmd", $fakeDotnet)
    if ($Case.BuildOutput) { [IO.File]::WriteAllLines("$fake\output.build", [string[]]$Case.BuildOutput) }
    if ($Case.TestOutput) { [IO.File]::WriteAllLines("$fake\output.test", [string[]]$Case.TestOutput) }
    if ($Case.Dirty) { [IO.File]::WriteAllText("$state\session-1.dirty", '') }
    if ($Case.Checking) { [IO.File]::WriteAllText("$state\session-1.checking", '') }
    if ($Case.Red) { [IO.File]::WriteAllText("$state\session-1.red", $Case.Red) }
    if ($Case.OldFile) {
        foreach ($days in 6, 8) {
            [IO.File]::WriteAllText("$state\$days-days.dirty", '')
            [IO.File]::SetLastWriteTimeUtc("$state\$days-days.dirty", [DateTime]::UtcNow.AddDays(-$days))
        }
    }

    $environment = @{ PATH = "$bin;$env:PATH"; FAKE_CALLS = "$fake\calls.log"; FAKE_SETTINGS = "$fake\settings.log"; FAKE_OUTPUT = "$fake\output"
        FAKE_STATE = $state; FAKE_MARKS = "$fake\marks.log"
        FAKE_BUILD_EXIT = "$([int]$Case.Build)"; FAKE_TEST_EXIT = "$([int]$Case.Test)" }
    if ($Case.Environment) { foreach ($key in $Case.Environment.Keys) { $environment[$key] = $Case.Environment[$key] } }
    $json = $Case.Json
    if (-not $json) { $json = @{ hook_event_name = 'Stop'; session_id = 'session-1'; cwd = $root; stop_hook_active = [bool]$Case.Active } | ConvertTo-Json -Compress }

    $watch = [System.Diagnostics.Stopwatch]::StartNew()
    $run = Invoke-Hook 'verify-before-stop.ps1' $json $Case.Arguments $environment
    $seconds = [math]::Round($watch.Elapsed.TotalSeconds, 1)
    $calls = if (Test-Path -LiteralPath "$fake\calls.log") { [IO.File]::ReadAllLines("$fake\calls.log") }
    $settings = if (Test-Path -LiteralPath "$fake\settings.log") { [IO.File]::ReadAllLines("$fake\settings.log") }
    $marks = if (Test-Path -LiteralPath "$fake\marks.log") { [IO.File]::ReadAllLines("$fake\marks.log") }

    $message = ''
    $problems = @(
        if ($Case.Ends -eq 'Block') {
            $message = $run.Error
            if ($run.ExitCode -ne 2 -or $run.Output) { 'not a block' }
            if (-not $message.StartsWith('BLOCKED by .claude/hooks/verify-before-stop.ps1:')) { 'wrong start of the message' }
        }
        else {
            if ($run.ExitCode -ne 0 -or $run.Error) { 'not exit 0 with an empty stderr' }
            if ($Case.Ends -eq 'Silent') { if ($run.Output) { 'not silent' } }
            else {
                try { $message = [string]($run.Output | ConvertFrom-Json).systemMessage } catch { 'stdout is not JSON' }
                if ($run.Output.Contains("`n")) { 'more than one line on stdout' }
                if (-not $message.StartsWith($Case.Ends)) { "no $($Case.Ends)" }
            }
        }
        foreach ($text in $Case.MessageHas) { if (-not $message.Contains($text)) { "message without '$text'" } }
        if (($calls -join "`n") -cne ($Case.Calls -join "`n")) { "dotnet calls: $($calls -join ' | ')" }
        if ((Test-Path -LiteralPath "$state\session-1.dirty") -ne [bool]$Case.DirtyAfter) { "dirty is not $([bool]$Case.DirtyAfter)" }
        if (Test-Path -LiteralPath "$state\session-1.checking") { 'checking is left' }
        $red = if (Test-Path -LiteralPath "$state\session-1.red") { [IO.File]::ReadAllText("$state\session-1.red").Trim() } else { '' }
        if ($red -cne [string]$Case.RedAfter) { "red is '$red'" }
        if ($Case.OldFile -and ((Test-Path -LiteralPath "$state\8-days.dirty") -or -not (Test-Path -LiteralPath "$state\6-days.dirty"))) { 'wrong clean-up' }
        if ($Case.Check) { . $Case.Check }
    )
    [pscustomobject]@{ Result = if ($problems.Count) { 'FAIL' } else { 'Pass' }; Hook = 'stop'; Case = $Case.Name; Exit = $run.ExitCode
        Seconds = $seconds; Ends = $Case.Ends; Problems = if ($problems.Count) { $problems -join '; ' } else { '-' } }
}

$results = @()
$stopResults = @()
try {
    $results += foreach ($case in $markCases) {
        $name, $json, $marked = $case
        Reset-Temp
        $run = Invoke-Hook 'mark-code-change.ps1' $json
        # All files under TEMP, so a marker with a wrong name or outside the state folder is found too.
        $files = @(Get-ChildItem -LiteralPath $temp -Recurse -File -Force | ForEach-Object { $_.FullName.Substring($temp.Length + 1) }) -join ', '
        $expected = if ($marked) { $state.Substring($temp.Length + 1) + '\session-1.dirty' } else { '' }
        # The hook never blocks and never prints anything.
        $ok = $run.ExitCode -eq 0 -and -not $run.Output -and -not $run.Error -and $files -eq $expected
        [pscustomobject]@{ Result = if ($ok) { 'Pass' } else { 'FAIL' }; Hook = 'mark'; Case = $name; Exit = $run.ExitCode
            Silent = -not ($run.Output -or $run.Error); Expected = if ($expected) { $expected } else { '-' }; Files = if ($files) { $files } else { '-' } }
    }
    $stopResults += foreach ($case in $stopCases) { Invoke-StopCase $case }
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -Recurse -Force -LiteralPath $temp }
}

$results | Format-Table -AutoSize | Out-String -Width 170 | Write-Output
$stopResults | Format-Table -AutoSize -Wrap | Out-String -Width 170 | Write-Output
$all = $results + $stopResults
$failed = @($all | Where-Object Result -ne 'Pass').Count
Write-Output "$($all.Count - $failed) passed, $failed failed"
exit [int]($failed -gt 0)
