# Offline guard for verify-get-queries.ps1 selection logic, catalog completeness, and trait mapping.
# Requires a built Release BrewBotApp.Get.IntegrationTests assembly (--no-build --list-tests).
# Opens zero database connections, never executes tests, and never mutates the tracked catalog.

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
Set-Location -LiteralPath $repoRoot

$verifyScript = (Resolve-Path (Join-Path $repoRoot 'artifacts/reusable/verify-get-queries.ps1')).Path
if (-not (Test-Path -LiteralPath $verifyScript)) {
    Write-Error "Runner script not found: $verifyScript"
    exit 1
}

$catalogPath = (Resolve-Path (Join-Path $repoRoot 'artifacts/reusable/get-test-scenarios.json')).Path
if (-not (Test-Path -LiteralPath $catalogPath)) {
    Write-Error "Catalog file not found: $catalogPath"
    exit 1
}

$sharedRedactionHelper = (Resolve-Path (Join-Path $repoRoot 'scripts/VerificationLogRedaction.ps1')).Path
$testProj = (Resolve-Path (Join-Path $repoRoot 'server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj')).Path
$testDll = Join-Path $repoRoot 'server/tests/BrewBotApp.Get.IntegrationTests/bin/Release/net10.0/BrewBotApp.Get.IntegrationTests.dll'
if (-not (Test-Path -LiteralPath $testDll)) {
    Write-Error "Built Release GET integration test assembly not found at $testDll. Build Release solution before running this guard."
    exit 1
}

# 1. Pure catalog structural validation
$catalog = Get-Content -LiteralPath $catalogPath -Raw | ConvertFrom-Json
$catalogScenarios = @($catalog.scenarios.PSObject.Properties.Name)
if ($catalog.version -ne 1 -or $catalogScenarios.Count -eq 0) {
    Write-Error "Scenario catalog version is unsupported or defines zero scenarios."
    exit 1
}

$idPattern = '^[a-z](?:[a-z0-9]|_[a-z0-9])*(\.[a-z](?:[a-z0-9]|_[a-z0-9])*)+$'
foreach ($sName in $catalogScenarios) {
    $sObj = $catalog.scenarios.$sName
    if ($sName -notmatch $idPattern) {
        Write-Error "Scenario ID '$sName' does not match allowed identifier pattern."
        exit 1
    }
    if (-not [string]::Equals([string]$sObj.traitValue, $sName, [StringComparison]::OrdinalIgnoreCase)) {
        Write-Error "Scenario '$sName' has mismatched traitValue '$($sObj.traitValue)'."
        exit 1
    }
    if ($null -eq $sObj.methods -or @($sObj.methods).Count -eq 0) {
        Write-Error "Scenario '$sName' has empty or null methods array."
        exit 1
    }
}

# 2. Setup guard execution directory under ignored .artifacts
$guardArtifactsDir = Join-Path $repoRoot ('.artifacts/get-verification/guards/' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $guardArtifactsDir -Force | Out-Null
$nonexistentEnv = Join-Path $guardArtifactsDir 'nonexistent-read.env'

$allPassed = $true
$results = @()

try {
    # 3. Bidirectional exact catalog vs actual compiled discovery and per-scenario trait associations
    $allDiscoveryOut = & dotnet test $testProj -c Release --framework net10.0 --no-build --no-restore --list-tests 2>&1
    $allDiscoveryExit = $LASTEXITCODE
    $allDiscovered = @($allDiscoveryOut | ForEach-Object { $_.ToString().Trim() } | Where-Object { $_ -like 'BrewBotApp.Get.IntegrationTests.*' -and $_ -notlike 'Test run for *' } | Sort-Object -Unique)

    $allCatalogMethods = @(foreach ($sName in $catalogScenarios) { @($catalog.scenarios.$sName.methods) }) | Sort-Object -Unique
    $uncatalogedMethods = @($allDiscovered | Where-Object { $allCatalogMethods -notcontains $_ })
    $missingFromDiscovery = @($allCatalogMethods | Where-Object { $allDiscovered -notcontains $_ })

    $biPassed = ($allDiscoveryExit -eq 0 -and $allDiscovered.Count -gt 0 -and $uncatalogedMethods.Count -eq 0 -and $missingFromDiscovery.Count -eq 0)
    if (-not $biPassed) { $allPassed = $false }
    $results += [pscustomobject]@{
        TestCase = 'BidirectionalCatalogDiscovery'
        Passed = $biPassed
        ActualExit = $allDiscoveryExit
        ExpectedExit = 0
        OutputMatches = $biPassed
        Details = if ($biPassed) { "OK (discovered=$($allDiscovered.Count), catalogScenarios=$($catalogScenarios.Count))" } else { "Uncataloged=[$($uncatalogedMethods -join ', ')]; MissingFromDiscovery=[$($missingFromDiscovery -join ', ')]" }
    }

    # Verify exact GetScenario trait association for every scenario in parallel
    $pool = [runspacefactory]::CreateRunspacePool(1, [Math]::Min(8, [Environment]::ProcessorCount))
    $pool.Open()
    $traitJobs = @()
    foreach ($sName in $catalogScenarios) {
        $traitVal = [string]$catalog.scenarios.$sName.traitValue
        $expectedMethods = @($catalog.scenarios.$sName.methods | Sort-Object -Unique)
        $ps = [powershell]::Create()
        $ps.RunspacePool = $pool
        [void]$ps.AddScript({
            param($projPath, $scenarioId, $traitValue, $expected)
            $out = & dotnet test $projPath -c Release --framework net10.0 --no-build --no-restore --list-tests --filter "GetScenario=$traitValue" 2>&1
            $exit = $LASTEXITCODE
            $actual = @($out | ForEach-Object { $_.ToString().Trim() } | Where-Object { $_ -like 'BrewBotApp.Get.IntegrationTests.*' -and $_ -notlike 'Test run for *' } | Sort-Object -Unique)
            $missing = @($expected | Where-Object { $actual -notcontains $_ })
            $extra = @($actual | Where-Object { $expected -notcontains $_ })
            [pscustomobject]@{
                Scenario = $scenarioId
                Exit = $exit
                Missing = $missing
                Extra = $extra
                Count = $actual.Count
            }
        }).AddArgument($testProj).AddArgument($sName).AddArgument($traitVal).AddArgument($expectedMethods)
        $traitJobs += [pscustomobject]@{ PS = $ps; Handle = $ps.BeginInvoke() }
    }

    $traitMismatches = @()
    $traitTotalMethods = 0
    foreach ($job in $traitJobs) {
        $r = $job.PS.EndInvoke($job.Handle)[0]
        $job.PS.Dispose()
        $traitTotalMethods += $r.Count
        if ($r.Exit -ne 0 -or $r.Missing.Count -gt 0 -or $r.Extra.Count -gt 0) {
            $traitMismatches += "$($r.Scenario)(exit=$($r.Exit), missing=[$($r.Missing -join ', ')], extra=[$($r.Extra -join ', ')])"
        }
    }
    $pool.Close()
    $pool.Dispose()

    $traitPassed = ($traitMismatches.Count -eq 0)
    if (-not $traitPassed) { $allPassed = $false }
    $results += [pscustomobject]@{
        TestCase = 'ExactTraitAssociationsAllScenarios'
        Passed = $traitPassed
        ActualExit = if ($traitPassed) { 0 } else { 1 }
        ExpectedExit = 0
        OutputMatches = $traitPassed
        Details = if ($traitPassed) { "OK (scenarios=$($catalogScenarios.Count), traitMappings=$traitTotalMethods)" } else { "Mismatches: $($traitMismatches -join '; ')" }
    }

    # 4. Selection CLI & validation guards (including positive underscore IDs and shared redaction helper)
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
            Command = "& '$verifyScript' -Scenarios @('inventory.packages', 'inventory.summary') -ReadEnvFile '$nonexistentEnv' -NoBuild"
            ExpectedExit = 1
            ExpectedOutputMatch = '(?s)Normalized GET scenarios: inventory\.packages, inventory\.summary.*was\s+not\s+found'
        },
        @{
            Name = 'ValidCommaSeparatedNormalizes'
            Command = "& '$verifyScript' -Scenarios 'inventory.packages,inventory.summary' -ReadEnvFile '$nonexistentEnv' -NoBuild"
            ExpectedExit = 1
            ExpectedOutputMatch = '(?s)Normalized GET scenarios: inventory\.packages, inventory\.summary.*was\s+not\s+found'
        },
        @{
            Name = 'ValidAliasesNormalize'
            Command = "& '$verifyScript' -GetScenarios 'inventory.packages,inventory.summary' -EnvFile '$nonexistentEnv' -NoBuild"
            ExpectedExit = 1
            ExpectedOutputMatch = '(?s)Normalized GET scenarios: inventory\.packages, inventory\.summary.*was\s+not\s+found'
        },
        @{
            Name = 'CliFileInvocationCommaSeparated'
            Command = "powershell -NoProfile -File '$verifyScript' -Scenarios 'inventory.packages,inventory.reservations' -ReadEnvFile '$nonexistentEnv' -NoBuild"
            ExpectedExit = 1
            ExpectedOutputMatch = '(?s)Normalized GET scenarios: inventory\.packages, inventory\.reservations.*was\s+not\s+found'
        },
        @{
            Name = 'ValidUnderscoreAndPreviouslyOmittedIds'
            Command = "& '$verifyScript' -Scenarios 'beer_style.search,water_calculation.mash_ph,recipes.preview,plans.coverage,sessions.forecast.analysis' -ReadEnvFile '$nonexistentEnv' -NoBuild"
            ExpectedExit = 1
            ExpectedOutputMatch = '(?s)Normalized GET scenarios: beer_style\.search, water_calculation\.mash_ph, recipes\.preview, plans\.coverage, sessions\.forecast\.analysis.*was\s+not\s+found'
        },
        @{
            Name = 'RedactedLogHelperSharedBehavior'
            Command = "& { `$p = Join-Path '$guardArtifactsDir' 'synthetic-secret.log'; [IO.File]::WriteAllText(`$p, ('password=mysecretpassword' + [char]10 + 'username=myuser' + [char]10 + 'BREWBOT_TEST_ADMIN_CONNECTION: Host=localhost;Password=secretpass' + [char]10 + 'normal log line')); try { . '$sharedRedactionHelper'; Write-RedactedLog `$p } finally { Remove-Item `$p -Force -ErrorAction SilentlyContinue } }"
            ExpectedExit = 0
            ExpectedOutputMatch = '(?s)password=\[REDACTED\].*username=\[REDACTED\].*BREWBOT_TEST_ADMIN_CONNECTION:\s*\[REDACTED\]'
        }
    )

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

    # 5. Negative catalog cases using isolated scratch copies (never mutating tracked catalog)
    $originalCatalogText = [IO.File]::ReadAllText($catalogPath)

    $missingDiscoveryObj = $originalCatalogText | ConvertFrom-Json
    $missingDiscoveryObj.scenarios.'inventory.summary'.methods = @(
        $missingDiscoveryObj.scenarios.'inventory.summary'.methods
    ) + 'BrewBotApp.Get.IntegrationTests.Queries.MissingDiscovery.Fake_method'

    $missingMappingObj = $originalCatalogText | ConvertFrom-Json
    $missingMappingObj.scenarios.PSObject.Properties.Remove('beer_style.search')

    $misattributedObj = $originalCatalogText | ConvertFrom-Json
    $movedMethod = $misattributedObj.scenarios.'beer_style.search'.methods[0]
    $misattributedObj.scenarios.'inventory.summary'.methods = @($misattributedObj.scenarios.'inventory.summary'.methods) + $movedMethod

    $invalidLeadingUnderscoreObj = $originalCatalogText | ConvertFrom-Json
    $invalidLeadingUnderscoreObj.scenarios | Add-Member -MemberType NoteProperty -Name '_bad.id' -Value ([pscustomobject]@{
        traitValue = '_bad.id'
        description = 'Invalid leading underscore'
        methods = @($misattributedObj.scenarios.'beer_style.search'.methods[0])
    })

    $invalidTrailingUnderscoreObj = $originalCatalogText | ConvertFrom-Json
    $invalidTrailingUnderscoreObj.scenarios | Add-Member -MemberType NoteProperty -Name 'bad_.id' -Value ([pscustomobject]@{
        traitValue = 'bad_.id'
        description = 'Invalid trailing underscore'
        methods = @($misattributedObj.scenarios.'beer_style.search'.methods[0])
    })

    $invalidDoubleUnderscoreObj = $originalCatalogText | ConvertFrom-Json
    $invalidDoubleUnderscoreObj.scenarios | Add-Member -MemberType NoteProperty -Name 'bad__id.test' -Value ([pscustomobject]@{
        traitValue = 'bad__id.test'
        description = 'Invalid double underscore'
        methods = @($misattributedObj.scenarios.'beer_style.search'.methods[0])
    })

    $invalidWildcardObj = $originalCatalogText | ConvertFrom-Json
    $invalidWildcardObj.scenarios | Add-Member -MemberType NoteProperty -Name 'bad.*' -Value ([pscustomobject]@{
        traitValue = 'bad.*'
        description = 'Invalid wildcard id'
        methods = @($misattributedObj.scenarios.'beer_style.search'.methods[0])
    })

    $scratchCatalogCases = @(
        @{
            Name = 'MalformedCatalog'
            Content = '{"version":1,"scenarios":'
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'ConvertFrom-Json|JSON'
        },
        @{
            Name = 'MissingDiscoveredMethod'
            Content = (ConvertTo-Json $missingDiscoveryObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'missing from actual test discovery'
        },
        @{
            Name = 'MissingCatalogMapping'
            Content = (ConvertTo-Json $missingMappingObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'missing from scenario catalog'
        },
        @{
            Name = 'MisattributedTraitMethod'
            Content = (ConvertTo-Json $misattributedObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = '(?s)Selected GET trait filter\s+.*mismatch'
        },
        @{
            Name = 'InvalidCatalogIdLeadingUnderscore'
            Content = (ConvertTo-Json $invalidLeadingUnderscoreObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'is malformed'
        },
        @{
            Name = 'InvalidCatalogIdTrailingUnderscore'
            Content = (ConvertTo-Json $invalidTrailingUnderscoreObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'is malformed'
        },
        @{
            Name = 'InvalidCatalogIdDoubleUnderscore'
            Content = (ConvertTo-Json $invalidDoubleUnderscoreObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'is malformed'
        },
        @{
            Name = 'InvalidCatalogIdWildcard'
            Content = (ConvertTo-Json $invalidWildcardObj -Depth 10)
            Scenario = 'inventory.summary'
            ExpectedExit = 1
            ExpectedOutputMatch = 'is malformed'
        }
    )

    foreach ($tc in $scratchCatalogCases) {
        $caseId = [Guid]::NewGuid().ToString('N')
        $scratchCatalogPath = Join-Path $guardArtifactsDir "$caseId-catalog.json"
        $stdoutPath = Join-Path $guardArtifactsDir "$caseId-out.tmp"
        $stderrPath = Join-Path $guardArtifactsDir "$caseId-err.tmp"
        [IO.File]::WriteAllText($scratchCatalogPath, $tc.Content, [Text.UTF8Encoding]::new($false))
        $proc = Start-Process -FilePath 'powershell' -ArgumentList @(
            '-NoProfile',
            '-File',
            $verifyScript,
            '-Scenarios',
            $tc.Scenario,
            '-ReadEnvFile',
            $nonexistentEnv,
            '-CatalogPath',
            $scratchCatalogPath,
            '-NoBuild'
        ) -NoNewWindow -PassThru -Wait -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath
        $stdout = if (Test-Path -LiteralPath $stdoutPath) { Get-Content -LiteralPath $stdoutPath -Raw } else { '' }
        $stderr = if (Test-Path -LiteralPath $stderrPath) { Get-Content -LiteralPath $stderrPath -Raw } else { '' }
        Remove-Item -LiteralPath $scratchCatalogPath, $stdoutPath, $stderrPath -ErrorAction SilentlyContinue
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
    Remove-Item -LiteralPath $guardArtifactsDir -Recurse -Force -ErrorAction SilentlyContinue
}

Write-Output "Selection Guard Test Results:"
foreach ($r in $results) {
    $status = if ($r.Passed) { "PASS" } else { "FAIL" }
    Write-Output "  [$status] $($r.TestCase) (Exit: $($r.ActualExit)/$($r.ExpectedExit), Pattern matched: $($r.OutputMatches)) - $($r.Details)"
}

if (-not $allPassed) {
    Write-Error "One or more selection guard tests failed."
    exit 1
}

Write-Output "All $($results.Count) selection guard tests passed successfully with zero database connections."
exit 0
