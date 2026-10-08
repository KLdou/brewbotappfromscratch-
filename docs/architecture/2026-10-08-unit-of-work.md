# Unit of Work usage

`IUnitOfWork` is scoped with `BrewBotDbContext`. Application consumers resolved from the same
dependency-injection scope share both instances. A new scope gets a new context and Unit of Work.
Commands choose their own save and transaction boundary.

Use direct saves when each save may commit independently:

```csharp
await unitOfWork.SaveChangesAsync(cancellationToken);
```

Without an explicit transaction, each call uses EF Core's ordinary atomic `SaveChangesAsync`
behavior. Multiple saves are allowed, and a successful earlier save remains committed if a later
operation fails.

Use a transaction when several writes must commit together:

```csharp
await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);

// Change tracked domain records, including changes made by other scoped consumers.
await unitOfWork.SaveChangesAsync(cancellationToken);

// Commit performs one final save, then commits the provider transaction.
await transaction.CommitAsync(cancellationToken);
```

Saves inside the explicit transaction flush SQL but remain invisible to other connections until
commit. Disposing an uncommitted transaction attempts rollback. That rollback invalidates the Unit
of Work, so the same tracked state cannot be saved later. Disposing the dependency-injection scope
with a forgotten active transaction also attempts rollback.

A persistence failure invalidates further writes. In particular, catching a failed save does not
make it safe to commit the transaction. Cancellation before commit begins rolls back. Once the
provider commit call starts, an error is reported as `CommitOutcomeUnknownException`; callers must
not retry or compensate automatically because PostgreSQL may have committed before the response
was lost.

Transaction rollback and disposal each have bounded cleanup time. Implicit asynchronous disposal
does not throw cleanup errors over an exception already leaving the caller's `await using` body;
cleanup faults are reported through .NET tracing and invalidate the Unit of Work. If commit is
confirmed but transaction disposal fails, the successful commit is still returned and the Unit of
Work rejects later writes in that scope.

`ExecuteAsync` remains as an optional one-shot compatibility adapter for existing persistence
fixtures. New application code can use the direct methods and does not need to wrap work in a
callback.

The [acceptance record](2026-10-08-unit-of-work-verification.md) lists the selected tests,
real PostgreSQL evidence, cleanup result and review disposition.
