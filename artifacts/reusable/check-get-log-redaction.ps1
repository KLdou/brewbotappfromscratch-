param([string]$RepositoryRoot)
$ErrorActionPreference = 'Stop'
$root = if ([string]::IsNullOrWhiteSpace($RepositoryRoot)) { (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../..')).Path } else { (Resolve-Path -LiteralPath $RepositoryRoot).Path }
$runner = Join-Path $root 'artifacts/reusable/verify-get-queries.ps1'
$tokens = $null
$parseErrors = $null
$ast = [Management.Automation.Language.Parser]::ParseFile($runner, [ref]$tokens, [ref]$parseErrors)
if ($parseErrors.Count -ne 0) { throw 'Runner parse failed; not behavioral RED.' }
$function = $ast.Find({ param($node) $node -is [Management.Automation.Language.FunctionDefinitionAst] -and $node.Name -eq 'Write-RedactedLog' }, $true)
if ($null -eq $function) { throw 'Redaction helper missing; not behavioral RED.' }
. ([scriptblock]::Create($function.Extent.Text))
$owned = Join-Path $root ('.artifacts/get-verification/redaction-tests/' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $owned -Force | Out-Null
$path = Join-Path $owned 'synthetic.log'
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
    @{ Name = 'AdminConnection'; Line = 'BREWBOT_TEST_ADMIN_CONNECTION: Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'ReadConnection'; Line = 'BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'RuntimeConnection'; Line = 'BREWBOT_TEST_RUNTIME_CONNECTION=Host=synthetic;Password="syntheticAlpha syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'ReadConnectionMultiline'; Line = "BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AdminConnectionMultiline'; Line = "BREWBOT_TEST_ADMIN_CONNECTION=Host=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'RuntimeConnectionMultiline'; Line = "BREWBOT_TEST_RUNTIME_CONNECTION=Host=synthetic;Password=`"syntheticAlpha`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AmbiguousQuotedPasswordSuffix'; Line = 'Password="syntheticAlpha"syntheticBeta;Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AmbiguousQuotedUsernameSuffix'; Line = 'Username="syntheticAlpha"syntheticBeta;Database=synthetic'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'AmbiguousMultilineQuotedSuffix'; Line = "Password=`"syntheticAlpha`nsyntheticBeta`"syntheticGamma;Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta','syntheticGamma') },
    @{ Name = 'MultilineTwoFieldsControl'; Line = "Password=`"syntheticAlpha`nsyntheticBeta`";Username=`"syntheticOwner syntheticSurname`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticBeta','syntheticOwner','syntheticSurname') },
    @{ Name = 'PasswordBeforeReadSetting'; Line = 'Password=syntheticAlpha; BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password=syntheticBeta'; Fragments = @('syntheticAlpha','syntheticBeta') },
    @{ Name = 'UsernameBeforeAdminSetting'; Line = 'Username=syntheticOwner; BREWBOT_TEST_ADMIN_CONNECTION=Host=synthetic;Password=syntheticBeta'; Fragments = @('syntheticOwner','syntheticBeta') },
    @{ Name = 'TwoCredentialsBeforeRuntimeSetting'; Line = 'Password=syntheticAlpha;Username="syntheticOwner syntheticSurname"; BREWBOT_TEST_RUNTIME_CONNECTION=Host=synthetic;Password="syntheticBeta"'; Fragments = @('syntheticAlpha','syntheticBeta','syntheticOwner','syntheticSurname') },
    @{ Name = 'NamedTokenInsideMultilineCredential'; Line = "Password=`"syntheticAlpha BREWBOT_TEST_READ_CONNECTION=syntheticValue`nsyntheticBeta`";Database=synthetic"; Fragments = @('syntheticAlpha','syntheticValue','syntheticBeta') },
    @{ Name = 'BenignDiagnostic'; Line = 'normal diagnostic: count=12 elapsed=0.8s'; Fragments = @() }
)
$failed = 0
$passed = 0
try {
    foreach ($case in $cases) {
        [IO.File]::WriteAllText($path, $case.Line)
        $output = @(Write-RedactedLog $path) -join "`n"
        $leaked = @($case.Fragments | Where-Object { $output.Contains($_) }).Count -gt 0
        $matches = -not $leaked
        if ($case.Name -eq 'BenignDiagnostic') { $matches = $matches -and $output -eq $case.Line }
        elseif ($case.Name -eq 'MultilineTwoFieldsControl') { $matches = $matches -and $output.Contains('Database=synthetic') -and $output.Contains('[REDACTED]') }
        else { $matches = $matches -and $output.Contains('[REDACTED]') }
        if ($matches) { $passed++; Write-Output ('PASS ' + $case.Name) }
        else { $failed++; Write-Output ('FAIL ' + $case.Name + ': synthetic credential fragment was not fully redacted') }
    }
} finally {
    Remove-Item -LiteralPath $path -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $owned
}
Write-Output "Redaction cases: passed=$passed failed=$failed skipped=0; no build/test host/database connection."
if ($failed -ne 0) { exit 1 }
exit 0
