# Tests .claude/hooks/block-dangerous.ps1 with sample hook input. Nothing is executed: the samples are only text.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-BlockDangerous.ps1
# The hook is started with the command and args from .claude/settings.json, so the wiring is tested too.

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path "$PSScriptRoot\..\..\..").Path
$settings = Get-Content "$root\.claude\settings.json" -Raw | ConvertFrom-Json
$entry = $settings.hooks.PreToolUse[0]
$hook = $entry.hooks[0]
$hookArguments = ($hook.args | ForEach-Object { '"' + $_.Replace('${CLAUDE_PROJECT_DIR}', $root) + '"' }) -join ' '

function Invoke-Hook([string] $InputText) {
    $start = New-Object System.Diagnostics.ProcessStartInfo $hook.command, $hookArguments
    $start.UseShellExecute = $false
    $start.RedirectStandardInput = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($start)
    $bytes = [System.Text.Encoding]::UTF8.GetBytes($InputText)
    $process.StandardInput.BaseStream.Write($bytes, 0, $bytes.Length)
    $process.StandardInput.Close()
    $errorText = $process.StandardError.ReadToEnd()
    $outputText = $process.StandardOutput.ReadToEnd()
    $process.WaitForExit()
    [pscustomobject]@{ ExitCode = $process.ExitCode; Error = $errorText.Trim(); Output = $outputText.Trim() }
}

# Two empty repositories, because "git push --force" without a refspec depends on the current branch.
$temp = Join-Path ([IO.Path]::GetTempPath()) "hook-tests-$([guid]::NewGuid().ToString('N'))"
$onMaster = "$temp\on-master"
$onFeature = "$temp\on-feature"
git init -q -b master $onMaster
git init -q -b feature/x $onFeature
# On master, with a second branch that really exists (git checkout <branch> versus git checkout <file>).
git -C $onMaster -c user.name=Test -c user.email=test@example.com -c core.hooksPath=/dev/null -c commit.gpgsign=false commit -q --allow-empty -m 'initial'
git -C $onMaster branch feature/y
[IO.File]::WriteAllText("$onFeature\bad-message.txt", "feat: x`n`nCo-Authored-By: Someone <a@b.c>`n")
[IO.File]::WriteAllText("$onFeature\good-message.txt", "feat: x`n")
[IO.File]::WriteAllText("$onFeature\heading-message.txt", "feat: x`n`n## Generated with a tool`n")
[IO.File]::WriteAllText("$onFeature\scissors-message.txt", "feat: x`n# ------------------------ >8 ------------------------`n+Generated with a tool`n")
$onFeatureBash = $onFeature.Replace('\', '/')

$B = 'Bash'
$P = 'PowerShell'
$block = 2
$allow = 0
$cases = @(
    # a) attribution in commit, merge and tag messages
    , @($block, $B, "git commit -m 'feat: x' -m 'Co-Authored-By: Someone <a@b.c>'")
    , @($block, $B, 'git commit -am "feat: x Generated with a tool"')
    , @($block, $B, 'git commit -m "see https://claude.ai/code"')
    , @($block, $B, 'git commit -m "see https://claude.com/claude-code"')
    , @($block, $B, 'git commit --message="feat: by Anthropic"')
    , @($block, $B, 'git commit -m "feat: written by Claude"')
    , @($block, $B, 'git commit -m "feat: written by claude"')
    , @($block, $B, 'git commit -m "docs: CLAUDE.md, written by Claude"')
    , @($block, $B, 'git commit --amend -m "feat: x (Claude Code)"')
    , @($block, $B, 'git commit -m "feat: x" --trailer "Co-authored-by: A <a@b.c>"')
    , @($block, $B, "git add -A && git commit -m `"`$(cat <<'EOF'`nfeat: don't break`n`nCo-Authored-By: A <a@b.c>`nEOF`n)`"")
    , @($block, $B, "git commit -F - <<'EOF'`nfeat: x`n`nGenerated with X`nEOF")
    , @($block, $B, 'git commit -F bad-message.txt')
    , @($block, $B, 'git commit -F bad-message.txt>commit.log')
    , @($block, $B, 'git commit -F heading-message.txt')
    , @($allow, $B, 'git commit --cleanup=scissors -F scissors-message.txt')
    , @($block, $P, "git commit -m @'`nfeat: x`n`nCo-Authored-By: A <a@b.c>`n'@")
    , @($block, $P, '& "C:\Program Files\Git\cmd\git.exe" commit -m "by Claude"')
    , @($block, $B, 'git -C /d/repo -c user.name=x commit -m "by Claude"')
    , @($block, $B, 'git merge --no-ff feature/x -m "merge: by Claude"')
    , @($block, $B, 'git tag -a v1 -m "release by Claude"')
    , @($block, $B, 'bash -c "git commit -m ''by Claude''"')
    , @($allow, $B, 'git commit -m "docs: update CLAUDE.md"')
    , @($allow, $B, 'git commit -m "docs: move notes to CLAUDE.local.md and tidy CLAUDE.md"')
    , @($allow, $B, 'git commit -m "chore: path-scoped .claude/rules"')
    , @($allow, $B, 'git merge --no-ff chore/claude-workspace-setup -m "Merge branch ''chore/claude-workspace-setup''"')
    , @($allow, $B, 'git commit --amend --no-edit')
    , @($allow, $B, 'git commit -F good-message.txt')
    , @($allow, $P, "git commit -m @'`nfeat: x`n`nbody with `"quotes`" and don't`n'@")
    , @($allow, $B, 'git tag v1.0.0')
    , @($allow, $B, 'git log --grep "Co-Authored-By"')
    , @($allow, $B, 'grep -rn Anthropic docs; git commit -m "docs: x"')
    # b) force push to master
    , @($block, $B, 'git push --force origin master')
    , @($block, $B, 'git push origin master -f')
    , @($block, $B, 'git push -uf origin master')
    , @($block, $B, 'git push --force-with-lease origin master')
    , @($block, $B, 'git push --force-with-lease=master:abc123 origin master')
    , @($block, $B, 'git push --force origin HEAD:master')
    , @($block, $B, 'git push --force origin feature/x:refs/heads/master')
    , @($block, $B, 'git push origin +master')
    , @($block, $B, 'git push --force --all origin')
    , @($block, $B, 'git push --force', $onMaster)
    , @($block, $P, 'git push -f origin HEAD', $onMaster)
    , @($block, $B, 'git checkout master && git push --force')
    , @($block, $B, 'git fetch; git push --force origin master 2>&1 | tail -3')
    , @($block, $B, 'git push --force origin master>push.log')
    , @($block, $B, 'git push --force origin master>>push.log')
    , @($block, $B, 'git push --force origin master2>push.log master')
    , @($block, $B, 'git push --force origin master 2>/dev/null')
    , @($block, $B, 'git push --force>push.log origin master')
    , @($block, $B, 'git push>push.log 2>&1 --force origin master')
    , @($block, $B, 'git push --force origin master&>push.log')
    , @($block, $B, 'git push --force origin master<input.txt')
    , @($block, $B, 'git push --force origin master|tee push.log')
    , @($block, $B, 'git push --force origin master||echo failed')
    , @($block, $B, 'git push --force origin master&&echo done')
    , @($block, $B, 'git push --force origin master;echo done')
    , @($block, $B, 'git push --force origin master&')
    , @($block, $B, 'git fetch&&git push --force origin master')
    , @($block, $B, 'git fetch||git push --force origin master')
    , @($block, $B, 'git fetch;git push --force origin master')
    , @($block, $B, 'echo y|git push --force origin master')
    , @($block, $B, '(git push --force origin master)')
    , @($block, $B, 'echo x>log&&git push --force origin master')
    , @($block, $P, 'git push --force origin master>push.log')
    , @($block, $P, 'git push --force origin master *>push.log')
    , @($block, $P, 'git fetch;git push --force origin master|Out-Null')
    , @($block, $P, 'if ($?) {git push --force origin master}')
    , @($block, $P, 'if ($?) { git push --force origin master}')
    , @($block, $P, 'if ($?){git push --force origin master}else{echo x}')
    , @($block, $P, 'try { docker volume prune -f } catch {}')
    , @($block, $P, 'git push --force ${remote} master')
    , @($allow, $P, 'if ($?) {git push --force origin feature/x}')
    , @($allow, $P, 'git push --force origin feature/x *>push.log')
    , @($allow, $P, 'git stash show stash@{0}; git log "@{u}.."')
    , @($allow, $B, 'git push --force origin master2>push.log')
    , @($block, $B, 'git checkout README.md && git push --force', $onMaster)
    , @($block, $B, 'git checkout feature/y README.md && git push --force', $onMaster)
    , @($allow, $B, 'git checkout -q feature/y 2>/dev/null && git push --force', $onMaster)
    , @($allow, $B, 'git checkout -b feature/z && git push --force', $onMaster)
    , @($allow, $B, 'git push --force origin feature/x>master')
    , @($allow, $B, 'git push origin master>push.log')
    , @($allow, $B, 'echo "git push --force origin master>push.log"')
    , @($allow, $B, 'git push -u origin feature/x')
    , @($allow, $B, 'git push origin master')
    , @($allow, $B, 'git push --force-with-lease origin feature/x')
    , @($allow, $B, 'git push --force origin feature/master-data')
    , @($allow, $B, 'git push --force')
    , @($allow, $B, 'echo "never run git push --force origin master"')
    , @($allow, $B, "cat > notes.md <<'EOF'`ngit push --force origin master`ndocker volume prune`nEOF")
    , @($allow, $P, "Set-Content notes.md @'`ngit push --force origin master`n'@")
    # c) docker volumes
    , @($block, $B, 'docker volume rm deploy_postgres-data')
    , @($block, $B, 'docker volume prune -f')
    , @($block, $B, 'docker compose down -v')
    , @($block, $P, 'docker compose -f deploy/docker-compose.yml down --volumes')
    , @($block, $B, 'docker-compose down --remove-orphans -v')
    , @($block, $B, 'cd deploy && docker compose down -v')
    , @($allow, $B, 'docker volume ls')
    , @($allow, $B, 'docker volume inspect deploy_postgres-data')
    , @($allow, $B, 'docker compose -f deploy/docker-compose.yml down')
    , @($allow, $B, 'docker compose -f deploy/docker-compose.yml up -d')
    , @($allow, $B, 'docker run --rm -v data:/data alpine ls')
    # d) database drop
    , @($block, $B, 'dotnet ef database drop')
    , @($block, $P, 'dotnet ef database drop --force -p src/Services/Ordering/Infrastructure/Ordering.DataAccess')
    , @($block, $B, 'dotnet tool run dotnet-ef database drop')
    , @($allow, $B, 'dotnet ef migrations add DropLegacyColumn -o Migrations')
    , @($allow, $B, 'dotnet ef database update')
    , @($allow, $B, 'dotnet build SalesPlatform.slnx')
    # e) printing user-secrets
    , @($block, $B, 'dotnet user-secrets list --project src/Services/Ordering/EndPoints/Ordering.WebApi')
    , @($block, $B, 'dotnet user-secrets --project src/Services/Ordering/EndPoints/Ordering.WebApi list')
    , @($block, $P, 'dotnet user-secrets list --json|Out-String')
    , @($block, $B, 'cd src && dotnet user-secrets list>out.txt')
    , @($allow, $B, 'dotnet user-secrets set "Some:Key" list')
    , @($allow, $B, 'dotnet user-secrets init')
    , @($allow, $B, 'echo "dotnet user-secrets list"')
)

$results = foreach ($case in $cases) {
    $expected, $tool, $command, $directory = $case
    if (-not $directory) { $directory = $onFeature }
    $json = @{ hook_event_name = 'PreToolUse'; tool_name = $tool; cwd = $directory; tool_input = @{ command = $command } } | ConvertTo-Json -Compress
    $run = Invoke-Hook $json
    # A block must explain itself on stderr; an allowed command must stay silent.
    $ok = $run.ExitCode -eq $expected -and -not $run.Output -and ($run.Error -like 'BLOCKED*') -eq ($expected -eq $block) -and
        ($expected -eq $block -or -not $run.Error)
    [pscustomobject]@{ Result = if ($ok) { 'Pass' } else { 'FAIL' }; Expected = $expected; Actual = $run.ExitCode; Tool = $tool; Sample = $command -replace '\s*\n\s*', ' / ' }
}

# Fail-open: bad input never blocks, but leaves a warning. Input without a command is simply not our business.
$failOpen = @(
    , @('invalid JSON', '{ not json', $true)
    , @('empty input', '', $true)
    , @('no tool_input', '{"tool_name":"Bash"}', $false)
)
$results += foreach ($case in $failOpen) {
    $run = Invoke-Hook $case[1]
    $ok = $run.ExitCode -eq 0 -and -not $run.Output -and ($run.Error -like 'WARNING*') -eq $case[2]
    [pscustomobject]@{ Result = if ($ok) { 'Pass' } else { 'FAIL' }; Expected = 0; Actual = $run.ExitCode; Tool = '-'; Sample = "<$($case[0])>" }
}

$wired = 'Bash' -match "^($($entry.matcher))$" -and 'PowerShell' -match "^($($entry.matcher))$"
$results += [pscustomobject]@{ Result = if ($wired) { 'Pass' } else { 'FAIL' }; Expected = '-'; Actual = '-'; Tool = '-'; Sample = "<settings.json matcher covers both tools: $($entry.matcher)>" }

Remove-Item -Recurse -Force -LiteralPath $temp
$results | Format-Table -AutoSize | Out-String -Width 170 | Write-Output
$failed = @($results | Where-Object Result -ne 'Pass').Count
Write-Output "$($results.Count - $failed) passed, $failed failed"
exit [int]($failed -gt 0)
