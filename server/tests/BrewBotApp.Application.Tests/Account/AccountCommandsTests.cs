using System.Text;
using BrewBotApp.Application.Account;
using BrewBotApp.Application.Account.Commands;
using BrewBotApp.Application.Account.Models.Commands;
using BrewBotApp.Application.Account.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Account;

public sealed class AccountCommandsTests
{
    private static readonly Guid ownerA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid deviceA = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1");

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        var repo = new WriteRepositoryFake();
        var accessService = new CommandAccessService(new Actor(ownerA));

        Assert.Throws<ArgumentNullException>(() => new AccountCommands(null!, accessService));
        Assert.Throws<ArgumentNullException>(() => new AccountCommands(repo, null!));
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.UpdateProfileAsync(null!, cts.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sut.UpdateSettingsAsync(null!, cts.Token)
        );
        Assert.Empty(repo.ProfileCalls);
        Assert.Empty(repo.SettingsCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, Guid.Empty);

        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.UpdateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await sut.UpdateSettingsAsync(null!)).Error
        );
        Assert.Empty(repo.ProfileCalls);
        Assert.Empty(repo.SettingsCalls);
    }

    [Fact]
    public async Task ReadOnly_viewer_returns_permission_denied_before_validation_and_repository()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA, canMutateDomain: false);

        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.UpdateProfileAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await sut.UpdateSettingsAsync(null!)).Error
        );
        Assert.Empty(repo.ProfileCalls);
        Assert.Empty(repo.SettingsCalls);
    }

    [Theory]
    [InlineData("command-null", "command")]
    [InlineData("IdempotencyKey-empty", "IdempotencyKey")]
    [InlineData("IdempotencyKey-nul", "IdempotencyKey")]
    [InlineData("IdempotencyKey-too-long-utf8", "IdempotencyKey")]
    [InlineData("empty-patch", "command")]
    [InlineData("DisplayName-whitespace", "DisplayName")]
    [InlineData("DisplayName-nul", "DisplayName")]
    [InlineData("DisplayName-too-long", "DisplayName")]
    [InlineData("version-zero", "ExpectedConcurrencyVersion")]
    public async Task Update_profile_validation_enforces_exact_precedence(
        string scenario,
        string expectedField
    )
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        var tooLongUtf8 = string.Concat(Enumerable.Repeat("ж", 129)); // 258 UTF-8 bytes
        UpdateAccountProfileCommand? command = scenario switch
        {
            "command-null" => null,
            "IdempotencyKey-empty" => new UpdateAccountProfileCommand(
                "   ",
                0L,
                AccountFieldPatch<string>.Unchanged
            ),
            "IdempotencyKey-nul" => new UpdateAccountProfileCommand(
                "k\0",
                0L,
                AccountFieldPatch<string>.Unchanged
            ),
            "IdempotencyKey-too-long-utf8" => new UpdateAccountProfileCommand(
                tooLongUtf8,
                0L,
                AccountFieldPatch<string>.Unchanged
            ),
            "empty-patch" => new UpdateAccountProfileCommand(
                "key-1",
                0L,
                AccountFieldPatch<string>.Unchanged
            ),
            "DisplayName-whitespace" => new UpdateAccountProfileCommand(
                "key-1",
                0L,
                AccountFieldPatch<string>.Set("   ")
            ),
            "DisplayName-nul" => new UpdateAccountProfileCommand(
                "key-1",
                0L,
                AccountFieldPatch<string>.Set("abc\0")
            ),
            "DisplayName-too-long" => new UpdateAccountProfileCommand(
                "key-1",
                0L,
                AccountFieldPatch<string>.Set(new string('x', 201))
            ),
            "version-zero" => new UpdateAccountProfileCommand(
                "key-1",
                0L,
                AccountFieldPatch<string>.Set("Ivan")
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await sut.UpdateProfileAsync(command!);

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.ProfileCalls);
    }

    [Fact]
    public async Task Update_profile_trims_allows_clear_and_computes_deterministic_hash()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);
        var max256Key = new string('k', 256);

        await sut.UpdateProfileAsync(
            new UpdateAccountProfileCommand(
                $" {max256Key} ",
                1L,
                AccountFieldPatch<string>.Set("  Brewer One  ")
            )
        );
        await sut.UpdateProfileAsync(
            new UpdateAccountProfileCommand("key-clear", 1L, AccountFieldPatch<string>.Clear)
        );

        Assert.Equal(2, repo.ProfileCalls.Count);
        var setCall = repo.ProfileCalls[0].Prepared;
        Assert.Equal(max256Key, setCall.IdempotencyKey);
        Assert.Equal("Brewer One", setCall.DisplayName.Value);
        Assert.True(setCall.DisplayName.IsSpecified);

        var clearCall = repo.ProfileCalls[1].Prepared;
        Assert.True(clearCall.DisplayName.IsSpecified);
        Assert.Null(clearCall.DisplayName.Value);
        Assert.NotEqual(setCall.RequestHash, clearCall.RequestHash);
    }

    [Theory]
    [InlineData("command-null", "command")]
    [InlineData("IdempotencyKey-empty", "IdempotencyKey")]
    [InlineData("empty-patch", "command")]
    [InlineData("TimeZone-clear", "TimeZone")]
    [InlineData("TimeZone-windows-only", "TimeZone")]
    [InlineData("TimeZone-invalid", "TimeZone")]
    [InlineData("Language-clear", "Language")]
    [InlineData("Language-too-long", "Language")]
    [InlineData("Language-invalid", "Language")]
    [InlineData("UnitSystem-clear", "UnitSystem")]
    [InlineData("UnitSystem-invalid", "UnitSystem")]
    [InlineData("DensityUnit-clear", "DensityUnit")]
    [InlineData("DensityUnit-invalid", "DensityUnit")]
    [InlineData("DensityMethod-invalid", "DensityMethod")]
    [InlineData("DefaultDensityDeviceId-empty", "DefaultDensityDeviceId")]
    [InlineData("RemindersEnabled-clear", "RemindersEnabled")]
    [InlineData("RepeatSeconds-clear", "RepeatSeconds")]
    [InlineData("RepeatSeconds-zero", "RepeatSeconds")]
    [InlineData("RepeatSeconds-above-max", "RepeatSeconds")]
    [InlineData("Create-without-timezone", "TimeZone")]
    [InlineData("Version-zero", "ExpectedConcurrencyVersion")]
    public async Task Update_settings_validation_enforces_exact_precedence(
        string scenario,
        string expectedField
    )
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        UpdateAccountSettingsCommand? command = scenario switch
        {
            "command-null" => null,
            "IdempotencyKey-empty" => new UpdateAccountSettingsCommand("  ", null),
            "empty-patch" => new UpdateAccountSettingsCommand("key-1", null),
            "TimeZone-clear" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                TimeZone: AccountFieldPatch<string>.Clear
            ),
            "TimeZone-windows-only" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                TimeZone: AccountFieldPatch<string>.Set("Russian Standard Time")
            ),
            "TimeZone-invalid" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                TimeZone: AccountFieldPatch<string>.Set("Mars/Olympus")
            ),
            "Language-clear" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                Language: AccountFieldPatch<string>.Clear
            ),
            "Language-too-long" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                Language: AccountFieldPatch<string>.Set("en-Latn-US-extra1")
            ),
            "Language-invalid" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                Language: AccountFieldPatch<string>.Set("123")
            ),
            "UnitSystem-clear" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                UnitSystem: AccountFieldPatch<string>.Clear
            ),
            "UnitSystem-invalid" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                UnitSystem: AccountFieldPatch<string>.Set("SI")
            ),
            "DensityUnit-clear" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                DensityUnit: AccountFieldPatch<string>.Clear
            ),
            "DensityUnit-invalid" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                DensityUnit: AccountFieldPatch<string>.Set("Plato")
            ),
            "DensityMethod-invalid" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                DensityMethod: AccountFieldPatch<string>.Set("Digital")
            ),
            "DefaultDensityDeviceId-empty" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(Guid.Empty)
            ),
            "RemindersEnabled-clear" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                RemindersEnabled: AccountFieldPatch<bool?>.Clear
            ),
            "RepeatSeconds-clear" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                RepeatSeconds: AccountFieldPatch<int?>.Clear
            ),
            "RepeatSeconds-zero" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                RepeatSeconds: AccountFieldPatch<int?>.Set(0)
            ),
            "RepeatSeconds-above-max" => new UpdateAccountSettingsCommand(
                "key-1",
                1L,
                RepeatSeconds: AccountFieldPatch<int?>.Set(86401)
            ),
            "Create-without-timezone" => new UpdateAccountSettingsCommand(
                "key-1",
                null,
                Language: AccountFieldPatch<string>.Set("ru")
            ),
            "Version-zero" => new UpdateAccountSettingsCommand(
                "key-1",
                0L,
                Language: AccountFieldPatch<string>.Set("ru")
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await sut.UpdateSettingsAsync(command!);

        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Empty(repo.SettingsCalls);
    }

    [Theory]
    [InlineData("UTC")]
    [InlineData("Etc/UTC")]
    [InlineData("Europe/Moscow")]
    [InlineData("America/New_York")]
    public async Task Valid_iana_timezones_and_normalized_settings_produce_identical_hashes_across_casing(
        string timeZone
    )
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        await sut.UpdateSettingsAsync(
            new UpdateAccountSettingsCommand(
                "k1",
                null,
                TimeZone: AccountFieldPatch<string>.Set($" {timeZone} "),
                Language: AccountFieldPatch<string>.Set("EN-us"),
                UnitSystem: AccountFieldPatch<string>.Set("imperial"),
                DensityUnit: AccountFieldPatch<string>.Set("sg"),
                DensityMethod: AccountFieldPatch<string>.Set("refractometer"),
                DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(deviceA),
                RemindersEnabled: AccountFieldPatch<bool?>.Set(false),
                RepeatSeconds: AccountFieldPatch<int?>.Set(86400)
            )
        );
        await sut.UpdateSettingsAsync(
            new UpdateAccountSettingsCommand(
                "k2",
                null,
                TimeZone: AccountFieldPatch<string>.Set(timeZone),
                Language: AccountFieldPatch<string>.Set("en-US"),
                UnitSystem: AccountFieldPatch<string>.Set("Imperial"),
                DensityUnit: AccountFieldPatch<string>.Set("SG"),
                DensityMethod: AccountFieldPatch<string>.Set("Refractometer"),
                DefaultDensityDeviceId: AccountFieldPatch<Guid?>.Set(deviceA),
                RemindersEnabled: AccountFieldPatch<bool?>.Set(false),
                RepeatSeconds: AccountFieldPatch<int?>.Set(86400)
            )
        );

        Assert.Equal(2, repo.SettingsCalls.Count);
        var p1 = repo.SettingsCalls[0].Prepared;
        var p2 = repo.SettingsCalls[1].Prepared;
        Assert.Equal(timeZone, p1.TimeZone.Value);
        Assert.Equal("en-US", p1.Language.Value);
        Assert.Equal("Imperial", p1.UnitSystem.Value);
        Assert.Equal("SG", p1.DensityUnit.Value);
        Assert.Equal("Refractometer", p1.DensityMethod.Value);
        Assert.Equal(p1.RequestHash, p2.RequestHash);
    }

    [Fact]
    public async Task Repository_results_errors_and_commit_unknown_exception_propagate()
    {
        var repo = new WriteRepositoryFake();
        var sut = CreateSut(repo, ownerA);

        repo.NextException = new CommitOutcomeUnknownException(
            new InvalidOperationException("lost")
        );
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            sut.UpdateProfileAsync(
                new UpdateAccountProfileCommand("k1", 1L, AccountFieldPatch<string>.Set("Alex"))
            )
        );
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            sut.UpdateSettingsAsync(
                new UpdateAccountSettingsCommand(
                    "k2",
                    null,
                    TimeZone: AccountFieldPatch<string>.Set("UTC")
                )
            )
        );

        repo.NextException = null;
        var now = new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);
        repo.ProfileResult = CommandResult<UpdateAccountProfileResult>.Success(
            new UpdateAccountProfileResult(Guid.NewGuid(), ownerA, "Alex", 2L, now, now, false)
        );
        var profileRes = await sut.UpdateProfileAsync(
            new UpdateAccountProfileCommand("k3", 1L, AccountFieldPatch<string>.Set("Alex"))
        );
        Assert.True(profileRes.IsSuccess);
        Assert.Equal(ownerA, repo.ProfileCalls.Last().OwnerId);
    }

    private static AccountCommands CreateSut(
        WriteRepositoryFake repo,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repo, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId { get; } = userId;

        public bool CanMutateDomain { get; } = canMutateDomain;
    }

    private sealed class WriteRepositoryFake : IAccountWriteRepository
    {
        public Exception? NextException { get; set; }
        public CommandResult<UpdateAccountProfileResult>? ProfileResult { get; set; }
        public CommandResult<UpdateAccountSettingsResult>? SettingsResult { get; set; }
        public List<(Guid OwnerId, PreparedAccountProfileUpdate Prepared)> ProfileCalls { get; } =
        [];
        public List<(Guid OwnerId, PreparedAccountSettingsUpdate Prepared)> SettingsCalls { get; } =
        [];

        public Task<CommandResult<UpdateAccountProfileResult>> UpdateProfileAsync(
            Guid ownerId,
            PreparedAccountProfileUpdate update,
            CancellationToken cancellationToken = default
        )
        {
            this.ProfileCalls.Add((ownerId, update));
            if (this.NextException is not null)
            {
                return Task.FromException<CommandResult<UpdateAccountProfileResult>>(
                    this.NextException
                );
            }

            return Task.FromResult(
                this.ProfileResult
                    ?? CommandResult<UpdateAccountProfileResult>.Failure(
                        new CommandError(CommandFailureKind.NotFound, "UserId")
                    )
            );
        }

        public Task<CommandResult<UpdateAccountSettingsResult>> UpdateSettingsAsync(
            Guid ownerId,
            PreparedAccountSettingsUpdate update,
            CancellationToken cancellationToken = default
        )
        {
            this.SettingsCalls.Add((ownerId, update));
            if (this.NextException is not null)
            {
                return Task.FromException<CommandResult<UpdateAccountSettingsResult>>(
                    this.NextException
                );
            }

            return Task.FromResult(
                this.SettingsResult
                    ?? CommandResult<UpdateAccountSettingsResult>.Failure(
                        new CommandError(CommandFailureKind.NotFound, "UserId")
                    )
            );
        }
    }
}
