# Pure PowerShell test of verify-get-queries.ps1 selection logic.
# Must execute quickly, open zero database connections, and require no PostgreSQL configuration.

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $repoRoot

$verifyScript = (Resolve-Path (Join-Path $repoRoot 'artifacts/reusable/verify-get-queries.ps1')).Path
if (-not (Test-Path -LiteralPath $verifyScript)) {
    Write-Error "Runner script not found: $verifyScript"
    exit 1
}

$catalogPath = Join-Path $repoRoot 'artifacts/reusable/get-test-scenarios.json'
if (-not (Test-Path -LiteralPath $catalogPath)) {
    Write-Error "Catalog file not found: $catalogPath"
    exit 1
}

# 1. Pure catalog structural validation
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$catalogScenarios = @($catalog.scenarios.PSObject.Properties.Name)
if ($catalogScenarios.Count -eq 0) {
    Write-Error "Scenario catalog defines zero scenarios."
    exit 1
}

foreach ($sName in $catalogScenarios) {
    $sObj = $catalog.scenarios.$sName
    if ([string]::IsNullOrWhiteSpace($sObj.traitValue)) {
        Write-Error "Scenario '$sName' has missing or empty traitValue."
        exit 1
    }
    if ($null -eq $sObj.methods -or @($sObj.methods).Count -eq 0) {
        Write-Error "Scenario '$sName' has empty or null methods array."
        exit 1
    }
}

# 2. Setup guard execution directory under ignored .artifacts
$guardArtifactsDir = Join-Path $repoRoot '.artifacts/get-verification/guards'
if (-not (Test-Path -LiteralPath $guardArtifactsDir)) {
    New-Item -ItemType Directory -Path $guardArtifactsDir -Force | Out-Null
}

$testCases = @(
    @{
        Name = 'EmptySelection'
        Command = "& '$verifyScript'"
        ExpectedExit = 0
        ExpectedOutputMatch = 'No GET scenarios selected'
    },
    @{
        Name = 'EmptyArraySelection'
        Command = "& '$verifyScript' -Scenarios @()"
        ExpectedExit = 0
        ExpectedOutputMatch = 'No GET scenarios selected'
    },
    @{
        Name = 'EmptyAliasSelection'
        Command = "& '$verifyScript' -GetScenarios @()"
        ExpectedExit = 0
        ExpectedOutputMatch = 'No GET scenarios selected'
    },
    @{
        Name = 'UnknownScenario'
        Command = "& '$verifyScript' -Scenarios @('inventory.unknown')"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Unknown scenario'
    },
    @{
        Name = 'BlankScenario'
        Command = "& '$verifyScript' -Scenarios @('   ')"
        ExpectedExit = 1
        ExpectedOutputMatch = 'whitespace'
    },
    @{
        Name = 'CommaWhitespaceScenario'
        Command = "& '$verifyScript' -Scenarios 'inventory.packages,  '"
        ExpectedExit = 1
        ExpectedOutputMatch = 'whitespace'
    },
    @{
        Name = 'DuplicateScenario'
        Command = "& '$verifyScript' -Scenarios @('inventory.packages', 'inventory.packages')"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Duplicate'
    },
    @{
        Name = 'DuplicateCommaScenario'
        Command = "& '$verifyScript' -Scenarios 'inventory.packages,inventory.packages'"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Duplicate'
    },
    @{
        Name = 'MixedValidAndInvalid'
        Command = "& '$verifyScript' -Scenarios @('inventory.packages', 'inventory.invalid')"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Unknown scenario'
    },
    @{
        Name = 'WildcardInjection'
        Command = "& '$verifyScript' -Scenarios @('inventory.*')"
        ExpectedExit = 1
        ExpectedOutputMatch = 'wildcard'
    },
    @{
        Name = 'SeparatorInjection'
        Command = "& '$verifyScript' -Scenarios @('inventory.packages|inventory.summary')"
        ExpectedExit = 1
        ExpectedOutputMatch = 'wildcard'
    },
    @{
        Name = 'ValidArrayMultiSelection'
        Command = "& '$verifyScript' -Scenarios @('inventory.packages', 'inventory.summary') -ReadEnvFile 'nonexistent_test_env_123.env' -NoBuild"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Normalized GET scenarios: inventory\.packages, inventory\.summary'
    },
    @{
        Name = 'ValidCommaSeparatedNormalizes'
        Command = "& '$verifyScript' -Scenarios 'inventory.packages,inventory.summary' -ReadEnvFile 'nonexistent_test_env_123.env' -NoBuild"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Normalized GET scenarios: inventory\.packages, inventory\.summary'
    },
    @{
        Name = 'ValidAliasesNormalize'
        Command = "& '$verifyScript' -GetScenarios 'inventory.packages,inventory.summary' -EnvFile 'nonexistent_test_env_123.env' -NoBuild"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Normalized GET scenarios: inventory\.packages, inventory\.summary'
    },
    @{
        Name = 'CliFileInvocationCommaSeparated'
        Command = "powershell -NoProfile -File '$verifyScript' -Scenarios 'inventory.packages,inventory.reservations' -ReadEnvFile 'nonexistent_test_env_456.env' -NoBuild"
        ExpectedExit = 1
        ExpectedOutputMatch = 'Normalized GET scenarios: inventory\.packages, inventory\.reservations'
    },
    @{
        Name = 'RedactedLogHelperPureBehavior'
        Command = "& { `$p = Join-Path '$guardArtifactsDir' 'synthetic-secret.log'; [IO.File]::WriteAllText(`$p, ('password=mysecretpassword' + [char]10 + 'username=myuser' + [char]10 + 'BREWBOT_TEST_ADMIN_CONNECTION: Host=localhost;Password=secretpass' + [char]10 + 'normal log line')); try { `$content = Get-Content -LiteralPath '$verifyScript' -Raw; `$fn = [regex]::Match(`$content, '(?s)function Write-RedactedLog\([^\)]*\)\s*\{.*?\n\}').Value; Invoke-Expression `$fn; Write-RedactedLog `$p } finally { Remove-Item `$p -Force -ErrorAction SilentlyContinue } }"
        ExpectedExit = 0
        ExpectedOutputMatch = '(?s)password=\[REDACTED\].*username=\[REDACTED\].*BREWBOT_TEST_ADMIN_CONNECTION:\s*\[REDACTED\]'
    }
)

$allPassed = $true
$results = @()

foreach ($tc in $testCases) {
    $caseId = [Guid]::NewGuid().ToString('N')
    $stdoutPath = Join-Path $guardArtifactsDir "$caseId-out.tmp"
    $stderrPath = Join-Path $guardArtifactsDir "$caseId-err.tmp"

    $proc = Start-Process -FilePath 'powershell' -ArgumentList @('-NoProfile', '-Command', $tc.Command) -NoNewWindow -PassThru -Wait -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
    $stdout = if (Test-Path -LiteralPath $stdoutPath) { Get-Content -LiteralPath $stdoutPath -Raw } else { '' }
    $stderr = if (Test-Path -LiteralPath $stderrPath) { Get-Content -LiteralPath $stderrPath -Raw } else { '' }

    Remove-Item -LiteralPath $stdoutPath, $stderrPath -ErrorAction SilentlyContinue

    $combined = "$stdout`n$stderr"
    $exitMatches = $proc.ExitCode -eq $tc.ExpectedExit
    $outputMatches = $combined -match $tc.ExpectedOutputMatch

    $passed = $exitMatches -and $outputMatches
    if (-not $passed) {
        $allPassed = $false
    }

    $results += [pscustomobject]@{
        TestCase = $tc.Name
        Passed = $passed
        ActualExit = $proc.ExitCode
        ExpectedExit = $tc.ExpectedExit
        OutputMatches = $outputMatches
        Details = if (-not $passed) { "Combined output: $combined" } else { "OK" }
    }
}

$originalCatalogText = [IO.File]::ReadAllText($catalogPath)
try {
    $catalogMutationCases = @(
        @{
            Name = 'MalformedCatalog'
            Content = '{"version":1,"scenarios":'
            ExpectedExit = 1
            ExpectedOutputMatch = 'ConvertFrom-Json|JSON'
        },
        @{
            Name = 'MissingDiscoveredMethod'
            Content = $null
            ExpectedExit = 1
            ExpectedOutputMatch = 'missing from actual test discovery'
        }
    )
    $catalogObject = $originalCatalogText | ConvertFrom-Json
    $catalogObject.scenarios.'inventory.summary'.methods = @(
        $catalogObject.scenarios.'inventory.summary'.methods
    ) + 'BrewBotApp.Get.IntegrationTests.Queries.MissingDiscovery.Fake_method'
    $catalogMutationCases[1].Content = ConvertTo-Json $catalogObject -Depth 10

    foreach ($tc in $catalogMutationCases) {
        [IO.File]::WriteAllText($catalogPath, $tc.Content)
        $caseId = [Guid]::NewGuid().ToString('N')
        $stdoutPath = Join-Path $guardArtifactsDir "$caseId-out.tmp"
        $stderrPath = Join-Path $guardArtifactsDir "$caseId-err.tmp"
        $proc = Start-Process -FilePath 'powershell' -ArgumentList @(
            '-NoProfile',
            '-File',
            $verifyScript,
            '-Scenarios',
            'inventory.summary',
            '-ReadEnvFile',
            'nonexistent_catalog_guard.env',
            '-NoBuild'
        ) -NoNewWindow -PassThru -Wait -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
        $stdout = if (Test-Path -LiteralPath $stdoutPath) { Get-Content -LiteralPath $stdoutPath -Raw } else { '' }
        $stderr = if (Test-Path -LiteralPath $stderrPath) { Get-Content -LiteralPath $stderrPath -Raw } else { '' }
        Remove-Item -LiteralPath $stdoutPath, $stderrPath -ErrorAction SilentlyContinue
        $combined = "$stdout`n$stderr"
        $outputMatches = $combined -match $tc.ExpectedOutputMatch
        $passed = $proc.ExitCode -eq $tc.ExpectedExit -and $outputMatches
        if (-not $passed) { $allPassed = $false }
        $results += [pscustomobject]@{
            TestCase = $tc.Name
            Passed = $passed
            ActualExit = $proc.ExitCode
            ExpectedExit = $tc.ExpectedExit
            OutputMatches = $outputMatches
            Details = if (-not $passed) { "Combined output: $combined" } else { 'OK' }
        }
    }
}
finally {
    [IO.File]::WriteAllText($catalogPath, $originalCatalogText)
}

Write-Output "Selection Guard Test Results:"
foreach ($r in $results) {
    $status = if ($r.Passed) { "PASS" } else { "FAIL" }
    Write-Output "  [$status] $($r.TestCase) (Exit: $($r.ActualExit)/$($r.ExpectedExit), Pattern matched: $($r.OutputMatches))"
    if (-not $r.Passed) {
        Write-Output "    $($r.Details)"
    }
}

if (-not $allPassed) {
    Write-Error "One or more selection guard tests failed."
    exit 1
}

Write-Output "All selection guard tests passed successfully with zero database connections."
exit 0
