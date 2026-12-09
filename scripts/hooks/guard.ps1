#!/usr/bin/env pwsh
<#
  PreToolUse hook: block genuinely destructive, hard-to-undo actions BEFORE they run.

  This is the only hook in the harness that PREVENTS something. The other two
  warn and fix after the fact. Keep the list tight - it is not a style checker
  and not a substitute for the host's own permission prompts.

  Blocks:
    Bash        - rm -rf of a root/home/glob target, deletion of a build output
                  directory, force-push to a protected or implicit destination,
                  deletion of a protected branch via push (--delete/-d or a
                  `:dst` refspec), git reset --hard to a remote ref, and
                  `git checkout -- .` over a dirty tree, Remove-HomeCluster without
                  -WhatIf, `kind delete cluster`, and docker rm/kill/stop of a kind
                  control-plane container (the live home cluster and its catalog).
    Edit/Write  - writes outside session worktree boundary or inside node_modules,
                  bin, obj, or .git.

  IMPLEMENTATION NOTE - this is the whole reason the hook is PowerShell rather
  than a shell script. The version this was ported from extracted the command
  with grep and sed:

      grep -o '"command"[[:space:]]*:[[:space:]]*"[^"]*"'

  That regex stops at the first quote character, so any command containing an
  escaped quote - which a destructive command can trivially include - truncates
  the extracted string and slips past every pattern below. A guard that can be
  bypassed by quoting is worse than no guard, because it is trusted.
  ConvertFrom-Json parses the payload properly and has no such hole.

  Exit 2 blocks the action and returns the reason to the agent. Exit 0 allows.
  Anything unparseable exits 0: this hook must never wedge the session.

  Under -OutputContract Cursor the same decisions are also written to stdout as
  Cursor's preToolUse JSON, because Cursor treats empty stdout as invalid JSON.
  Every other host reads the exit code alone.
#>

param(
    [ValidateSet('Legacy', 'Cursor')]
    [string]$OutputContract = 'Legacy'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

function Allow {
    # Cursor requires a JSON decision on stdout; empty stdout counts as invalid
    # JSON. Every other host reads the exit code alone, so stay silent there.
    if ($OutputContract -eq 'Cursor') { [Console]::Out.WriteLine('{"permission":"allow"}') }
    exit 0
}

function Deny {
    param([string]$Reason)
    # Write-Host, not Write-Error: with $ErrorActionPreference = 'Stop' a
    # Write-Error throws, unwinding before `exit 2` and returning 1 instead -
    # which most hosts read as "hook crashed", not "action blocked".
    [Console]::Error.WriteLine("guard: BLOCKED - $Reason")
    if ($OutputContract -eq 'Cursor') {
        $message = "guard: BLOCKED - $Reason" | ConvertTo-Json -Compress
        [Console]::Out.WriteLine("{`"permission`":`"deny`",`"agent_message`":$message,`"user_message`":$message}")
    }
    exit 2
}

$raw = [Console]::In.ReadToEnd()
if ([string]::IsNullOrWhiteSpace($raw)) { Allow }

# -InputObject, not a pipeline: under Set-StrictMode the piped form binds the
# automatic $input enumerator and property access on the result then throws.
try { $payload = ConvertFrom-Json -InputObject $raw } catch { Allow }
if (-not $payload) { Allow }

function Get-Prop {
    <# Property access that yields $null instead of throwing under StrictMode. #>
    param($Object, [string[]]$Names)
    if (-not $Object) { return $null }
    $available = @($Object.PSObject.Properties.Name)
    foreach ($name in $Names) {
        if ($available -contains $name) { return $Object.$name }
    }
    return $null
}

function Deny-ProtectedPath {
    param([string]$Path)
    if ([string]::IsNullOrWhiteSpace($Path)) { return }

    $normalized = $Path.Trim() -replace '\\', '/'
    if ($normalized -match '(^|/)(node_modules|bin|obj)(/|$)') {
        Deny "writing into a build output or dependency directory ($Path). Edit the source instead."
    }
    if ($normalized -match '(^|/)\.git(/|$)') {
        Deny 'writing inside .git. Use git commands rather than editing repository internals.'
    }
}

function Get-ApplyPatchPaths {
    param([string]$Command)
    if ([string]::IsNullOrWhiteSpace($Command)) { return @() }

    $paths = [System.Collections.Generic.List[string]]::new()
    foreach ($line in ($Command -split "`r?`n")) {
        if ($line -match '^\*\*\*\s+(?:Add|Update|Delete) File:\s*(.+?)\s*$' -or
            $line -match '^\*\*\*\s+Move to:\s*(.+?)\s*$') {
            [void]$paths.Add($Matches[1])
        }
    }
    return $paths
}

function Resolve-HookPath {
    param([string]$Path, $Payload, $ToolInput)
    try {
        if ([string]::IsNullOrWhiteSpace($Path)) { return $null }

        $cwd = Get-Prop $Payload @('cwd', 'working_directory', 'workingDirectory')
        if (-not $cwd) { $cwd = Get-Prop $ToolInput @('cwd', 'working_directory', 'workingDirectory') }

        if (-not [string]::IsNullOrWhiteSpace($cwd)) {
            $base = [System.IO.Path]::GetFullPath($cwd)
            return [System.IO.Path]::GetFullPath($Path, $base)
        }
        if ([System.IO.Path]::IsPathRooted($Path)) {
            return [System.IO.Path]::GetFullPath($Path)
        }
        return $null
    } catch {
        return $null
    }
}

function Get-WorktreeBoundary {
    param([string]$Cwd)
    try {
        if ([string]::IsNullOrWhiteSpace($Cwd)) { return $null }

        $output = & git -C $Cwd rev-parse --show-toplevel 2>$null
        if ($LASTEXITCODE -ne 0 -or [string]::IsNullOrWhiteSpace("$output")) { return $null }

        $full = [System.IO.Path]::GetFullPath("$output".Trim())
        $normalized = ($full -replace '\\', '/').TrimEnd('/')
        if ([string]::IsNullOrWhiteSpace($normalized)) { return $null }
        return $normalized
    } catch {
        return $null
    }
}

function Get-ArtifactRootForGuard {
    <# Resolve the approved private artifact root the same way the workflow resolver does. #>
    try {
        $override = $env:LAMUFLIX_ARTIFACT_ROOT
        if (-not [string]::IsNullOrWhiteSpace($override)) {
            $raw = $override.Trim()
            if (-not [System.IO.Path]::IsPathRooted($raw)) { return $null }
            if (@(($raw -split '[\\/]') | Where-Object { $_ -eq '..' }).Count -gt 0) { return $null }
            $root = [System.IO.Path]::GetFullPath($raw)
        } else {
            $base = [System.Environment]::GetFolderPath([System.Environment+SpecialFolder]::LocalApplicationData)
            if ([string]::IsNullOrWhiteSpace($base)) { return $null }
            $root = [System.IO.Path]::GetFullPath((Join-Path $base 'LamuFlix/artifacts'))
        }
        return $root
    } catch {
        return $null
    }
}

function Get-ArtifactRepositoryIdForGuard {
    <# Absent, empty or whitespace-only means the default; an invalid slug yields no allowance. #>
    $raw = $env:LAMUFLIX_ARTIFACT_REPOSITORY_ID
    if ([string]::IsNullOrWhiteSpace($raw)) { return 'LamuFlix' }
    $trimmed = $raw.Trim()
    if ($trimmed -notmatch '^[A-Za-z0-9][A-Za-z0-9._-]*$') { return $null }
    return $trimmed
}

function Get-Comparer {
    if ($null -ne $IsWindows) {
        if ($IsWindows) { return [StringComparison]::OrdinalIgnoreCase }
        return [StringComparison]::Ordinal
    }
    return [StringComparison]::OrdinalIgnoreCase
}

function Test-PathInsideDirectory {
    param([string]$Path, [string]$Directory)
    $comparison = Get-Comparer
    $candidate = ($Path -replace '\\', '/').TrimEnd('/')
    $parent = ($Directory -replace '\\', '/').TrimEnd('/')
    if ([string]::IsNullOrWhiteSpace($parent)) { return $false }
    if ([string]::Equals($candidate, $parent, $comparison)) { return $true }
    return $candidate.StartsWith("$parent/", $comparison)
}

function Test-InsideCheckout {
    <# A path inside a checkout is any path under a directory holding .git. #>
    param([string]$Path, [string]$Boundary)
    if (-not [string]::IsNullOrWhiteSpace($Boundary) -and (Test-PathInsideDirectory -Path $Path -Directory $Boundary)) { return $true }
    $current = $Path
    while (-not [string]::IsNullOrWhiteSpace($current)) {
        if (Test-Path -LiteralPath (Join-Path $current '.git')) { return $true }
        $parent = [System.IO.Path]::GetDirectoryName($current)
        if ([string]::IsNullOrEmpty($parent) -or $parent -eq $current) { break }
        $current = $parent
    }
    return $false
}

function Get-HookLinkProbe {
    param([string]$Path)
    try {
        $item = Get-Item -LiteralPath $Path -Force -ErrorAction Stop
    } catch [System.Management.Automation.ItemNotFoundException] {
        return [pscustomobject]@{ Unresolvable = $false; Target = $null }
    } catch {
        return [pscustomobject]@{ Unresolvable = $true; Target = $null }
    }
    $target = $null
    if ($null -ne $item.PSObject.Properties['LinkTarget']) { $target = $item.LinkTarget }
    if ([string]::IsNullOrWhiteSpace($target) -and $null -ne $item.PSObject.Properties['Target']) {
        $raw = $item.Target
        if ($raw) { $target = @($raw)[0] }
    }
    if ([string]::IsNullOrWhiteSpace($target)) { return [pscustomobject]@{ Unresolvable = $false; Target = $null } }
    if (-not [System.IO.Path]::IsPathRooted($target)) {
        $target = Join-Path ([System.IO.Path]::GetDirectoryName($Path)) $target
    }
    return [pscustomobject]@{ Unresolvable = $false; Target = [System.IO.Path]::GetFullPath($target) }
}

function Get-HookPathChain {
    param([string]$Full)
    $root = [System.IO.Path]::GetPathRoot($Full)
    if ([string]::IsNullOrEmpty($root)) { return $null }
    $chain = [System.Collections.Generic.List[string]]::new()
    $chain.Add($root)
    foreach ($segment in ($Full.Substring($root.Length) -split '[\\/]')) {
        if ([string]::IsNullOrEmpty($segment)) { continue }
        $chain.Add($segment)
    }
    return $chain
}

function Resolve-HookLinkChain {
    param([string]$Full, [System.Collections.Generic.HashSet[string]]$Visited)
    try {
        $chain = Get-HookPathChain -Full $Full
        if ($null -eq $chain) { return $null }
        $current = $chain[0]
        for ($index = 1; $index -lt $chain.Count; $index++) {
            $current = Join-Path $current $chain[$index]
            while ($true) {
                $probe = Get-HookLinkProbe -Path $current
                if ($probe.Unresolvable) { return $null }
                if ([string]::IsNullOrWhiteSpace($probe.Target)) { break }
                if (-not $Visited.Add($probe.Target)) { return $null }
                $resolved = Resolve-HookLinkChain -Full $probe.Target -Visited $Visited
                if ([string]::IsNullOrWhiteSpace($resolved)) { return $null }
                $current = $resolved
            }
        }
        return $current
    } catch {
        return $null
    }
}

function Get-EffectiveHookPath {
    param([string]$Path)
    try {
        $full = [System.IO.Path]::GetFullPath($Path)
        $visited = [System.Collections.Generic.HashSet[string]]::new([System.StringComparer]::FromComparison((Get-Comparer)))
        return Resolve-HookLinkChain -Full $full -Visited $visited
    } catch {
        return $null
    }
}

function Test-PrivateTicketPath {
    <#
      The sanctioned narrow allowance: Edit/Write/apply-patch to a normalized path under
      <private-root>/<repository-id>/DEV-###/. Nothing else qualifies - no shell route,
      no blanket allow, no path that resolves into a checkout.
    #>
    param([string]$Path, [string]$Boundary)

    try {
        if ([string]::IsNullOrWhiteSpace($Path)) { return $false }
        $root = Get-ArtifactRootForGuard
        if ([string]::IsNullOrWhiteSpace($root)) { return $false }
        $repositoryId = Get-ArtifactRepositoryIdForGuard
        if ([string]::IsNullOrWhiteSpace($repositoryId)) { return $false }

        if (-not [System.IO.Path]::IsPathRooted($Path)) { return $false }
        $full = [System.IO.Path]::GetFullPath($Path)
        foreach ($segment in ($full -split '[\\/]')) {
            if ($segment -eq '..') { return $false }
        }

        $base = [System.IO.Path]::GetFullPath((Join-Path $root $repositoryId))
        $effective = Get-EffectiveHookPath -Path $full
        if ([string]::IsNullOrWhiteSpace($effective)) { return $false }
        if (-not (Test-PathInsideDirectory -Path $effective -Directory $base)) { return $false }
        if ($effective.Length -le $base.Length) { return $false }

        $relative = [System.IO.Path]::GetRelativePath($base, $effective)
        if ([string]::IsNullOrWhiteSpace($relative) -or $relative.StartsWith('..')) { return $false }
        $segments = @($relative -split '[\\/]')
        if ($segments.Count -lt 1 -or -not ($segments[0] -cmatch '^[A-Z][A-Z0-9]*-[0-9]+$')) { return $false }

        if (Test-InsideCheckout -Path $effective -Boundary $Boundary) { return $false }
        return $true
    } catch {
        return $false
    }
}

function Deny-OutsideBoundary {
    param([string]$Path, [string]$Boundary, $Payload, $ToolInput)
    try {
        if ([string]::IsNullOrWhiteSpace($Boundary)) { return }

        $resolved = Resolve-HookPath $Path $Payload $ToolInput
        if ([string]::IsNullOrWhiteSpace($resolved)) { return }

        $resolved = ($resolved.Trim() -replace '\\', '/')

        $isEqual = [string]::Equals($resolved, $Boundary, (Get-Comparer))
        $isInside = $resolved.StartsWith("$Boundary/", (Get-Comparer))
        if (-not $isEqual -and -not $isInside) {
            if (Test-PrivateTicketPath -Path $resolved -Boundary $Boundary) { return }
            Deny "writing outside the session worktree boundary ($Boundary). Edit files inside your working copy, or write to a validated private ticket directory."
        }
    } catch {
        return
    }
}

function Get-CachedWorktreeBoundary {
    param($Payload, $ToolInput)
    if ($script:WorktreeBoundaryResolved) { return $script:WorktreeBoundary }

    $cwd = Get-Prop $Payload @('cwd', 'working_directory', 'workingDirectory')
    if (-not $cwd) { $cwd = Get-Prop $ToolInput @('cwd', 'working_directory', 'workingDirectory') }
    $script:WorktreeBoundary = Get-WorktreeBoundary $cwd
    $script:WorktreeBoundaryResolved = $true
    return $script:WorktreeBoundary
}

function Split-ShellSegments {
    param([string]$Command)

    $segments = [System.Collections.Generic.List[string]]::new()
    $buffer = [System.Text.StringBuilder]::new()
    $quote = [char]0
    $escaped = $false

    foreach ($character in $Command.ToCharArray()) {
        if ($escaped) {
            [void]$buffer.Append($character)
            $escaped = $false
            continue
        }
        if ($character -eq '\' -and $quote -ne "'") {
            [void]$buffer.Append($character)
            $escaped = $true
            continue
        }
        if ($quote -ne [char]0) {
            [void]$buffer.Append($character)
            if ($character -eq $quote) { $quote = [char]0 }
            continue
        }
        if ($character -in @("'", '"')) {
            $quote = $character
            [void]$buffer.Append($character)
            continue
        }
        if ($character -in @(';', '&', '|', '(', ')', '<', '>', '`', "`r", "`n")) {
            $segment = $buffer.ToString().Trim()
            if ($character -in @('<', '>')) { $segment = $segment -replace '\s+\d+$', '' }
            if ($segment) { $segments.Add($segment) }
            [void]$buffer.Clear()
            continue
        }
        [void]$buffer.Append($character)
    }

    $segment = $buffer.ToString().Trim()
    if ($segment) { $segments.Add($segment) }
    return $segments
}

function Split-ShellWords {
    param([string]$Command)

    $words = [System.Collections.Generic.List[string]]::new()
    $buffer = [System.Text.StringBuilder]::new()
    $quote = [char]0
    $escaped = $false

    foreach ($character in $Command.ToCharArray()) {
        if ($escaped) {
            [void]$buffer.Append($character)
            $escaped = $false
            continue
        }
        if ($character -eq '\' -and $quote -ne "'") {
            $escaped = $true
            continue
        }
        if ($quote -ne [char]0) {
            if ($character -eq $quote) { $quote = [char]0 }
            else { [void]$buffer.Append($character) }
            continue
        }
        if ($character -in @("'", '"')) {
            $quote = $character
            continue
        }
        if ([char]::IsWhiteSpace($character)) {
            if ($buffer.Length -gt 0) {
                $words.Add($buffer.ToString())
                [void]$buffer.Clear()
            }
            continue
        }
        [void]$buffer.Append($character)
    }

    if ($buffer.Length -gt 0) { $words.Add($buffer.ToString()) }
    return $words
}

function Find-GitSubcommandIndex {
    param([string[]]$Words, [int]$GitIndex)

    $globalOptionsWithValues = @('-C', '-c', '--git-dir', '--work-tree', '--namespace', '--config-env', '--exec-path')
    $index = $GitIndex + 1

    while ($index -lt $Words.Count) {
        $word = $Words[$index]
        if ($word -eq '--') {
            $index++
            break
        }
        if ($word -in $globalOptionsWithValues) {
            if (($index + 1) -ge $Words.Count) { return -1 }
            $index += 2
            continue
        }
        if ($word -match '^--(?:git-dir|work-tree|namespace|config-env|exec-path)=') {
            $index++
            continue
        }
        # Any other leading option is a flag. Skipping flags generically keeps
        # this safe when Git adds global flags; only value-taking options need
        # explicit entries above so their argument is not mistaken for a
        # subcommand.
        if ($word.StartsWith('-')) {
            $index++
            continue
        }
        break
    }

    if ($index -ge $Words.Count) { return -1 }
    return $index
}

function Get-UnsafePushReason {
    param([string]$Command)

    $protectedBranches = @('main', 'master', 'develop', 'development', 'qa', 'release', 'production')
    $optionsWithValues = @('--repo', '--receive-pack', '--exec', '--push-option', '-o')

    foreach ($segment in (Split-ShellSegments $Command)) {
        $words = @(Split-ShellWords $segment)
        for ($gitIndex = 0; $gitIndex -lt ($words.Count - 1); $gitIndex++) {
            $gitCommand = ($words[$gitIndex] -replace '\\', '/').Split('/')[-1]
            if ($gitCommand -notin @('git', 'git.exe')) { continue }
            $subcommandIndex = Find-GitSubcommandIndex -Words $words -GitIndex $gitIndex
            if ($subcommandIndex -lt 0 -or $words[$subcommandIndex] -ne 'push') { continue }

            $force = $false
            $delete = $false
            $endOfOptions = $false
            $skipOptionValue = $false
            $repositoryNamed = $false
            $positionals = [System.Collections.Generic.List[string]]::new()

            for ($index = $subcommandIndex + 1; $index -lt $words.Count; $index++) {
                $word = $words[$index]
                if ($skipOptionValue) {
                    $skipOptionValue = $false
                    continue
                }
                if (-not $endOfOptions -and $word -eq '--') {
                    $endOfOptions = $true
                    continue
                }
                if (-not $endOfOptions -and $word.StartsWith('-')) {
                    if ($word -eq '--force' -or $word -match '^--force-with-lease(?:=.*)?$' -or
                        ($word -match '^-[^-]*f[^-]*$' -and $word -notmatch '^-o.+')) {
                        $force = $true
                    }
                    if ($word -eq '--mirror') { $force = $true }
                    # A delete push is as destructive to a protected ref as a
                    # force-push, so it earns the same treatment. Git resolves any
                    # unique prefix of --delete (--de through --delete) to the
                    # option, so match the whole range; --d alone is ambiguous with
                    # --dry-run and rejected by git, and the ^--de... anchor never
                    # matches --dry-run or --no-delete. -d and the clustered short
                    # form (-fd) are matched like -f, with the same -o<value> guard
                    # so `-od` (a push-option) is not mistaken for a delete.
                    if ($word -match '^--de(l(e(t(e)?)?)?)?$' -or
                        ($word -match '^-[^-]*d[^-]*$' -and $word -notmatch '^-o.+')) {
                        $delete = $true
                    }
                    if ($word -eq '--repo') { $repositoryNamed = $true }
                    if ($word -like '--repo=*') { $repositoryNamed = $true }
                    if ($word -in $optionsWithValues) { $skipOptionValue = $true }
                    continue
                }
                $positionals.Add($word)
            }

            $refspecStart = if ($repositoryNamed) { 0 } else { 1 }
            $hasExplicitDestination = $positionals.Count -gt $refspecStart
            $refspecs = if ($hasExplicitDestination) {
                $positionals.GetRange($refspecStart, $positionals.Count - $refspecStart)
            } else {
                [System.Collections.Generic.List[string]]::new()
            }
            if (@($refspecs | Where-Object { $_.StartsWith('+') }).Count -gt 0) { $force = $true }

            # A delete with no explicit ref is rejected by git itself ("--delete
            # doesn't make sense without any refs"), so only the force path - which
            # can still resolve a destination through push.default - needs the
            # implicit-destination guard.
            if ($force -and -not $hasExplicitDestination) {
                return 'force-push has no explicit destination. Name the remote and task ref (for example: origin HEAD:refs/heads/feature/123-fix).'
            }

            foreach ($refspec in $refspecs) {
                $destination = $refspec.TrimStart('+')
                $colon = $destination.LastIndexOf(':')
                $emptySource = $false
                if ($colon -ge 0) {
                    $emptySource = [string]::IsNullOrEmpty($destination.Substring(0, $colon))
                    $destination = $destination.Substring($colon + 1)
                }
                $destination = $destination -replace '^refs/heads/', ''

                # The colon form of a delete (`:main`) has an empty left-hand side,
                # so it is a deletion even with no --delete flag. A --delete flag
                # makes every refspec a deletion regardless of its shape. A refspec
                # that is neither a delete nor a force is a plain (fast-forward)
                # push and stays out of scope, even to a protected branch.
                $refspecIsDelete = $delete -or $emptySource

                if ($destination -in $protectedBranches) {
                    if ($refspecIsDelete) {
                        return 'delete of a protected branch. Delete a merged task branch instead, and let the PR flow retire the ref.'
                    }
                    if ($force) {
                        return 'force-push to a protected branch. Push a task branch and open a PR instead.'
                    }
                }
                if ($destination -in @('HEAD', '@') -or $destination.Contains('*')) {
                    if ($refspecIsDelete) {
                        return 'delete destination is still implicit or spans multiple refs. Name one explicit task branch to delete.'
                    }
                    if ($force) {
                        return 'force-push destination is still implicit or spans multiple refs. Name one explicit task branch destination.'
                    }
                }
            }
        }
    }

    return $null
}

function Get-CommandLeaf {
    param([string]$Word)
    return (($Word -replace '\\', '/').Split('/')[-1]) -replace '(?i)\.(exe|cmd|bat)$', ''
}

function Get-HomeClusterReason {
    <#
    Blocks the three ways an agent can destroy the live kind cluster (and the catalog database that lives in its
    PersistentVolumeClaim): Remove-HomeCluster without -WhatIf, `kind delete cluster`, and removing, killing or
    stopping a kind control-plane container with docker. Incident 2026-11-15: a probe of Remove-HomeCluster.ps1
    -Confirm resolved to the live config via a case-insensitive sibling path and deleted lamuflix-home.

    Only a segment that INVOKES the thing is judged (its command word, or a shell/interpreter that is handed it),
    so `git commit -m "mentions Remove-HomeCluster"` and `echo kind delete cluster` stay allowed. The user runs a
    real removal in their own terminal.
    #>
    param([string]$Command)

    $invokers = @('pwsh', 'powershell', 'cmd', 'bash', 'sh', 'zsh', 'start', 'start-process', 'invoke-expression', 'iex', 'invoke-command', 'icm')
    foreach ($segment in (Split-ShellSegments $Command)) {
        $words = @(Split-ShellWords $segment)
        if ($words.Count -eq 0) { continue }
        # Leaf names come from the raw tokens: Split-ShellWords reads a backslash as an escape and would
        # mangle a Windows path such as F:\tools\kind.exe.
        $rawTokens = @($segment -split '\s+' | Where-Object { $_ })
        $first = Get-CommandLeaf ([string]$rawTokens[0]).Trim('"', "'")
        $second = if ($rawTokens.Count -gt 1) { Get-CommandLeaf ([string]$rawTokens[1]).Trim('"', "'") } else { '' }

        # `. script` dot-sources it, so the script is the second token there; nowhere else.
        $callsRemoveScript = ($first -match '(?i)^Remove-HomeCluster(\.ps1)?$') -or
            (($first -eq '.') -and ($second -match '(?i)^Remove-HomeCluster(\.ps1)?$')) -or
            (($first -in $invokers) -and ($segment -match '(?i)Remove-HomeCluster'))
        if ($callsRemoveScript) {
            $whatIf = $segment -match '(?i)-WhatIf(?![\w-])(?!\s*:\s*(\$false|0|false))'
            if (-not $whatIf) {
                return 'Remove-HomeCluster without -WhatIf deletes the live kind cluster and its catalog database. Run it with -WhatIf, or ask the user to run the real removal in their own terminal.'
            }
        }

        if ($first -ieq 'kind') {
            $rest = @($words | Select-Object -Skip 1)
            if (($rest -contains 'delete') -and (($rest -contains 'cluster') -or ($rest -contains 'clusters'))) {
                return '`kind delete cluster` destroys the live kind cluster and its catalog database. Ask the user to run it in their own terminal.'
            }
        }

        if ($first -ieq 'docker') {
            $rest = @($words | Select-Object -Skip 1 | Where-Object { -not $_.StartsWith('-') })
            if ($rest.Count -gt 0 -and $rest[0] -in @('container', 'ctr')) { $rest = @($rest | Select-Object -Skip 1) }
            if ($rest.Count -gt 1 -and $rest[0] -in @('rm', 'kill', 'stop', 'restart', 'pause') -and
                (@($rest | Select-Object -Skip 1 | Where-Object { $_ -match '(?i)control-plane|kindest' }).Count -gt 0)) {
                return 'removing, killing or stopping a kind control-plane container takes the live cluster down. Ask the user to do it themselves.'
            }
        }
    }
    return $null
}

# Host schemas differ slightly between Cursor and Claude Code; accept either.
$tool = Get-Prop $payload @('tool_name', 'toolName', 'name')
if (-not $tool) { Allow }

# NB: not $input - that is a reserved automatic variable, and assigning to it
# silently yields the pipeline enumerator rather than the value assigned.
$toolInput = Get-Prop $payload @('tool_input', 'toolInput', 'input', 'arguments')
$script:WorktreeBoundary = $null
$script:WorktreeBoundaryResolved = $false

switch -Regex ($tool) {

    '^Bash$|^Shell$|^run_terminal_cmd$' {
        $cmd = Get-Prop $toolInput @('command', 'cmd')
        if ([string]::IsNullOrWhiteSpace($cmd)) { Allow }

        # rm -rf aimed at filesystem root, home, or a bare glob.
        if ($cmd -match 'rm\s+(-[a-zA-Z]*[rf][a-zA-Z]*\s+)+(-[a-zA-Z]+\s+)*(/\s*$|/\*|~|\$HOME|\*\s*$)') {
            Deny 'recursive force-delete of a root, home, or glob target. Delete a specific subpath instead.'
        }

        # Recursively deleting dependency or build output. These are often
        # partly root-owned in containers, so a half-finished rm leaves a
        # workspace that neither rebuilds nor cleans.
        if ($cmd -match 'rm\s+-[a-zA-Z]*r[a-zA-Z]*\s+.*(node_modules|[\\/](bin|obj)([\\/]|\s|$))') {
            Deny 'recursive delete of node_modules/bin/obj. Use `dotnet clean` or a fresh restore instead.'
        }

        # Force pushes must expose their destination instead of resolving it
        # through branch upstream + push.default. Lease protection reduces the
        # race window but does not make an implicit or protected ref safe. A
        # delete push to a protected branch is caught by the same parser: it is
        # every bit as destructive to the ref as a force-push.
        $unsafePush = Get-UnsafePushReason $cmd
        if ($unsafePush) { Deny $unsafePush }

        # The live home cluster holds the catalog database in its PVC; deleting the cluster destroys it.
        $homeClusterRisk = Get-HomeClusterReason $cmd
        if ($homeClusterRisk) { Deny $homeClusterRisk }

        # Hard reset to a remote ref silently discards local commits.
        if ($cmd -match 'git\s+reset\s+--hard\s+(origin|upstream)/') {
            Deny 'git reset --hard to a remote ref discards local commits irreversibly. Confirm intent and run it yourself.'
        }

        # Wholesale discard of working-tree changes.
        if ($cmd -match 'git\s+checkout\s+--\s+\.\s*$' -or $cmd -match 'git\s+restore\s+(--\s+)?\.\s*$') {
            Deny 'discarding all working-tree changes. Restore specific paths instead.'
        }

        Allow
    }

    '^(Edit|Write|MultiEdit|create_file|edit_file|search_replace)$' {
        $file = Get-Prop $toolInput @('file_path', 'filePath', 'path', 'target_file')
        if ([string]::IsNullOrWhiteSpace($file)) { Allow }
        $boundary = Get-CachedWorktreeBoundary $payload $toolInput
        Deny-OutsideBoundary $file $boundary $payload $toolInput
        Deny-ProtectedPath $file
        Allow
    }

    '^apply_patch$' {
        $cmd = Get-Prop $toolInput @('command', 'cmd')
        $boundary = Get-CachedWorktreeBoundary $payload $toolInput
        foreach ($file in (Get-ApplyPatchPaths $cmd)) {
            Deny-OutsideBoundary $file $boundary $payload $toolInput
            Deny-ProtectedPath $file
        }
        Allow
    }

    default { Allow }
}
