# PostToolUse hook (Edit, Write): marks a session that changed code, so that verify-before-stop.ps1 checks it at the end
# of the turn. Design: docs/harness/01-stop-gate-design.md; tests: tests/Test-VerifyBeforeStop.ps1.
#
# Contract: JSON on stdin. Creates <Temp>\salesplatform-verify\<session_id>.dirty when a relevant file of this repository
# was changed. Always exit 0 without output: an error here only means that the turn is not checked (CI still is).
# Keep this file ASCII: Windows PowerShell 5.1 reads BOM-less files with the ANSI code page.

$ErrorActionPreference = 'Stop'

try {
    $reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), (New-Object System.Text.UTF8Encoding($false)))
    $callInput = $reader.ReadToEnd() | ConvertFrom-Json

    # The id becomes a file name, so anything that could leave the state folder is refused.
    $session = [string]$callInput.session_id
    if ($session -notmatch '\A[A-Za-z0-9_-]+\z') { exit 0 }

    $path = [string]$callInput.tool_input.file_path
    if (-not $path) { exit 0 }
    $path = [IO.Path]::GetFullPath($path)
    if ([IO.Path]::GetFileName($path) -notmatch '\A(.+\.(cs|csproj|props|targets|slnx)|\.editorconfig|appsettings.*\.json)\z') { exit 0 }

    # The trailing separator keeps <root>-copy out; the drive letter comes in both cases.
    $root = [IO.Path]::GetFullPath("$PSScriptRoot\..\..").TrimEnd('\') + '\'
    if (-not $path.StartsWith($root, [StringComparison]::OrdinalIgnoreCase)) { exit 0 }

    $state = [IO.Path]::Combine([IO.Path]::GetTempPath(), 'salesplatform-verify')
    [void][IO.Directory]::CreateDirectory($state)
    [IO.File]::WriteAllText([IO.Path]::Combine($state, "$session.dirty"), '')
}
catch { }
exit 0
