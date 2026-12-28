# CSharpier

This repository pins CSharpier 1.3.0 as a local .NET tool. On a fresh clone, restore solution
packages first with `dotnet restore server/BrewBotApp.slnx`. Enable the versioned Git hook once:

```powershell
git config --local core.hooksPath .githooks
```

The pre-commit hook restores tools, fixes and verifies only staged C# files, then stages the
formatted versions. No C# changes means no tool startup. Separate unstaged hunks in those files
before committing; the hook refuses partial files rather than staging unrelated edits. Do not
edit the files during the hook. If a check fails, review and re-stage fixes before retrying.
Git Bash (included in Git for Windows) and PowerShell are required.

For an explicit repository-wide cleanup only:

```powershell
dotnet tool restore
dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore
dotnet csharpier format .
scripts/check-code-style.ps1
```

Rename noncompliant private fields with an editor's semantic rename before the final check.
IDE1006 is checked by `dotnet format`, but its fixer does not support solution-wide Fix All.

CSharpier uses its standard defaults: four-space indentation, a 100-character print width, spaces
rather than tabs, and automatic line endings. Formatting validates syntax by default. Keep that
validation enabled. Generated files and files excluded by `.gitignore` are skipped by default.

Editor integration instructions are available in the [CSharpier editor documentation](https://csharpier.com/docs/Editors).

`.editorconfig` enforces braces on every control-flow body (IDE0011), `this.` qualification for
instance field references (IDE0009), and lower camelCase names without an underscore prefix for
private fields, including static fields and constants (IDE1006). The solution build enables
supported style analyzers; IDE0009 requires the command-based style check.
`scripts/check-code-style.ps1` checks all three diagnostics without
changing files, then checks CSharpier. The persistence verifier keeps this full check.
The task runner skips formatting and disables build-time style enforcement only for its own build.
Compiler checks and other analyzers remain enabled. Legacy -Format and -SkipStyle are no-ops.
