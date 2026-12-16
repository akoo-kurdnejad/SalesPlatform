# Tests .claude/hooks/allow-review-commands.ps1 with sample hook input. Nothing is executed: the samples are only text.
# Run: powershell -NoProfile -ExecutionPolicy Bypass -File .claude/hooks/tests/Test-AllowReviewCommands.ps1

$ErrorActionPreference = 'Continue'    # the hook writes to stderr when it blocks
$hook = (Resolve-Path "$PSScriptRoot\..\allow-review-commands.ps1").Path
$block = 2
$allow = 0
$cases = @(
    , @($allow, 'git status --short --untracked-files=all')
    , @($allow, 'git diff --merge-base master')
    , @($allow, 'git diff --merge-base master -- src/Services .claude/hooks/block-dangerous.ps1')
    , @($allow, 'git diff --stat --ignore-space-at-eol --merge-base master')
    , @($allow, 'git diff HEAD~1 HEAD^ -- CLAUDE.md')
    , @($allow, 'git log --oneline master..HEAD')
    , @($allow, 'git log -p -n 3 --format=fuller')
    , @($allow, 'git log HEAD@')
    , @($allow, 'dotnet build SalesPlatform.slnx')
    , @($allow, 'dotnet build SalesPlatform.slnx --no-restore -c Release')
    , @($allow, 'dotnet test SalesPlatform.slnx --no-build --filter FullyQualifiedName~Framework.')
    # Quotes, braces and other characters that the shell would interpret
    , @($block, 'git diff "''" ; rm -rf src ; echo "''"')
    , @($block, "git diff '`"' ; rm -rf src ; echo '`"'")
    , @($block, 'git diff -- "docs/a b.md"')
    , @($block, 'git diff \-\-output=x.txt')
    , @($block, 'git diff --{output=CLAUDE.md,stat}')
    , @($block, 'dotnet build {-t:Clean,-p:X=1}')
    , @($block, 'git diff $HOME')
    , @($block, 'git diff *.md')
    , @($block, 'git diff;rm x')
    , @($block, 'git diff&rm x')
    , @($block, "git status`n")
    , @($block, "git status`r`nrm x")
    , @($block, "git`tstatus")
    # git options that write, run programs or read outside the repository, with abbreviations
    , @($block, 'git diff --output x.txt')
    , @($block, 'git diff --outp=x.txt')
    , @($block, 'git log --output=x.txt')
    , @($block, 'git log --ext-diff')
    , @($block, 'git diff --textconv')
    , @($block, 'git diff --no-index /dev/null D:/some/file')
    , @($block, 'git diff --no-ind a b')
    , @($block, 'git diff /dev/null D:/some/file')
    , @($block, 'git diff CLAUDE.md ../other/file')
    , @($block, 'git diff CLAUDE.md docs/../../other/file')
    , @($block, 'git diff CLAUDE.md ~/file')
    , @($block, 'git diff -- CLAUDE.md --no-index')
    , @($block, 'git diff -c')
    , @($block, 'git -C .. diff')
    , @($block, 'git --exec-path=x diff')
    , @($block, 'PAGER=x git diff')
    # dotnet
    , @($block, 'dotnet build "-bl:CLAUDE.md"')
    , @($block, 'dotnet build SalesPlatform.slnx -bl:CLAUDE.md')
    , @($block, 'dotnet build SalesPlatform.slnx /bl:CLAUDE.md')
    , @($block, 'dotnet build SalesPlatform.slnx -logger:x.dll')
    , @($block, 'dotnet test SalesPlatform.slnx --results-directory src')
    , @($block, 'dotnet test SalesPlatform.slnx --artifacts-path src')
    , @($block, 'dotnet test SalesPlatform.slnx --filter @args.rsp')
    , @($block, 'dotnet test SalesPlatform.slnx --filter --output')
    , @($block, 'dotnet test SalesPlatform.slnx --filter')
    , @($block, 'dotnet build SalesPlatform.slnx --filter X')
    , @($block, 'dotnet build SalesPlatform.slnx -c ../../x')
    , @($block, 'dotnet build SalesPlatform.slnx @args.rsp')
    , @($block, 'dotnet build')
    , @($block, 'dotnet build other.csproj')
    , @($block, 'dotnet build SalesPlatform.slnx other.csproj')
    , @($block, 'touch x.txt')
    , @($block, 'git commit -m x')
    , @($block, 'git checkout -- .')
    , @($block, 'git stash')
    , @($block, 'git -c core.pager=x diff')
    , @($block, 'git diff --output=x.txt')
    , @($block, 'git diff "--output=x.txt"')
    , @($block, 'git diff --ext-diff')
    , @($block, 'git diff > x.txt')
    , @($block, 'git diff | tee x.txt')
    , @($block, 'git status && rm -rf src')
    , @($block, "git status`nrm -rf src")
    , @($block, 'git log "$(rm -rf src)"')
    , @($block, 'git log `rm x`')
    , @($block, 'dotnet run --project x')
    , @($block, 'dotnet ef database update')
    , @($block, 'dotnet build -o out')
    , @($block, 'dotnet build -t:Clean')
    , @($block, 'dotnet build "-p:X=1"')
    , @($block, 'dotnet test @args.rsp')
    , @($block, 'sed -i s/a/b/ file')
    , @($block, 'echo x')
    , @($block, '')
)
$results = @(foreach ($case in $cases) {
    @{ tool_name = 'Bash'; tool_input = @{ command = $case[1] } } | ConvertTo-Json -Compress |
        powershell.exe -NoProfile -ExecutionPolicy Bypass -File $hook 2>$null
    [pscustomobject]@{ Result = if ($LASTEXITCODE -eq $case[0]) { 'Pass' } else { 'FAIL' }; Expected = $case[0]; Actual = $LASTEXITCODE; Sample = $case[1] -replace '\r?\n', ' / ' }
})
'{ not json' | powershell.exe -NoProfile -ExecutionPolicy Bypass -File $hook 2>$null
$results += [pscustomobject]@{ Result = if ($LASTEXITCODE -eq $block) { 'Pass' } else { 'FAIL' }; Expected = $block; Actual = $LASTEXITCODE; Sample = '<invalid JSON fails closed>' }

$results | Format-Table -AutoSize | Out-String -Width 150 | Write-Output
$failed = @($results | Where-Object Result -ne 'Pass').Count
Write-Output "$($results.Count - $failed) passed, $failed failed"
exit [int]($failed -gt 0)
