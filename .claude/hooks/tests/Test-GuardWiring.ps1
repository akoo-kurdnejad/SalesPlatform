# Checks that the guards are still wired: the other tests prove that the scripts work, this one that they are called.
# Reads files and the git index only; Claude Code is not started.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-GuardWiring.ps1
# Every rule has a self-test: a temporary copy without the guarded part must make the rule fail.

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$settingsFile = "$root\.claude\settings.json"
$agentFile = "$root\.claude\agents\code-reviewer.md"
$commitMsg = '.githooks/commit-msg'
$editTools = 'Write', 'Edit', 'MultiEdit', 'NotebookEdit'

# The rules. Each returns the problem, or nothing when the guard is wired.

function Test-Script([string] $Command, $Arguments, [string] $Script) {
    if ($Command -notmatch '^powershell(\.exe)?$') { return "the command is '$Command', not powershell.exe" }
    $file = @($Arguments)[[array]::IndexOf(@($Arguments), '-File') + 1]
    if ($Arguments -cnotcontains '-File' -or $file -cne "`${CLAUDE_PROJECT_DIR}/.claude/hooks/$Script") { return "-File does not point to $Script" }
    if (-not (Test-Path -LiteralPath "$root\.claude\hooks\$Script" -PathType Leaf)) { return "$Script does not exist" }
}

# At least one hook of the entries must run the script.
function Test-Hooks($Entries, [string] $Script) {
    $problems = @(foreach ($entry in $Entries) {
        foreach ($hook in $entry.hooks) {
            # An "if" filter or async would let commands (or the end of a turn) through unchecked.
            if ($hook.type -cne 'command' -or $hook.if -or $hook.async -or $hook.asyncRewake) { 'not an unconditional, blocking command hook'; continue }
            $problem = Test-Script $hook.command $hook.args $Script
            if ($problem) { $problem } else { 'ok' }
        }
    })
    if ($problems -cnotcontains 'ok') { return "no hook runs $Script ($($problems -join '; '))" }
}

function Test-Settings([string] $Path) {
    $settings = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    if ($settings.disableAllHooks) { return 'disableAllHooks is on' }
    foreach ($tool in 'Bash', 'PowerShell') {
        $problem = Test-Hooks ($settings.hooks.PreToolUse | Where-Object { $tool -cmatch "^($($_.matcher))$" }) 'block-dangerous.ps1'
        if ($problem) { return "PreToolUse for $tool`: $problem" }
    }
}

# The end of a turn is checked only when both hooks work: one marks the session, the other one checks it.
function Test-StopGate([string] $Path) {
    $settings = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    $problem = Test-Hooks $settings.hooks.Stop 'verify-before-stop.ps1'
    if ($problem) { return "Stop: $problem" }
    # The script itself stops after 150 s ($TimeoutSeconds) and then leaves a warning; a hook that is killed earlier says nothing.
    foreach ($hook in $settings.hooks.Stop.hooks | Where-Object { $_.args -clike '*verify-before-stop.ps1' }) {
        if ([int]$hook.timeout -le 150) { return "Stop: timeout is '$($hook.timeout)', it must be more than 150" }
    }
    foreach ($tool in 'Edit', 'Write') {
        $problem = Test-Hooks ($settings.hooks.PostToolUse | Where-Object { $tool -cmatch "^($($_.matcher))$" }) 'mark-code-change.ps1'
        if ($problem) { return "PostToolUse for $tool`: $problem" }
    }
}

# Commands that are hard to undo, or that are the owner's decision: Claude Code must ask first. A rule covers one tool only.
$askPatterns = @(
    'git commit *', 'git push *', 'git merge *', 'gh pr create *', 'gh pr merge *'
    'git restore *', 'git checkout -- *', 'git reset --hard *', 'git clean *'
    'dotnet ef database update *'
)
function Test-AskRules([string] $Path) {
    $settings = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    $rules = @($settings.permissions.ask)
    $missing = @(foreach ($tool in 'Bash', 'PowerShell') {
        foreach ($pattern in $askPatterns) { if ($rules -cnotcontains "$tool($pattern)") { "$tool($pattern)" } }
    })
    if ($missing) { return "permissions.ask misses $($missing.Count): $($missing -join ', ')" }
}

# Frontmatter lines without comments and blank lines.
function Get-Frontmatter([string] $Path) {
    $lines = @(Get-Content -LiteralPath $Path -Encoding UTF8)
    if ($lines[0] -cne '---') { return }
    foreach ($line in ($lines | Select-Object -Skip 1)) {
        if ($line -ceq '---') { return }
        if ($line -match '\S' -and $line -notmatch '^\s*#') { $line.TrimEnd() }
    }
}

# Lines below "key:" (at the given indentation) that belong to it.
function Get-Block($Lines, [string] $Key) {
    $indent = -1
    foreach ($line in $Lines) {
        $depth = $line.Length - $line.TrimStart().Length
        if ($indent -ge 0) {
            if ($depth -le $indent) { return }
            $line
        }
        elseif ($line -cmatch "^\s*$Key`:\s*$") { $indent = $depth }
    }
}

function Test-AgentHook([string] $Path) {
    $entries = (Get-Block (Get-Block (Get-Frontmatter $Path) 'hooks') 'PreToolUse') -join "`n"
    if (-not $entries) { return 'no PreToolUse hook in the frontmatter' }
    foreach ($entry in ($entries -split '(?m)^\s*- matcher:\s*' | Select-Object -Skip 1)) {
        $matcher, $body = $entry -split "`n", 2
        if ('Bash' -cnotmatch "^($($matcher.Trim().Trim('"', "'")))$") { continue }
        if ($body -notmatch '(?m)^\s*- type: command$' -or $body -notmatch '(?m)^\s*command:\s*(\S+)$') { return 'the Bash hook is not a command hook' }
        $command = $Matches[1]
        $arguments = @([regex]::Matches($body, '(?m)^\s*- "([^"]*)"$') | ForEach-Object { $_.Groups[1].Value })
        $problem = Test-Script $command $arguments 'allow-review-commands.ps1'
        if ($problem) { return $problem }
        if ($body -match '(?m)^\s*(if|async|asyncRewake):') { return 'the hook is conditional or does not block' }
        if ($body -cnotmatch '(?m)^\s*onFailure:\s*block$') { return 'onFailure: block is missing' }
        return
    }
    return 'no PreToolUse hook with a matcher for Bash'
}

function Test-AgentTools([string] $Path) {
    $frontmatter = @(Get-Frontmatter $Path)
    $inline = @($frontmatter -cmatch '^tools:\s*\S')
    $tools = if ($inline) { ($inline[0] -replace '^tools:\s*', '').Trim('[', ']') -split ',' } else { @(Get-Block $frontmatter 'tools') -replace '^\s*-\s*', '' }
    $tools = @($tools | ForEach-Object { $_.Trim().Trim('"', "'") } | Where-Object { $_ })
    # Without a list the agent inherits every tool.
    if ($tools.Count -eq 0) { return 'no tools list: the agent would inherit every tool' }
    if ($tools -contains '*') { return 'the tools list allows everything' }
    # The hook only checks Bash, so a second shell would be unguarded.
    $forbidden = @($tools | Where-Object { ($_ -replace '\(.*$', '') -in ($editTools + 'PowerShell') })
    if ($forbidden) { return "not allowed for a read-only agent: $($forbidden -join ', ')" }
}

function Test-CommitMsgMode([string] $IndexFile) {
    try {
        $env:GIT_INDEX_FILE = $IndexFile
        $entry = [string](git -C $root ls-files --stage -- $commitMsg)
    }
    finally { $env:GIT_INDEX_FILE = $null }
    if (-not $entry) { return 'not in the index' }
    $mode = ($entry -split ' ')[0]
    if ($mode -cne '100755') { return "mode $mode, expected 100755 (git update-index --chmod=+x $commitMsg)" }
}

$results = New-Object System.Collections.ArrayList
function Add-Result([string] $Case, [bool] $ShouldPass, [string] $Problem) {
    $ok = $ShouldPass -eq (-not $Problem)
    $expected = if ($ShouldPass) { 'wired' } else { 'detected' }
    [void]$results.Add([pscustomobject]@{ Result = if ($ok) { 'Pass' } else { 'FAIL' }; Expected = $expected; Case = $Case; Problem = $Problem })
}

$temp = Join-Path ([IO.Path]::GetTempPath()) "guard-wiring-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $temp | Out-Null

# $Because: text the problem must contain, so that another rule cannot make the self-test pass.
# Runs a rule on a changed copy. A change that does not match anything would make the self-test meaningless, so it throws.
function Add-SelfTest([string] $Rule, [string] $Source, [string] $Case, [string] $Pattern, [string] $Replacement, [string] $Because = '') {
    $text = [IO.File]::ReadAllText($Source) -replace "`r`n", "`n"
    $changed = [regex]::Replace($text, $Pattern, $Replacement)
    if ($changed -ceq $text) { throw "Self-test '$Case' changed nothing; update its pattern." }
    $copy = "$temp\$([IO.Path]::GetFileName($Source))"
    [IO.File]::WriteAllText($copy, $changed)
    $problem = [string](& $Rule $copy)
    if ($Because -and -not $problem.Contains($Because)) { throw "Self-test '$Case' expected '$Because', but the rule said '$problem'." }
    Add-Result "self-test: $Case" $false $problem
}

try {
    Add-Result 'settings.json: Bash and PowerShell run block-dangerous.ps1' $true (Test-Settings $settingsFile)
    Add-SelfTest 'Test-Settings' $settingsFile 'settings.json without PreToolUse' '"PreToolUse"' '"Disabled"'
    Add-SelfTest 'Test-Settings' $settingsFile 'settings.json without PowerShell in the matcher' 'Bash\|PowerShell' 'Bash'
    Add-SelfTest 'Test-Settings' $settingsFile 'settings.json without Bash in the matcher' 'Bash\|PowerShell' 'PowerShell'
    Add-SelfTest 'Test-Settings' $settingsFile 'settings.json with another script' 'block-dangerous\.ps1' 'other.ps1'

    Add-Result 'settings.json: Stop runs verify-before-stop.ps1, Edit and Write run mark-code-change.ps1' $true (Test-StopGate $settingsFile)
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json without Stop' '"Stop"' '"Disabled"'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json without Edit in the matcher' 'Edit\|Write' 'Write'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json without Write in the matcher' 'Edit\|Write' 'Edit'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json with another Stop script' 'verify-before-stop\.ps1' 'other.ps1'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json with another PostToolUse script' 'mark-code-change\.ps1' 'other.ps1'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json with an async Stop hook' '(verify-before-stop\.ps1"\s*\])' '$1, "async": true' 'not an unconditional, blocking command hook'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json with a Stop timeout of 150' '(verify-before-stop\.ps1"\s*\],\s*"timeout": )\d+' '${1}150' 'more than 150'
    Add-SelfTest 'Test-StopGate' $settingsFile 'settings.json without a Stop timeout' '(verify-before-stop\.ps1"\s*\]),\s*"timeout": \d+' '$1' 'more than 150'

    Add-Result 'settings.json: permissions.ask has every pattern for Bash and PowerShell' $true (Test-AskRules $settingsFile)
    Add-SelfTest 'Test-AskRules' $settingsFile 'settings.json without one Bash ask rule' '"Bash\(git push \*\)",\s*' '' 'misses 1: Bash(git push *)'
    Add-SelfTest 'Test-AskRules' $settingsFile 'settings.json without one PowerShell ask rule' '"PowerShell\(git restore \*\)",\s*' '' 'misses 1: PowerShell(git restore *)'
    Add-SelfTest 'Test-AskRules' $settingsFile 'settings.json without ask' '"ask"' '"disabled"' 'misses 20'

    Add-Result 'code-reviewer.md: Bash runs allow-review-commands.ps1, onFailure: block' $true (Test-AgentHook $agentFile)
    Add-SelfTest 'Test-AgentHook' $agentFile 'code-reviewer.md without hooks' '(?m)^hooks:\n(?:[ ]+.*\n)+' ''
    Add-SelfTest 'Test-AgentHook' $agentFile 'code-reviewer.md without a Bash matcher' 'matcher: "Bash"' 'matcher: "Read"'
    Add-SelfTest 'Test-AgentHook' $agentFile 'code-reviewer.md with another script' '/allow-review-commands\.ps1' '/other.ps1'
    Add-SelfTest 'Test-AgentHook' $agentFile 'code-reviewer.md without onFailure' '(?m)^\s*onFailure: block\n' ''
    Add-SelfTest 'Test-AgentHook' $agentFile 'code-reviewer.md with onFailure commented out' 'onFailure: block' '# onFailure: block'

    Add-Result 'code-reviewer.md: no tool that edits files' $true (Test-AgentTools $agentFile)
    foreach ($tool in 'Write', 'Edit', 'NotebookEdit') {
        Add-SelfTest 'Test-AgentTools' $agentFile "code-reviewer.md with $tool" '(?m)^tools: (.*)$' "tools: `$1, $tool"
    }
    Add-SelfTest 'Test-AgentTools' $agentFile 'code-reviewer.md with Write in a YAML list' '(?m)^tools: .*$' "tools:`n  - Read`n  - Write"
    Add-SelfTest 'Test-AgentTools' $agentFile 'code-reviewer.md without a tools list' '(?m)^tools: .*\n' ''

    $index = [string](git -C $root rev-parse --path-format=absolute --git-path index)
    Add-Result "$commitMsg`: mode 100755 in the index" $true (Test-CommitMsgMode $index)
    foreach ($change in '--chmod=-x', '--force-remove') {
        Copy-Item -LiteralPath $index "$temp\index" -Force
        try { $env:GIT_INDEX_FILE = "$temp\index"; git -C $root update-index $change $commitMsg }
        finally { $env:GIT_INDEX_FILE = $null }
        Add-Result "self-test: $commitMsg after update-index $change" $false (Test-CommitMsgMode "$temp\index")
    }
}
finally { Remove-Item -Recurse -Force -LiteralPath $temp }

$results | Format-Table -AutoSize -Wrap | Out-String -Width 190 | Write-Output
$failed = @($results | Where-Object Result -ne 'Pass').Count
Write-Output "$($results.Count - $failed) passed, $failed failed"
exit [int]($failed -gt 0)
