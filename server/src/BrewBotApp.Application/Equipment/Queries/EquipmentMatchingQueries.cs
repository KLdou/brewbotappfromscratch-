using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment.Matching;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;
using BrewBotApp.BrewingCalculations.Volumes;

namespace BrewBotApp.Application.Equipment.Queries;

public sealed class EquipmentMatchingQueries : IEquipmentMatchingQueries
{
    private readonly IEquipmentMatchingRepository repository;
    private readonly IBrewVolumeAndEquipmentCalculator volumeCalculator;
    private readonly IQueryAccessService accessService;

    public EquipmentMatchingQueries(
        IEquipmentMatchingRepository repository,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        IQueryAccessService accessService
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.volumeCalculator =
            volumeCalculator ?? throw new ArgumentNullException(nameof(volumeCalculator));
        this.accessService =
            accessService ?? throw new ArgumentNullException(nameof(accessService));
    }

    public async Task<QueryResult<EquipmentMatchResult>> MatchEquipmentAsync(
        EquipmentMatchQuery query,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var access = this.accessService.CheckAccess(cancellationToken);
        if (access.Error is not null)
        {
            return QueryResult<EquipmentMatchResult>.Failure(access.Error);
        }

        if (query is null)
        {
            return QueryResult<EquipmentMatchResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        string? normalizedKind = null;
        if (!string.IsNullOrWhiteSpace(query.Kind))
        {
            if (
                !EquipmentCommandValidation.TryCanonicalizeVocabulary(
                    query.Kind,
                    EquipmentCommandValidation.AllowedKinds,
                    "Kind",
                    out var canonicalKind,
                    out _
                )
            )
            {
                return QueryResult<EquipmentMatchResult>.Failure(
                    new QueryError(QueryFailureKind.InvalidRequest, "Kind")
                );
            }

            normalizedKind = canonicalKind;
        }

        if (
            !TryNormalizeVolume(
                query.MashTotalVolumeWithGrainMl,
                "MashTotalVolumeWithGrainMl",
                out var mashMl,
                out var volumeError
            )
            || !TryNormalizeVolume(query.PreBoilMl, "PreBoilMl", out var preBoilMl, out volumeError)
            || !TryNormalizeVolume(
                query.PostBoilHotMl,
                "PostBoilHotMl",
                out var postBoilHotMl,
                out volumeError
            )
            || !TryNormalizeVolume(
                query.PostBoilMl,
                "PostBoilMl",
                out var postBoilMl,
                out volumeError
            )
            || !TryNormalizeVolume(
                query.IntoFermenterMl,
                "IntoFermenterMl",
                out var intoFermenterMl,
                out volumeError
            )
        )
        {
            return QueryResult<EquipmentMatchResult>.Failure(volumeError!);
        }

        if (query.MinimumPowerWatts.HasValue && query.MinimumPowerWatts.Value < 1)
        {
            return QueryResult<EquipmentMatchResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "MinimumPowerWatts")
            );
        }

        if (
            !mashMl.HasValue
            && !preBoilMl.HasValue
            && !postBoilHotMl.HasValue
            && !postBoilMl.HasValue
            && !intoFermenterMl.HasValue
            && !query.MinimumPowerWatts.HasValue
        )
        {
            return QueryResult<EquipmentMatchResult>.Failure(
                new QueryError(QueryFailureKind.InvalidRequest, "query")
            );
        }

        var normalizedQuery = new EquipmentMatchQuery(
            Kind: normalizedKind,
            MashTotalVolumeWithGrainMl: mashMl,
            PreBoilMl: preBoilMl,
            PostBoilHotMl: postBoilHotMl,
            PostBoilMl: postBoilMl,
            IntoFermenterMl: intoFermenterMl,
            MinimumPowerWatts: query.MinimumPowerWatts,
            IncludeUnserviceable: query.IncludeUnserviceable
        );

        var records = await this.repository.GetCandidatesAsync(
            access.UserId,
            normalizedQuery.Kind,
            normalizedQuery.IncludeUnserviceable,
            cancellationToken
        );

        var candidates = EquipmentMatchEvaluator.EvaluateAndRank(
            records,
            normalizedQuery,
            this.volumeCalculator
        );

        return QueryResult<EquipmentMatchResult>.Success(
            new EquipmentMatchResult(normalizedQuery, candidates)
        );
    }

    private static bool TryNormalizeVolume(
        decimal? raw,
        string fieldName,
        out decimal? normalized,
        out QueryError? error
    )
    {
        if (!raw.HasValue)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Value < 0m || raw.Value > EquipmentCommandValidation.MaxNumeric18Scale6)
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw.Value, 6, MidpointRounding.AwayFromZero);
        if (rounded < 0m || rounded > EquipmentCommandValidation.MaxNumeric18Scale6)
        {
            normalized = null;
            error = new QueryError(QueryFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }
}
