# Tests .claude/hooks/mark-code-change.ps1 with sample hook input. No sample file is read or written.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-VerifyBeforeStop.ps1
# The hooks run with their own TEMP, so the state of a real session is never touched.
# Keep this file ASCII: Windows PowerShell 5.1 reads BOM-less files with the ANSI code page.

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path

# A space and Persian letters, because a Windows user name (and so TEMP) can contain both.
$persian = -join [char[]](0x0622, 0x0632, 0x0645, 0x0648, 0x0646)
$temp = Join-Path ([IO.Path]::GetTempPath()) "verify tests $persian $([guid]::NewGuid().ToString('N'))"
$state = "$temp\salesplatform-verify"

function Invoke-Hook([string] $Script, [string] $InputText) {
    $start = New-Object System.Diagnostics.ProcessStartInfo 'powershell.exe', "-NoProfile -ExecutionPolicy Bypass -File `"$root\.claude\hooks\$Script`""
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $start.EnvironmentVariables['TEMP'] = $temp
    $start.EnvironmentVariables['TMP'] = $temp
    $process = [System.Diagnostics.Process]::Start($start)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($InputText)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.Close()
    $errorText = $process.StandardError.ReadToEnd()
    $outputText = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    [pscustomobject]@{ ExitCode = $process.ExitCode; Error = $errorText.Trim(); Output = $outputText.Trim() }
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

$results = @()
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
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -Recurse -Force -LiteralPath $temp }
}

$results | Format-Table -AutoSize | Out-String -Width 170 | Write-Output
$failed = @($results | Where-Object Result -ne 'Pass').Count
Write-Output "$($results.Count - $failed) passed, $failed failed"
exit [int]($failed -gt 0)
