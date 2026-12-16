# PreToolUse hook of the code-reviewer subagent (.claude/agents/code-reviewer.md): allowlist for its Bash tool.
# Allowed: one plain git diff/log/status or dotnet build/test command, with the options listed below and nothing else.
# Nothing is unquoted or parsed: a command with any character outside $plain (quotes, escapes, braces, $, operators,
# newlines) is refused, so what this script checks is exactly what the shell runs.
# Unlike block-dangerous.ps1 this one fails closed: anything it cannot check is blocked (exit 2).
# Tests: tests/Test-AllowReviewCommands.ps1. Keep this file ASCII (Windows PowerShell 5.1).

$ErrorActionPreference = 'Stop'

$plain = '\A[A-Za-z0-9 ._/:=@~^-]+\z'

# Full option names only: git also accepts abbreviations, and those are refused with everything else not listed.
$diffOptions = '--cached|--staged|--merge-base|--stat|--numstat|--shortstat|--summary|--name-only|--name-status|--check|-p|--patch|' +
    '-U[0-9]+|--unified=[0-9]+|-w|--ignore-all-space|--ignore-space-change|--ignore-space-at-eol|--ignore-blank-lines|' +
    '-M|--find-renames|--no-renames|--diff-filter=[A-Za-z]+|--no-color'
$gitOptions = @{
    diff   = $diffOptions
    log    = "$diffOptions|--oneline|--graph|--decorate|--all|--merges|--no-merges|--first-parent|--follow|--reverse|" +
        '-[0-9]+|-n|--max-count=[0-9]+|--format=(oneline|short|medium|full|fuller)'
    status = '-s|--short|-b|--branch|--porcelain(=v[12])?|-u(no|normal|all)|--untracked-files(=(no|normal|all))?'
}

function Deny([string] $Reason) {
    [Console]::Error.WriteLine("BLOCKED by .claude/hooks/allow-review-commands.ps1: $Reason. The reviewer is read-only: run one plain " +
        "'git diff', 'git log', 'git status', 'dotnet build SalesPlatform.slnx' or 'dotnet test SalesPlatform.slnx' per call, " +
        "without quotes, pipes, redirection or chaining. Use Read, Grep and Glob for files.")
    exit 2
}

function Test-GitArguments([string] $Subcommand, [string[]] $Arguments) {
    foreach ($argument in $Arguments) {
        if ($argument -ceq '--') { continue }
        if ($argument.StartsWith('-')) {
            if ($argument -cnotmatch "\A($($gitOptions[$Subcommand]))\z") { Deny "git $Subcommand option '$argument' is not on the allowlist" }
        }
        # With a path outside the repository 'git diff' compares plain files, as if --no-index was given.
        elseif ($argument -match '\A([/~]|[A-Za-z]:)' -or $argument -match '(\A|[/:])\.\.(/|\z)') {
            Deny "'$argument' may point outside the repository; use a path relative to its root"
        }
    }
}

function Test-DotnetArguments([string] $Subcommand, [string[]] $Arguments) {
    $solution = $false
    for ($i = 0; $i -lt $Arguments.Count; $i++) {
        $argument = $Arguments[$i]
        $value = if ($i + 1 -lt $Arguments.Count) { $Arguments[$i + 1] } else { '' }
        if ($argument -ceq 'SalesPlatform.slnx') { $solution = $true }
        elseif ($argument -cin '--no-build', '--no-restore') { }
        # The configuration is part of the output path, so no free text.
        elseif ($argument -ceq '-c' -and $value -cin 'Debug', 'Release') { $i++ }
        # Starts with a letter: neither another option nor a response file (@file).
        elseif ($Subcommand -ceq 'test' -and $argument -ceq '--filter' -and $value -match '\A[A-Za-z]') { $i++ }
        else { Deny "dotnet $Subcommand argument '$argument' is not on the allowlist" }
    }
    if (-not $solution) { Deny "dotnet $Subcommand must name SalesPlatform.slnx" }
}

try {
    $reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), (New-Object System.Text.UTF8Encoding($false)))
    $command = [string]($reader.ReadToEnd() | ConvertFrom-Json).tool_input.command
    if ($command -cnotmatch $plain) { Deny 'only letters, digits, spaces and . _ / : = @ ~ ^ - are allowed in a command' }

    $words = @($command.Trim(' ') -split ' +')
    $verb = "$($words[0]) $(if ($words.Count -gt 1) { $words[1] })"
    $arguments = @($words | Select-Object -Skip 2)

    if ($verb -cin 'git diff', 'git log', 'git status') { Test-GitArguments $words[1] $arguments }
    elseif ($verb -cin 'dotnet build', 'dotnet test') { Test-DotnetArguments $words[1] $arguments }
    else { Deny "'$verb' is not an allowed command" }
}
catch { Deny "the command could not be checked ($($_.Exception.Message))" }
exit 0
