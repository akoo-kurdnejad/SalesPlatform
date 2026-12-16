# PreToolUse hook (Bash, PowerShell): blocks a short list of commands that this repository never wants.
# Wired in .claude/settings.json; rules are described in CLAUDE.md ("Guards"); tests: tests/Test-BlockDangerous.ps1.
#
# Contract: JSON on stdin. Exit 2 + a message on stderr blocks the command; exit 0 without output allows it.
# Fail-open: invalid input or a bug in this script only prints a warning, so it can never lock the work.
#
# The command is split into tokens (quotes, here-strings and heredocs respected) instead of matching a regex
# on the whole text, so `echo "git push --force origin master"` is not blocked.
# Keep this file ASCII: Windows PowerShell 5.1 reads BOM-less files with the ANSI code page.

$ErrorActionPreference = 'Stop'

# Same rule as .githooks/commit-msg - change both together.
function Find-Attribution([string] $Text) {
    # Everything below the scissors line (the diff of `git commit -v`) is skipped; comment lines are not, because
    # git keeps them in the message with -m and -F.
    $Text = $Text -replace '(?ms)^# -{8,} >8 -{8,}.*\z', ''
    foreach ($phrase in 'Co-Authored-By', 'Generated with', 'claude.ai', 'claude.com', 'Anthropic') {
        if ($Text -match [regex]::Escape($phrase)) { return $phrase }
    }
    $rest = $Text -replace 'claude(\.local)?\.md', 'FILE'
    # The name in any position; lower case only as a separate word, so paths (.claude/rules) and
    # branch names (chore/claude-workspace-setup) stay usable.
    if ($rest -cmatch '(?<![A-Za-z0-9_])(Claude|CLAUDE)(?![A-Za-z0-9_])') { return 'Claude' }
    if ($rest -cmatch '(?<![A-Za-z0-9_./\\-])claude(?![A-Za-z0-9_/\\-])') { return 'claude' }
    return $null
}

function Deny([string] $Message) {
    [Console]::Error.WriteLine("BLOCKED by .claude/hooks/block-dangerous.ps1: $Message")
    exit 2
}

# Replaces heredoc / here-string bodies with placeholders, so their content is never parsed as commands.
function Hide-Bodies([string] $Command, [bool] $IsPowerShell, $Bodies) {
    if ($IsPowerShell) {
        $pattern = '@([''"])[ \t]*\n((?:.*\n)*?)\1@'
        $group = 2
    }
    else {
        $pattern = '(?<!<)<<-?[ \t]*([''"]?)([A-Za-z_]\w*)\1([^\n]*)\n((?:.*\n)*?)[ \t]*\2[ \t]*(?=\n|$)'
        $group = 4
    }
    while ($true) {
        $match = [regex]::Match($Command, $pattern)
        if (-not $match.Success) { return $Command }
        $placeholder = "__BODY$($Bodies.Count)__"
        [void]$Bodies.Add($match.Groups[$group].Value)
        if (-not $IsPowerShell) { $placeholder = " $placeholder $($match.Groups[3].Value)" }
        $Command = $Command.Substring(0, $match.Index) + $placeholder + $Command.Substring($match.Index + $match.Length)
    }
}

function Show-Bodies([string] $Text, $Bodies) {
    for ($i = 0; $i -lt $Bodies.Count; $i++) { $Text = $Text.Replace("__BODY${i}__", $Bodies[$i]) }
    return $Text
}

# Splits a command line into simple commands, each a string[] of unquoted tokens. Operators need no spaces around
# them. Redirections are left out with their target, because arguments may follow them: git push --force>log origin master
function Split-Command([string] $Text, [bool] $IsPowerShell) {
    $escape = if ($IsPowerShell) { [char]'`' } else { [char]'\' }
    $segments = New-Object System.Collections.ArrayList
    $tokens = New-Object System.Collections.ArrayList
    $current = New-Object System.Text.StringBuilder
    $inToken = $false
    $quote = [char]0
    $isTarget = $false    # the next token is the target of a redirection

    for ($i = 0; $i -lt $Text.Length; $i++) {
        $c = $Text[$i]
        $next = if ($i + 1 -lt $Text.Length) { $Text[$i + 1] } else { [char]0 }

        if ($quote -ne [char]0) {
            if ($c -eq $quote) {
                if ($IsPowerShell -and $next -eq $quote) { [void]$current.Append($c); $i++ }
                else { $quote = [char]0 }
            }
            elseif ($c -eq $escape -and $quote -eq [char]'"' -and $next -ne [char]0) { [void]$current.Append($next); $i++ }
            else { [void]$current.Append($c) }
            continue
        }

        if ($c -eq $escape -and $next -ne [char]0) {
            if ($next -ne [char]10) { [void]$current.Append($next); $inToken = $true }
            $i++
        }
        elseif ($c -eq [char]"'" -or $c -eq [char]'"') { $quote = $c; $inToken = $true }
        elseif ($c -eq [char]'#' -and -not $inToken) {
            while ($i + 1 -lt $Text.Length -and $Text[$i + 1] -ne [char]10) { $i++ }
        }
        elseif ($IsPowerShell -and $c -eq [char]'{' -and $i -gt 0 -and '$@'.IndexOf($Text[$i - 1]) -ge 0 -and $Text.IndexOf('}', $i) -gt 0) {
            # ${name} and stash@{0} are part of a word, not a script block.
            $end = $Text.IndexOf('}', $i)
            [void]$current.Append($Text.Substring($i, $end - $i + 1))
            $inToken = $true
            $i = $end
        }
        elseif ('<>'.IndexOf($c) -ge 0 -or ($c -eq [char]'&' -and $next -eq [char]'>')) {
            # A number (or * in PowerShell) right before the operator is the stream, not an argument.
            if ($inToken -and -not $isTarget -and $current.ToString() -notmatch '^(\d+|\*)$') { [void]$tokens.Add($current.ToString()) }
            [void]$current.Clear()
            $inToken = $false
            while ($i + 1 -lt $Text.Length -and '<>&|'.IndexOf($Text[$i + 1]) -ge 0) { $i++ }    # >> >& >| <<< <>
            $isTarget = $true
        }
        elseif (" `t`n;|&()".IndexOf($c) -ge 0 -or ($IsPowerShell -and '{}'.IndexOf($c) -ge 0)) {
            if ($inToken) {
                if (-not $isTarget) { [void]$tokens.Add($current.ToString()) }
                [void]$current.Clear()
                $inToken = $false
                $isTarget = $false
            }
            if ($c -ne [char]' ' -and $c -ne [char]9) {
                $isTarget = $false
                if ($tokens.Count -gt 0) { [void]$segments.Add([string[]]$tokens.ToArray()); $tokens.Clear() }
            }
        }
        else { [void]$current.Append($c); $inToken = $true }
    }
    if ($inToken -and -not $isTarget) { [void]$tokens.Add($current.ToString()) }
    if ($tokens.Count -gt 0) { [void]$segments.Add([string[]]$tokens.ToArray()) }
    return , $segments
}

# Index of the first token at or after $Start that is neither an option nor the value of one in $WithValue.
function Find-Operand($Tokens, [int] $Start, [string[]] $WithValue) {
    for ($i = $Start; $i -lt $Tokens.Count; $i++) {
        if ($Tokens[$i] -cin $WithValue) { $i++; continue }
        if (-not $Tokens[$i].StartsWith('-')) { return $i }
    }
    return $Tokens.Count
}

function Resolve-Directory([string] $Base, [string] $Path) {
    $Path = $Path -replace '^/([A-Za-z])(?=/|$)', '$1:'
    if (-not $Base -or [IO.Path]::IsPathRooted($Path)) { return $Path }
    return [IO.Path]::Combine($Base, $Path)
}

function Get-Branch([string] $Directory) {
    $ErrorActionPreference = 'Continue'
    if (-not $Directory) { $Directory = '.' }
    return [string](& git -C $Directory symbolic-ref --short -q HEAD 2>$null)
}

function Test-Branch([string] $Directory, [string] $Name) {
    $ErrorActionPreference = 'Continue'
    if (-not $Directory) { $Directory = '.' }
    & git -C $Directory show-ref --verify --quiet "refs/heads/$Name" 2>$null
    return $LASTEXITCODE -eq 0
}

# Texts given to git commit / merge / tag with -m, -F or --trailer.
function Get-Messages([string] $Subcommand, $Arguments, [string] $Directory, $Bodies) {
    # Short options of each subcommand that take a value; the rest of the cluster is that value.
    $valueOptions = @{ commit = 'mFCctSu'; merge = 'mFsXS'; tag = 'mFun' }[$Subcommand]
    $texts = New-Object System.Collections.ArrayList
    $files = New-Object System.Collections.ArrayList

    for ($i = 0; $i -lt $Arguments.Count; $i++) {
        $argument = $Arguments[$i]
        $following = if ($i + 1 -lt $Arguments.Count) { $Arguments[$i + 1] } else { '' }
        if ($argument -ceq '--') { break }
        if ($argument -cmatch '(?s)^--(message|trailer|file)(=(.*))?$') {
            $name = $Matches[1]
            if ($Matches[2]) { $value = $Matches[3] } else { $value = $following; $i++ }
            if ($name -eq 'file') { [void]$files.Add($value) } else { [void]$texts.Add($value) }
        }
        elseif ($argument -cmatch '^-[A-Za-z]') {
            for ($j = 1; $j -lt $argument.Length; $j++) {
                $option = $argument[$j]
                if ($valueOptions.IndexOf($option) -lt 0) { continue }
                $value = $argument.Substring($j + 1)
                # -S and -u (commit) only take an attached value.
                if (-not $value -and 'mFCctsXn'.IndexOf($option) -ge 0) { $value = $following; $i++ }
                if ($option -ceq [char]'m') { [void]$texts.Add($value) }
                elseif ($option -ceq [char]'F') { [void]$files.Add($value) }
                break
            }
        }
    }

    foreach ($file in $files) {
        if ($file -eq '-') { $texts.AddRange($Bodies.ToArray()); continue }
        $path = Resolve-Directory $Directory $file
        if (Test-Path -LiteralPath $path -PathType Leaf) { [void]$texts.Add([IO.File]::ReadAllText($path)) }
    }
    return (($texts | ForEach-Object { Show-Bodies $_ $Bodies }) -join "`n")
}

function Test-ForcePushToMaster($Arguments, [string] $Branch) {
    $force = $false
    $everything = $false
    $operands = New-Object System.Collections.ArrayList
    for ($i = 0; $i -lt $Arguments.Count; $i++) {
        $argument = $Arguments[$i]
        if ($argument -cin '-o', '--push-option', '--repo', '--receive-pack', '--exec') { $i++ }
        elseif ($argument -cmatch '^--force(-with-lease(=.*)?)?$' -or $argument -cmatch '^-[A-Za-z]*f[A-Za-z]*$') { $force = $true }
        elseif ($argument -ceq '--mirror') { $force = $true; $everything = $true }
        elseif ($argument -cin '--all', '--branches') { $everything = $true }
        elseif ($argument -notmatch '^-|^[{}]$') { [void]$operands.Add($argument) }
    }

    if ($everything) { return $force }
    $refspecs = @($operands | Select-Object -Skip 1)
    if ($refspecs.Count -eq 0) { return ($force -and $Branch -ceq 'master') }
    foreach ($refspec in $refspecs) {
        $forced = $force -or $refspec.StartsWith('+')
        $target = ($refspec.TrimStart('+') -split ':')[-1] -replace '^refs/heads/', ''
        if ($target -cin 'HEAD', '@') { $target = $Branch }
        if ($forced -and ($target -ceq 'master' -or $target -ceq '*')) { return $true }
    }
    return $false
}

function Test-Command([string] $Command, [bool] $IsPowerShell, [string] $Directory, [int] $Depth) {
    $bodies = New-Object System.Collections.ArrayList
    $Command = Hide-Bodies ($Command -replace "`r`n", "`n") $IsPowerShell $bodies
    $switchedTo = $null

    foreach ($tokens in (Split-Command $Command $IsPowerShell)) {
        # Skip shell keywords, wrappers and VAR=value prefixes.
        $start = 0
        while ($start -lt $tokens.Count -and
            ($tokens[$start] -cin '{', '}', '!', 'if', 'then', 'else', 'elif', 'do', 'while', 'until', 'time', 'sudo', 'env', 'command', 'exec', 'nohup', 'winpty' -or
             $tokens[$start] -cmatch '^[A-Za-z_]\w*=')) { $start++ }
        if ($start -ge $tokens.Count) { continue }
        $tokens = @($tokens[$start..($tokens.Count - 1)])
        $program = ($tokens[0] -replace '^.*[\\/]', '') -replace '\.exe$', ''

        switch ($program) {
            { $_ -in 'cd', 'pushd', 'Set-Location' } {
                $index = Find-Operand $tokens 1 @()
                if ($index -lt $tokens.Count) { $Directory = Resolve-Directory $Directory $tokens[$index] }
            }
            { $_ -in 'bash', 'sh', 'powershell', 'pwsh', 'cmd' } {
                for ($i = 1; $i -lt $tokens.Count - 1 -and $Depth -lt 3; $i++) {
                    if ($tokens[$i] -match '^(-[a-z]*c|-Command|/c)$') {
                        $inner = Show-Bodies ($tokens[($i + 1)..($tokens.Count - 1)] -join ' ') $bodies
                        Test-Command $inner ($program -in 'powershell', 'pwsh') $Directory ($Depth + 1)
                        break
                    }
                }
            }
            'git' {
                $index = Find-Operand $tokens 1 @('-C', '-c', '--git-dir', '--work-tree', '--namespace', '--exec-path', '--config-env')
                if ($index -ge $tokens.Count) { break }
                $gitDirectory = $Directory
                for ($i = 1; $i -lt $index; $i++) {
                    if ($tokens[$i] -ceq '-C') { $gitDirectory = Resolve-Directory $gitDirectory $tokens[$i + 1] }
                }
                $subcommand = $tokens[$index]
                $arguments = @($tokens | Select-Object -Skip ($index + 1))

                if ($subcommand -cin 'checkout', 'switch') {
                    $names = @($arguments | Where-Object { -not $_.StartsWith('-') })
                    # 'git checkout <file>' does not switch: without -b the only name must be a branch.
                    if ($names.Count -gt 0 -and $arguments -cnotcontains '--' -and
                        ($subcommand -ceq 'switch' -or $arguments -ccontains '-b' -or $arguments -ccontains '-B' -or
                         ($names.Count -eq 1 -and ($names[0] -ceq 'master' -or (Test-Branch $gitDirectory $names[0]))))) { $switchedTo = $names[0] }
                }
                elseif ($subcommand -cin 'commit', 'merge', 'tag') {
                    $found = Find-Attribution (Get-Messages $subcommand $arguments $gitDirectory $bodies)
                    if ($found) {
                        Deny ("the git $subcommand message contains '$found'. Tool attribution is not allowed in git history (CLAUDE.md, Git workflow). " +
                            "Remove it and describe only the change; naming the files CLAUDE.md or CLAUDE.local.md is fine.")
                    }
                }
                elseif ($subcommand -ceq 'push') {
                    $branch = if ($switchedTo) { $switchedTo } else { Get-Branch $gitDirectory }
                    if (Test-ForcePushToMaster $arguments $branch) {
                        Deny ("force push to master rewrites shared history. Push a feature branch instead, " +
                            "or undo a bad commit on master with 'git revert' and a normal push.")
                    }
                }
            }
            { $_ -in 'docker', 'docker-compose' } {
                $composeAt = 0
                if ($program -eq 'docker') {
                    $index = Find-Operand $tokens 1 @('-c', '--context', '-H', '--host', '--config', '-l', '--log-level')
                    if ($index -ge $tokens.Count) { break }
                    if ($tokens[$index] -ceq 'volume') {
                        $action = Find-Operand $tokens ($index + 1) @()
                        if ($action -lt $tokens.Count -and $tokens[$action] -cin 'rm', 'remove', 'prune') {
                            Deny ("'docker volume $($tokens[$action])' permanently deletes local database data. " +
                                "Use 'docker volume ls' or 'docker volume inspect' to look; ask the owner to delete volumes by hand.")
                        }
                    }
                    if ($tokens[$index] -cne 'compose') { break }
                    $composeAt = $index
                }
                $index = Find-Operand $tokens ($composeAt + 1) @('-f', '--file', '-p', '--project-name', '--profile', '--env-file', '--project-directory', '--ansi', '--parallel', '--progress')
                if ($index -lt $tokens.Count -and $tokens[$index] -ceq 'down' -and
                    @($tokens | Select-Object -Skip ($index + 1) | Where-Object { $_ -cmatch '^(-[a-z]*v[a-z]*|--volumes(=true)?)$' }).Count -gt 0) {
                    Deny ("'docker compose down' with -v/--volumes permanently deletes the database volume. " +
                        "Run 'docker compose down' without it; the data then survives.")
                }
            }
            { $_ -in 'dotnet', 'dotnet-ef' } {
                $line = ($tokens | Where-Object { -not $_.StartsWith('-') }) -join ' '
                if ($line -match '(^|[\s\\/])(dotnet(\.exe)? ef|dotnet-ef(\.exe)?) (.* )?database drop( |$)') {
                    Deny ("'dotnet ef database drop' deletes the whole local database. Use 'dotnet ef database update <Migration>' to move " +
                        "the schema, or the integration tests (Testcontainers) for a clean database; ask the owner if a drop is really needed.")
                }
                $index = Find-Operand $tokens 1 @()
                if ($index -lt $tokens.Count -and $tokens[$index] -eq 'user-secrets') {
                    $action = Find-Operand $tokens ($index + 1) @('-p', '--project', '-c', '--configuration', '--id', '-f', '--file')
                    if ($action -lt $tokens.Count -and $tokens[$action] -eq 'list') {
                        Deny ("'dotnet user-secrets list' prints the database password into the conversation. " +
                            "Ask the owner to run it in their own terminal.")
                    }
                }
            }
        }
    }
}

try {
    $reader = New-Object System.IO.StreamReader([Console]::OpenStandardInput(), (New-Object System.Text.UTF8Encoding($false)))
    $callInput = $reader.ReadToEnd() | ConvertFrom-Json
    if ($null -eq $callInput) { throw 'empty input' }
    $command = [string]$callInput.tool_input.command
    if ($command) { Test-Command $command ($callInput.tool_name -eq 'PowerShell') ([string]$callInput.cwd) 0 }
}
catch {
    [Console]::Error.WriteLine("WARNING: .claude/hooks/block-dangerous.ps1 could not check this command and let it through: $($_.Exception.Message)")
}
exit 0
