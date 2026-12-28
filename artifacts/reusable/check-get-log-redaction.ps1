param([string]$RepositoryRoot)
$ErrorActionPreference = 'Stop'
$root = if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) {
    (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path
}
else {
    (Resolve-Path -LiteralPath $RepositoryRoot).Path
}
$sharedHelperPath = [IO.Path]::GetFullPath((Join-Path $root 'scripts/VerificationLogRedaction.ps1'))

$runners = @(
    @{ Name = 'verify-get-queries'; RelativePath = 'artifacts/reusable/verify-get-queries.ps1' },
    @{ Name = 'verify-persistence'; RelativePath = 'scripts/verify-persistence.ps1' },
    @{ Name = 'verify-inventory-queries'; RelativePath = 'artifacts/reusable/verify-inventory-queries.ps1' }
)

$cases = @(
    @{ Name = 'SimplePassword'; Line = 'Password=syntheticSimple;Database=synthetic'; Fragments = @('syntheticSimple') },
    @{ Name = 'DoubleQuotedSpaces'; Line = 'Password="syntheticAlpha syntheticBeta";Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'DoubleQuotedSemicolon'; Line = 'Password="syntheticAlpha;syntheticBeta";Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'SingleQuotedSpaces'; Line = "Password='syntheticAlpha syntheticBeta';Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'DoubleQuotedEscape'; Line = 'Password="syntheticAlpha""syntheticBeta;syntheticGamma";Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta','syntheticGamma') },
    @{ Name = 'SingleQuotedEscape'; Line = "Password='syntheticAlpha''syntheticBeta;syntheticGamma';Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta','syntheticGamma') },
    @{ Name = 'UnterminatedQuote'; Line = 'Password="syntheticAlpha syntheticBeta;Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'CaseAndWhitespace'; Line = 'PASSWORD = "syntheticAlpha syntheticBeta";Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'QuotedUsername'; Line = 'Username="syntheticOwner syntheticSurname";Database=synthetic'; Fragments = @('syntheticOwner','syntheticSurname') },
    @{ Name = 'MixedCaseSingleQuotedUsername'; Line = "UserName = 'syntheticOwner syntheticSurname';Database=synthetic"; Fragments = @('syntheticOwner','syntheticSurname') },
    @{ Name = 'AdminConnection'; Line = 'BREWBOT_TEST_ADMIN_CONNECTION: Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AdminConnectionEqual'; Line = 'BREWBOT_TEST_ADMIN_CONNECTION=Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'ReadConnection'; Line = 'BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'ReadConnectionColon'; Line = 'BREWBOT_TEST_READ_CONNECTION: Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'RuntimeConnection'; Line = 'BREWBOT_TEST_RUNTIME_CONNECTION=Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'RuntimeConnectionColon'; Line = 'BREWBOT_TEST_RUNTIME_CONNECTION: Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'ReadConnectionMultiline'; Line = "BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AdminConnectionMultiline'; Line = "BREWBOT_TEST_ADMIN_CONNECTION=Host=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'RuntimeConnectionMultiline'; Line = "BREWBOT_TEST_RUNTIME_CONNECTION=Host=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'WrappedConnectionValueAndSafeNextLine'; Line = "BREWBOT_TEST_READ_CONNECTION=`nHost=synthetic;Password=syntheticWrapped`nnormal diagnostic: safe_after=1"; Fragments = @('syntheticWrapped'); MustContain = @('normal diagnostic: safe_after=1') },
    @{ Name = 'WrappedQuotedMultilineConnectionAndSafeNextLine'; Line = "BREWBOT_TEST_ADMIN_CONNECTION:`nHost=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`"`nnormal diagnostic: safe_after=2"; Fragments = @('syntheticAlpha','syntheticBeta'); MustContain = @('normal diagnostic: safe_after=2') },
    @{ Name = 'MultilineCredentialAndSafeNextLine'; Line = "Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic`nnormal diagnostic: safe_after=3"; Fragments = @('syntheticAlpha','syntheticBeta'); MustContain = @('Database=synthetic','normal diagnostic: safe_after=3') },
    @{ Name = 'AmbiguousQuotedPasswordSuffix'; Line = 'Password="syntheticAlpha"syntheticBeta;Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AmbiguousQuotedUsernameSuffix'; Line = 'Username="syntheticAlpha"syntheticBeta;Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AmbiguousMultilineQuotedSuffix'; Line = "Password=`"syntheticAlpha`nsyntheticBeta`"syntheticGamma;Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta','syntheticGamma') },
    @{ Name = 'MultilineTwoFieldsControl'; Line = "Password=`"syntheticAlpha`nsyntheticBeta`";Username=`"syntheticOwner syntheticSurname`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta','syntheticOwner','syntheticSurname'); MustContain = @('Database=synthetic') },
    @{ Name = 'PasswordBeforeReadSetting'; Line = 'Password=syntheticAlpha; BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password=syntheticBeta'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'UsernameBeforeAdminSetting'; Line = 'Username=syntheticOwner; BREWBOT_TEST_ADMIN_CONNECTION=Host=synthetic;Password=syntheticBeta'; Fragments = @('syntheticOwner','syntheticBeta') },
    @{ Name = 'TwoCredentialsBeforeRuntimeSetting'; Line = 'Password=syntheticAlpha;Username="syntheticOwner syntheticSurname"; BREWBOT_TEST_RUNTIME_CONNECTION=Host=synthetic;Password="syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta','syntheticOwner','syntheticSurname') },
    @{ Name = 'NamedTokenInsideMultilineCredential'; Line = "Password=`"syntheticAlpha BREWBOT_TEST_READ_CONNECTION=syntheticValue`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticValue','syntheticBeta') },
    @{ Name = 'BenignDiagnostic'; Line = 'normal diagnostic: count=12 elapsed=0.8s'; Fragments = @() }
)

function Test-DotSourcePointsToSharedHelper {
    param(
        [Management.Automation.Language.ScriptBlockAst]$Ast,
        [string]$RunnerPath,
        [string]$RepoRootPath,
        [string]$ExpectedHelperPath
    )
    $runnerDir = Split-Path -Parent $RunnerPath
    $dotCommands = $Ast.FindAll({
        param($node)
        $node -is [Management.Automation.Language.CommandAst] -and
        $node.InvocationOperator -eq [Management.Automation.Language.TokenKind]::Dot
    }, $true)

    foreach ($cmd in $dotCommands) {
        $text = $cmd.Extent.Text
        if ($text -notmatch 'VerificationLogRedaction\.ps1') { continue }
        # Check relative resolution via $PSScriptRoot or $repoRoot without executing top-level runner code
        $candidate = $null
        if ($text -match "Join-Path\s+\`$PSScriptRoot\s+'([^']+)'") {
            $candidate = [IO.Path]::GetFullPath((Join-Path $runnerDir $Matches[1]))
        }
        elseif ($text -match "Join-Path\s+\`$repoRoot\s+'([^']+)'") {
            $candidate = [IO.Path]::GetFullPath((Join-Path $RepoRootPath $Matches[1]))
        }
        if ($null -ne $candidate -and [string]::Equals($candidate, $ExpectedHelperPath, [StringComparison]::OrdinalIgnoreCase)) {
            return $true
        }
    }
    return $false
}

function Invoke-RedactionSuite {
    param(
        [string]$RunnerName,
        [scriptblock]$LoaderBlock,
        [string]$LogPath,
        [string]$MissingPath,
        [array]$TestCases
    )
    $result = & {
        $suitePassed = 0
        $suiteFailed = 0
        $messages = New-Object System.Collections.Generic.List[string]
        . $LoaderBlock
        foreach ($case in $TestCases) {
            [IO.File]::WriteAllText($LogPath, $case.Line)
            $output = @(Write-RedactedLog $LogPath) -join "`n"
            $leaked = @($case.Fragments | Where-Object { $output.Contains($_) }).Count -gt 0
            $matches = -not $leaked
            if ($case.Name -eq 'BenignDiagnostic') {
                $matches = $matches -and ($output -eq $case.Line)
            }
            else {
                $matches = $matches -and $output.Contains('[REDACTED]')
                if ($case.ContainsKey('MustContain')) {
                    foreach ($required in $case.MustContain) {
                        $matches = $matches -and $output.Contains($required)
                    }
                }
            }
            if ($matches) {
                $suitePassed++
            }
            else {
                $suiteFailed++
                [void]$messages.Add("FAIL [$RunnerName] $($case.Name): synthetic credential or diagnostic assertion failed")
            }
        }

        # Missing-file handling: must succeed with empty output
        $missingOut = @(Write-RedactedLog $MissingPath)
        if ($missingOut.Count -eq 0) {
            $suitePassed++
        }
        else {
            $suiteFailed++
            [void]$messages.Add("FAIL [$RunnerName] MissingFile: expected empty output for missing log path")
        }

        return @{ Passed = $suitePassed; Failed = $suiteFailed; Messages = $messages.ToArray() }
    }
    foreach ($msg in $result.Messages) {
        Write-Output $msg
    }
    return $result
}

$owned = Join-Path $root ('.artifacts/get-verification/redaction-tests/' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $owned -Force | Out-Null
$path = Join-Path $owned 'synthetic.log'
$missingPath = Join-Path $owned 'does-not-exist.log'

$totalPassed = 0
$totalFailed = 0
$wiringPassed = 0
$wiringFailed = 0

try {
    $sharedHelperExists = Test-Path -LiteralPath $sharedHelperPath
    if ($sharedHelperExists) {
        $sharedTokens = $null
        $sharedErrors = $null
        $sharedAst = [Management.Automation.Language.Parser]::ParseFile($sharedHelperPath, [ref]$sharedTokens, [ref]$sharedErrors)
        if ($sharedErrors.Count -ne 0) {
            $wiringFailed++
            Write-Output 'FAIL [shared] ParseError: scripts/VerificationLogRedaction.ps1 failed to parse'
        }
        else {
            $sharedFn = $sharedAst.Find({
                param($node)
                $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Write-RedactedLog'
            }, $true)
            if ($null -eq $sharedFn) {
                $wiringFailed++
                Write-Output 'FAIL [shared] MissingFunction: Write-RedactedLog not found in scripts/VerificationLogRedaction.ps1'
            }
            else {
                $wiringPassed++
                Write-Output 'PASS [shared] scripts/VerificationLogRedaction.ps1 parsed and defines Write-RedactedLog'
            }
        }
    }
    else {
        $wiringFailed++
        Write-Output 'FAIL [shared] MissingHelper: scripts/VerificationLogRedaction.ps1 does not exist'
    }

    foreach ($runner in $runners) {
        $runnerPath = [IO.Path]::GetFullPath((Join-Path $root $runner.RelativePath))
        $tokens = $null
        $parseErrors = $null
        $ast = [Management.Automation.Language.Parser]::ParseFile($runnerPath, [ref]$tokens, [ref]$parseErrors)
        if ($parseErrors.Count -ne 0) {
            $wiringFailed++
            Write-Output ("FAIL [$($runner.Name)] ParseError: runner script failed to parse")
            continue
        }

        $localFn = $ast.Find({
            param($node)
            $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Write-RedactedLog'
        }, $true)

        $dotSourcedShared = Test-DotSourcePointsToSharedHelper -Ast $ast -RunnerPath $runnerPath -RepoRootPath $root -ExpectedHelperPath $sharedHelperPath

        $callSites = @($ast.FindAll({
            param($node)
            $node -is [Management.Automation.Language.CommandAst] -and
            $node.GetCommandName() -eq 'Write-RedactedLog'
        }, $true))

        $runnerWiringOk = $true
        if (-not $dotSourcedShared) {
            $runnerWiringOk = $false
            Write-Output ("FAIL [$($runner.Name)] Wiring: runner does not dot-source scripts/VerificationLogRedaction.ps1")
        }
        if ($null -ne $localFn) {
            $runnerWiringOk = $false
            Write-Output ("FAIL [$($runner.Name)] Wiring: runner defines local/shadowing Write-RedactedLog")
        }
        if ($callSites.Count -eq 0) {
            $runnerWiringOk = $false
            Write-Output ("FAIL [$($runner.Name)] Wiring: runner has no Write-RedactedLog call sites")
        }

        if ($runnerWiringOk) {
            $wiringPassed++
            Write-Output ("PASS [$($runner.Name)] Wiring: dot-sources shared helper, no shadowing, callSites=$($callSites.Count)")
        }
        else {
            $wiringFailed++
        }

        # Behavioral execution: if local/shadowing function exists, test IT (catches real leaks in RED and shadowing);
        # otherwise dot-source ONLY the shared helper (never executing top-level runner code).
        $loader = $null
        if ($null -ne $localFn) {
            $loader = [scriptblock]::Create($localFn.Extent.Text)
        }
        elseif ($dotSourcedShared -and $sharedHelperExists) {
            $loader = { . $sharedHelperPath }
        }
        else {
            $totalFailed++
            Write-Output ("FAIL [$($runner.Name)] Behavioral: no Write-RedactedLog implementation available to test")
            continue
        }

        $res = Invoke-RedactionSuite -RunnerName $runner.Name -LoaderBlock $loader -LogPath $path -MissingPath $missingPath -TestCases $cases
        $totalPassed += $res.Passed
        $totalFailed += $res.Failed
        Write-Output ("SUMMARY [$($runner.Name)] cases passed=$($res.Passed) failed=$($res.Failed)")
    }
}
finally {
    Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $owned -ErrorAction SilentlyContinue
}

Write-Output "Wiring checks: passed=$wiringPassed failed=$wiringFailed; Redaction cases: passed=$totalPassed failed=$totalFailed skipped=0; no build/test host/database connection."
if ($wiringFailed -ne 0 -or $totalFailed -ne 0) { exit 1 }
exit 0
