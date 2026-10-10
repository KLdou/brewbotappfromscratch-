using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.TestSupport.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Postgres.IntegrationTests.Persistence;

public sealed class UnitOfWorkRegistrationDatabaseTests(OwnedPersistenceFixture fixture)
    : IClassFixture<OwnedPersistenceFixture>
{
    private static CanonicalIngredientRow CreateCanonical(
        Guid id,
        string key,
        string name = "Registration proof"
    )
    {
        var now = DateTimeOffset.UtcNow;
        return new CanonicalIngredientRow
        {
            Id = id,
            CanonicalKey = key,
            Kind = "Malt",
            Name = name,
            Aliases = [],
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    private static void CollaboratorRegisterSingle(
        IUnitOfWork unitOfWork,
        CanonicalIngredientRow row
    )
    {
        unitOfWork.Add(row);
    }

    private static void CollaboratorRegisterMultiple(
        IUnitOfWork unitOfWork,
        IEnumerable<CanonicalIngredientRow> rows
    )
    {
        unitOfWork.AddRange(rows);
    }

    private static void CollaboratorRemoveSingle(IUnitOfWork unitOfWork, CanonicalIngredientRow row)
    {
        unitOfWork.Remove(row);
    }

    private static void CollaboratorRemoveMultiple(
        IUnitOfWork unitOfWork,
        IEnumerable<CanonicalIngredientRow> rows
    )
    {
        unitOfWork.RemoveRange(rows);
    }

    [Fact]
    public async Task Collaborators_register_adds_and_removes_pending_until_saved_to_postgresql()
    {
        var prefix = $"rep01.collaborators.{Guid.NewGuid():N}";
        var id1 = Guid.NewGuid();
        var id2 = Guid.NewGuid();
        var id3 = Guid.NewGuid();
        var ids = new[] { id1, id2, id3 };

        var row1 = CreateCanonical(id1, $"{prefix}.1");
        var row2 = CreateCanonical(id2, $"{prefix}.2");
        var row3 = CreateCanonical(id3, $"{prefix}.3");

        await using var context = fixture.CreateRuntimeContext();
        await using var unitOfWork = new EfUnitOfWork(context, TimeProvider.System);

        // Independent collaborator 1 registers 1 row, collaborator 2 registers 2 rows.
        CollaboratorRegisterSingle(unitOfWork, row1);
        CollaboratorRegisterMultiple(unitOfWork, [row2, row3]);

        // A fresh context sees zero rows before SaveChanges.
        await using (var beforeSave = fixture.CreateRuntimeContext())
        {
            var countBefore = await beforeSave.CanonicalIngredients.CountAsync(x =>
                ids.Contains(x.Id)
            );
            Assert.Equal(0, countBefore);
        }

        // Save changes.
        await unitOfWork.SaveChangesAsync();

        // A fresh context sees all three rows after SaveChanges.
        await using (var afterSave = fixture.CreateRuntimeContext())
        {
            var countAfter = await afterSave.CanonicalIngredients.CountAsync(x =>
                ids.Contains(x.Id)
            );
            Assert.Equal(3, countAfter);
        }

        // Remove single and remove multiple.
        CollaboratorRemoveSingle(unitOfWork, row1);
        CollaboratorRemoveMultiple(unitOfWork, [row2, row3]);

        // Fresh context still sees three rows until the next save.
        await using (var beforeRemoveSave = fixture.CreateRuntimeContext())
        {
            var countBeforeRemoveSave = await beforeRemoveSave.CanonicalIngredients.CountAsync(x =>
                ids.Contains(x.Id)
            );
            Assert.Equal(3, countBeforeRemoveSave);
        }

        // Save removal changes.
        await unitOfWork.SaveChangesAsync();

        // Fresh context sees zero rows after save.
        await using (var afterRemoveSave = fixture.CreateRuntimeContext())
        {
            var countAfterRemoveSave = await afterRemoveSave.CanonicalIngredients.CountAsync(x =>
                ids.Contains(x.Id)
            );
            Assert.Equal(0, countAfterRemoveSave);
        }
    }

    [Fact]
    public async Task Explicit_transaction_registration_rolls_back_when_uncommitted_and_persists_when_committed()
    {
        var prefix = $"rep01.tx.{Guid.NewGuid():N}";
        var originalId = Guid.NewGuid();
        var originalKey = $"{prefix}.original";
        var originalRow = CreateCanonical(originalId, originalKey, "Original Row");

        // Seed original row.
        await using (var seedContext = fixture.CreateRuntimeContext())
        {
            seedContext.CanonicalIngredients.Add(originalRow);
            await seedContext.SaveChangesAsync();
        }

        var uncommittedNewId = Guid.NewGuid();
        var uncommittedNewKey = $"{prefix}.uncommitted-new";
        var uncommittedNewRow = CreateCanonical(
            uncommittedNewId,
            uncommittedNewKey,
            "Uncommitted New"
        );

        // Part 1: stage remove + add inside an uncommitted transaction, flush, dispose without commit.
        await using (var uncommittedContext = fixture.CreateRuntimeContext())
        await using (var uncommittedUow = new EfUnitOfWork(uncommittedContext, TimeProvider.System))
        {
            await using (var tx = await uncommittedUow.BeginTransactionAsync())
            {
                var existing = await uncommittedUow
                    .GetTable<CanonicalIngredientRow>()
                    .SingleAsync(x => x.Id == originalId);
                uncommittedUow.Remove(existing);
                uncommittedUow.Add(uncommittedNewRow);

                await uncommittedUow.SaveChangesAsync(); // flushed inside transaction

                // Deliberately disposing transaction without commit.
            }
        }

        // Verify: original row survives, uncommitted new row is absent.
        await using (var verifyRollback = fixture.CreateRuntimeContext())
        {
            var originalSurvives = await verifyRollback.CanonicalIngredients.AnyAsync(x =>
                x.Id == originalId
            );
            var uncommittedAbsent = await verifyRollback.CanonicalIngredients.AnyAsync(x =>
                x.Id == uncommittedNewId
            );

            Assert.True(
                originalSurvives,
                "Original row must survive uncommitted transaction rollback."
            );
            Assert.False(
                uncommittedAbsent,
                "New row flushed in uncommitted transaction must not be present."
            );
        }

        var committedNewId = Guid.NewGuid();
        var committedNewKey = $"{prefix}.committed-new";
        var committedNewRow = CreateCanonical(committedNewId, committedNewKey, "Committed New");

        // Part 2: fresh context & fresh UoW for the committed case.
        await using (var committedContext = fixture.CreateRuntimeContext())
        await using (var committedUow = new EfUnitOfWork(committedContext, TimeProvider.System))
        {
            await using (var tx = await committedUow.BeginTransactionAsync())
            {
                var existing = await committedUow
                    .GetTable<CanonicalIngredientRow>()
                    .SingleAsync(x => x.Id == originalId);
                committedUow.Remove(existing);
                committedUow.Add(committedNewRow);

                await committedUow.SaveChangesAsync();
                await tx.CommitAsync();
            }
        }

        // Verify: original row is removed, committed new row is present.
        await using (var verifyCommit = fixture.CreateRuntimeContext())
        {
            var originalRemoved = !await verifyCommit.CanonicalIngredients.AnyAsync(x =>
                x.Id == originalId
            );
            var committedPresent = await verifyCommit.CanonicalIngredients.AnyAsync(x =>
                x.Id == committedNewId
            );

            Assert.True(
                originalRemoved,
                "Original row must be removed after committed transaction."
            );
            Assert.True(committedPresent, "Committed new row must be present in PostgreSQL.");
        }
    }
}
