using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Repositories;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewPlanReadGuardTests
{
    private static readonly Guid owner = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid plan = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid revision = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid foreign = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly DateTimeOffset frozenAt = new(2026, 10, 13, 9, 5, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("missing")]
    [InlineData("empty-current")]
    [InlineData("different-id")]
    [InlineData("different-owner")]
    [InlineData("different-plan")]
    [InlineData("missing-number")]
    [InlineData("zero-number")]
    [InlineData("negative-number")]
    public void Invalid_current_context_has_priority_over_freeze_error(string defect)
    {
        var result = BrewPlanReadGuard.ValidateRoot(
            owner,
            plan,
            defect == "empty-current" ? Guid.Empty : revision,
            foreign,
            null,
            defect == "missing" ? null
                : defect == "different-id" ? foreign
                : revision,
            defect == "different-owner" ? foreign : owner,
            defect == "different-plan" ? foreign : plan,
            defect == "missing-number" ? null
                : defect == "zero-number" ? 0
                : defect == "negative-number" ? -1
                : 2
        );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId"), result);
    }

    [Theory]
    [InlineData("timestamp-only")]
    [InlineData("pointer-only")]
    [InlineData("different-pointer")]
    public void Incoherent_freeze_pointer_is_invalid(string defect)
    {
        var result = BrewPlanReadGuard.ValidateRoot(
            owner,
            plan,
            revision,
            defect == "timestamp-only" ? null
                : defect == "different-pointer" ? foreign
                : revision,
            defect == "pointer-only" ? null : frozenAt,
            revision,
            owner,
            plan,
            2
        );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "FrozenRevisionId"), result);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Exact_current_context_is_valid_with_or_without_matching_freeze(bool frozen)
    {
        Assert.Null(
            BrewPlanReadGuard.ValidateRoot(
                owner,
                plan,
                revision,
                frozen ? revision : null,
                frozen ? frozenAt : null,
                revision,
                owner,
                plan,
                2
            )
        );
    }
}
