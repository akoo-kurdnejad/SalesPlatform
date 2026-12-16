# Tests .githooks/commit-msg with real commits, merges and amends in a temporary repository,
# so Git for Windows starts the hook exactly as it does here.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-CommitMsg.ps1

$ErrorActionPreference = 'Continue'    # git writes normal progress to stderr
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$temp = Join-Path ([IO.Path]::GetTempPath()) "commit-msg-tests-$([guid]::NewGuid().ToString('N'))"
$messageFile = "$temp-message.txt"

git init -q -b master $temp
git -C $temp config user.name 'Test'
git -C $temp config user.email 'test@example.com'
git -C $temp config commit.gpgsign false
git -C $temp config core.autocrlf false
git -C $temp config core.hooksPath "$root\.githooks".Replace('\', '/')
git -C $temp commit -q --allow-empty -m 'initial'
git -C $temp branch side

function Set-Message([string] $Text) { [IO.File]::WriteAllText($messageFile, $Text, (New-Object System.Text.UTF8Encoding($false))) }
function Get-Head { git -C $temp rev-parse HEAD }

$persian = -join [char[]](0x633, 0x641, 0x627, 0x631, 0x634)
$scissors = "# ------------------------ >8 ------------------------"
$cases = @(
    , @('reject', 'trailer', "feat: x`n`nCo-Authored-By: A <a@b.c>`n")
    , @('reject', 'trailer, lower case', "feat: x`n`nco-authored-by: A <a@b.c>`n")
    , @('reject', 'footer', "feat: x`n`nGenerated with a tool`n")
    , @('reject', 'link claude.ai', "feat: x`n`nhttps://claude.ai/code/1`n")
    , @('reject', 'link claude.com', "feat: x`n`nhttps://claude.com/claude-code`n")
    , @('reject', 'vendor name', "feat: by Anthropic`n")
    , @('reject', 'tool name', "feat: written by Claude`n")
    , @('reject', 'tool name, lower case', "feat: written by claude`n")
    , @('reject', 'session trailer', "feat: x`n`nClaude-Session: 1`n")
    , @('reject', 'tool name next to the file name', "docs: CLAUDE.md by Claude`n")
    , @('reject', 'tool name after Persian text', "feat: $persian`n`n$persian Claude`n")
    , @('accept', 'file name CLAUDE.md', "docs: update CLAUDE.md`n")
    , @('accept', 'file name CLAUDE.local.md', "docs: move notes to CLAUDE.local.md`n")
    , @('accept', 'path .claude/rules', "chore: path-scoped .claude/rules`n")
    , @('accept', 'branch name', "Merge branch 'chore/claude-workspace-setup'`n")
    , @('accept', 'Persian text', "feat: $persian`n")
    , @('reject', 'attribution in a comment line', "feat: x`n`n# Co-Authored-By: A <a@b.c>`n")
    , @('reject', 'attribution in a ## heading', "feat: x`n`n## Generated with a tool`n")
    , @('accept', '## heading without attribution', "feat: x`n`n## Details`n")
    , @('accept', 'attribution only in the diff of commit -v', "feat: x`n`n$scissors`n+Generated with Claude`n")
)

$results = @(foreach ($case in $cases) {
    $expected, $name, $text = $case
    Set-Message $text
    $before = Get-Head
    git -C $temp commit -q --allow-empty --cleanup=scissors -F $messageFile 2>$null
    $actual = if ((Get-Head) -ne $before) { 'accept' } else { 'reject' }
    [pscustomobject]@{ Result = if ($actual -eq $expected) { 'Pass' } else { 'FAIL' }; Expected = $expected; Actual = $actual; Case = "commit: $name" }
})

# Plain -F: git keeps lines that start with # in the message, so the hook has to check them.
foreach ($case in @(, @('reject', "feat: x`n`n## Generated with a tool`n") + , @('accept', "feat: x`n`n## Details`n"))) {
    Set-Message $case[1]
    $before = Get-Head
    git -C $temp commit -q --allow-empty -F $messageFile 2>$null
    $actual = if ((Get-Head) -ne $before) { 'accept' } else { 'reject' }
    $results += [pscustomobject]@{ Result = if ($actual -eq $case[0]) { 'Pass' } else { 'FAIL' }; Expected = $case[0]; Actual = $actual; Case = "commit -F, no --cleanup: $($case[1] -replace '\n+', ' / ')" }
}

# The editor template of git names the branch and the files in comment lines; that must not be rejected.
git -C $temp checkout -q -b chore/claude-workspace-setup 2>$null
New-Item -ItemType Directory -Force "$temp\.claude\agents" | Out-Null
$editorCases = @(
    , @('accept', 'feat: x', @())
    , @('accept', 'feat: x', @('-v'))
    , @('reject', 'feat: by Claude', @())
    , @('reject', 'feat: by Claude', @('-v'))
)
$number = 0
foreach ($case in $editorCases) {
    $expected, $subject, $options = $case
    $number++
    foreach ($file in 'CLAUDE.md', '.claude\agents\reviewer.md') { [IO.File]::WriteAllText("$temp\$file", "Generated with Claude $number`n") }
    git -C $temp add -A 2>$null
    # The editor keeps a copy of the template, so the test can prove that it contained the branch name.
    $template = "$messageFile.template"
    $env:GIT_EDITOR = "f() { cp `"`$1`" '$($template.Replace('\', '/'))'; sed -i '1s/^/$subject/' `"`$1`"; }; f"
    $before = Get-Head
    git -C $temp commit -q @options 2>$null
    $actual = if ((Get-Head) -ne $before) { 'accept' } else { 'reject' }
    $templateText = if (Test-Path -LiteralPath $template) { [IO.File]::ReadAllText($template); Remove-Item -LiteralPath $template } else { '' }
    $ok = $actual -eq $expected -and $templateText.Contains('# On branch chore/claude-workspace-setup') -and $templateText.Contains('.claude/agents/reviewer.md')
    $results += [pscustomobject]@{ Result = if ($ok) { 'Pass' } else { 'FAIL' }; Expected = $expected; Actual = $actual; Case = "editor, commit $($options): '$subject' above the git template" }
}
$env:GIT_EDITOR = $null
git -C $temp checkout -q master 2>$null

$merges = @(
    , @('reject', 'merge: by Claude')
    , @('accept', 'merge: side branch')
)
foreach ($case in $merges) {
    # The side branch needs a commit of its own for a real merge commit.
    git -C $temp checkout -q side 2>$null; git -C $temp commit -q --allow-empty -m 'side'; git -C $temp checkout -q master 2>$null
    $before = Get-Head
    git -C $temp merge -q --no-ff side -m $case[1] 2>$null
    $actual = if ((Get-Head) -ne $before) { 'accept' } else { 'reject' }
    git -C $temp merge --abort 2>$null
    $results += [pscustomobject]@{ Result = if ($actual -eq $case[0]) { 'Pass' } else { 'FAIL' }; Expected = $case[0]; Actual = $actual; Case = "merge -m '$($case[1])'" }
}

$before = Get-Head
git -C $temp commit -q --amend --allow-empty -m 'feat: by Claude' 2>$null
$actual = if ((Get-Head) -ne $before) { 'accept' } else { 'reject' }
$results += [pscustomobject]@{ Result = if ($actual -eq 'reject') { 'Pass' } else { 'FAIL' }; Expected = 'reject'; Actual = $actual; Case = "commit --amend -m 'feat: by Claude'" }

Remove-Item -Recurse -Force -LiteralPath $temp
Remove-Item -Force -LiteralPath $messageFile
$results | Format-Table -AutoSize | Out-String -Width 150 | Write-Output
$failed = @($results | Where-Object Result -ne 'Pass').Count
Write-Output "$($results.Count - $failed) passed, $failed failed"
exit [int]($failed -gt 0)
