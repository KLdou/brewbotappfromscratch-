using System.Text;
using System.Text.Json;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record ActualResultGetRecoveryState(
    string Operation,
    string Phase,
    string? SourceASha256,
    string? TargetBSha256,
    string? BackupRSha256,
    string? OldGeneration,
    string? NewGeneration,
    DateTimeOffset UpdatedAtUtc
);

public static class ActualResultGetRecovery
{
    public const string PhasePrepareReadyUnpublished = "PrepareReadyUnpublished";
    public const string PhaseActivateBackupSaved = "ActivateBackupSaved";
    public const string PhaseActivateReplacingA = "ActivateReplacingA";
    public const string PhaseActivateVerifyingA = "ActivateVerifyingA";
    public const string PhaseActivateRestoreFailed = "ActivateRestoreFailed";
    public const string PhaseRollbackReplacingA = "RollbackReplacingA";
    public const string PhaseRollbackVerifyingA = "RollbackVerifyingA";
    public const string PhaseRollbackRestoreFailed = "RollbackRestoreFailed";

    private static readonly HashSet<string> validPhases = new(StringComparer.Ordinal)
    {
        PhasePrepareReadyUnpublished,
        PhaseActivateBackupSaved,
        PhaseActivateReplacingA,
        PhaseActivateVerifyingA,
        PhaseActivateRestoreFailed,
        PhaseRollbackReplacingA,
        PhaseRollbackVerifyingA,
        PhaseRollbackRestoreFailed,
    };

    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static ActualResultGetRecoveryState? Load(string recoveryStatePath) =>
        LoadWithSha256(recoveryStatePath, out _);

    internal static ActualResultGetRecoveryState? LoadWithSha256(
        string recoveryStatePath,
        out string? fileSha256
    )
    {
        fileSha256 = null;
        if (!File.Exists(recoveryStatePath))
        {
            return null;
        }

        try
        {
            var bytes = File.ReadAllBytes(recoveryStatePath);
            fileSha256 = ActualResultGetGuard.ComputeBytesSha256(bytes);
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = new StreamReader(
                stream,
                Encoding.UTF8,
                detectEncodingFromByteOrderMarks: true
            );
            var json = reader.ReadToEnd();
            var state = JsonSerializer.Deserialize<ActualResultGetRecoveryState>(json, jsonOptions);
            if (
                state is null
                || string.IsNullOrWhiteSpace(state.Operation)
                || string.IsNullOrWhiteSpace(state.Phase)
                || !validPhases.Contains(state.Phase)
                || state.UpdatedAtUtc == default
            )
            {
                throw new ActualResultGetOperationException(
                    "actual-results-get",
                    "recovery",
                    "CorruptRecoveryState"
                );
            }

            return state;
        }
        catch (ActualResultGetOperationException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "recovery",
                "CorruptRecoveryState",
                ActualResultGetOperationException.TryExtractSqlState(ex),
                ex
            );
        }
    }

    public static void Save(string recoveryStatePath, ActualResultGetRecoveryState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var dir = Path.GetDirectoryName(recoveryStatePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var tmp = $"{recoveryStatePath}.{Guid.NewGuid():N}.tmp";
        var bak = $"{recoveryStatePath}.{Guid.NewGuid():N}.bak";
        var json = JsonSerializer.Serialize(state, jsonOptions);
        File.WriteAllText(tmp, json, new UTF8Encoding(false));
        try
        {
            if (File.Exists(recoveryStatePath))
            {
                File.Replace(tmp, recoveryStatePath, bak);
                if (File.Exists(bak))
                {
                    File.Delete(bak);
                }
            }
            else
            {
                File.Move(tmp, recoveryStatePath);
            }
        }
        finally
        {
            if (File.Exists(tmp))
            {
                try
                {
                    File.Delete(tmp);
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }
            if (File.Exists(bak))
            {
                try
                {
                    File.Delete(bak);
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }
        }
    }

    public static void Clear(string recoveryStatePath)
    {
        if (File.Exists(recoveryStatePath))
        {
            File.Delete(recoveryStatePath);
        }
    }

    public static void ValidateCanProceedForPrepare(
        ActualResultGetRecoveryState? state,
        ActualResultGetPaths paths
    )
    {
        _ = paths;
        if (state is null)
        {
            return;
        }

        throw new ActualResultGetOperationException(
            ActualResultGetCommands.PrepareCommand,
            "recovery",
            "UnresolvedRecoveryState"
        );
    }

    public static void ValidateCanProceedForActivate(
        ActualResultGetRecoveryState? state,
        ActualResultGetPaths paths
    )
    {
        if (state is null)
        {
            return;
        }

        if (
            string.Equals(
                state.Operation,
                ActualResultGetCommands.SelectCommand,
                StringComparison.Ordinal
            )
            && state.Phase
                is PhaseActivateBackupSaved
                    or PhaseActivateReplacingA
                    or PhaseActivateVerifyingA
            && HasMatchingSelectionRecoveryFiles(state, paths)
        )
        {
            return;
        }

        throw new ActualResultGetOperationException(
            ActualResultGetCommands.SelectCommand,
            "recovery",
            "UnresolvedRecoveryState"
        );
    }

    public static void ValidateCanProceedForRollback(
        ActualResultGetRecoveryState? state,
        ActualResultGetPaths paths
    )
    {
        if (state is null)
        {
            return;
        }

        if (
            string.Equals(
                state.Operation,
                ActualResultGetCommands.SelectCommand,
                StringComparison.Ordinal
            )
            && state.Phase
                is PhaseActivateBackupSaved
                    or PhaseActivateReplacingA
                    or PhaseActivateVerifyingA
                    or PhaseRollbackReplacingA
                    or PhaseRollbackVerifyingA
            && HasMatchingSelectionRecoveryFiles(state, paths)
        )
        {
            return;
        }

        throw new ActualResultGetOperationException(
            ActualResultGetCommands.SelectCommand,
            "recovery",
            "UnresolvedRecoveryState"
        );
    }

    private static bool HasMatchingSelectionRecoveryFiles(
        ActualResultGetRecoveryState state,
        ActualResultGetPaths paths
    )
    {
        if (
            string.IsNullOrWhiteSpace(state.SourceASha256)
            || string.IsNullOrWhiteSpace(state.TargetBSha256)
            || string.IsNullOrWhiteSpace(state.BackupRSha256)
            || string.IsNullOrWhiteSpace(state.OldGeneration)
            || string.IsNullOrWhiteSpace(state.NewGeneration)
            || !File.Exists(paths.ActiveSettingsPathA)
            || !File.Exists(paths.TargetSettingsPathB)
            || !File.Exists(paths.BackupSettingsPathR)
        )
        {
            return false;
        }

        var aSha = ActualResultGetGuard.ComputeBytesSha256(
            File.ReadAllBytes(paths.ActiveSettingsPathA)
        );
        var bSha = ActualResultGetGuard.ComputeBytesSha256(
            File.ReadAllBytes(paths.TargetSettingsPathB)
        );
        var rSha = ActualResultGetGuard.ComputeBytesSha256(
            File.ReadAllBytes(paths.BackupSettingsPathR)
        );

        if (
            string.Equals(state.OldGeneration, state.NewGeneration, StringComparison.Ordinal)
            || string.Equals(state.TargetBSha256, state.BackupRSha256, StringComparison.Ordinal)
        )
        {
            return false;
        }

        var rMatchesBackup = string.Equals(rSha, state.BackupRSha256, StringComparison.Ordinal);
        var bMatchesTarget = string.Equals(bSha, state.TargetBSha256, StringComparison.Ordinal);
        if (!rMatchesBackup || !bMatchesTarget)
        {
            return false;
        }

        var isActivatePhase =
            state.Phase
            is PhaseActivateBackupSaved
                or PhaseActivateReplacingA
                or PhaseActivateVerifyingA;
        var expectedSourceSha = isActivatePhase ? state.BackupRSha256 : state.TargetBSha256;
        if (!string.Equals(state.SourceASha256, expectedSourceSha, StringComparison.Ordinal))
        {
            return false;
        }

        var aMatchesPhase = state.Phase switch
        {
            PhaseActivateBackupSaved => string.Equals(
                aSha,
                state.BackupRSha256,
                StringComparison.Ordinal
            ),
            PhaseActivateReplacingA => string.Equals(
                aSha,
                state.BackupRSha256,
                StringComparison.Ordinal
            ) || string.Equals(aSha, state.TargetBSha256, StringComparison.Ordinal),
            PhaseActivateVerifyingA => string.Equals(
                aSha,
                state.TargetBSha256,
                StringComparison.Ordinal
            ),
            PhaseRollbackReplacingA => string.Equals(
                aSha,
                state.TargetBSha256,
                StringComparison.Ordinal
            ) || string.Equals(aSha, state.BackupRSha256, StringComparison.Ordinal),
            PhaseRollbackVerifyingA => string.Equals(
                aSha,
                state.BackupRSha256,
                StringComparison.Ordinal
            ),
            _ => false,
        };
        if (!aMatchesPhase)
        {
            return false;
        }

        try
        {
            var rSettings = ReadTestDatabaseSettings.FromSources(
                null,
                null,
                paths.BackupSettingsPathR
            );
            var bSettings = ReadTestDatabaseSettings.FromSources(
                null,
                null,
                paths.TargetSettingsPathB
            );
            var aSettings = ReadTestDatabaseSettings.FromSources(
                null,
                null,
                paths.ActiveSettingsPathA
            );
            var expectedAGeneration = string.Equals(aSha, rSha, StringComparison.Ordinal)
                ? state.OldGeneration
                : state.NewGeneration;
            return string.Equals(
                    rSettings.Generation,
                    state.OldGeneration,
                    StringComparison.Ordinal
                )
                && string.Equals(
                    bSettings.Generation,
                    state.NewGeneration,
                    StringComparison.Ordinal
                )
                && string.Equals(
                    aSettings.Generation,
                    expectedAGeneration,
                    StringComparison.Ordinal
                );
        }
        catch
        {
            return false;
        }
    }
}
