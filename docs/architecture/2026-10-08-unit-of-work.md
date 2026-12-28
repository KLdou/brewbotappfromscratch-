# Unit of Work usage

`IUnitOfWork` is scoped with `BrewBotDbContext`. Application consumers resolved from the same
dependency-injection scope share both instances. A new scope gets a new context and Unit of Work.
Commands choose their own save and transaction boundary.

Use direct saves when each save may commit independently:

```csharp
await unitOfWork.SaveChangesAsync(cancellationToken);
```

For queries, use the mapped EF set supplied by the same scoped Unit of Work:

```csharp
var ingredients = await unitOfWork.GetTable<CanonicalIngredientRow>()
    .Where(row => row.Kind == "Malt")
    .OrderBy(row => row.Name)
    .Select(row => new { row.Id, row.Name })
    .ToArrayAsync(cancellationToken);
```

`GetTable<T>()` returns an EF-backed `IQueryable<T>`; filtering, ordering, projection,
async execution and EF query extensions remain provider-backed. Entity queries are tracked by
default, so edits to returned entities participate in this Unit of Work's later save or commit.
`GetTable<T>()` does not enable lazy-loading proxies or `ILazyLoader`; navigation data should be
requested explicitly with a projection or `Include`/`ThenInclude` when needed. Prefer projections
for screen-shaped results, and avoid implicit navigation loads that can create N+1 database calls
or broad includes that load unrelated data. Use EF's `AsNoTracking()` for read-only entity results.
The query borrows the scoped context:
acquire and execute it while the Unit of Work scope is alive, and do not execute concurrent
operations on that context. It does not keep the context alive or save changes by itself.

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

## Scope boundary per independent command

Any future command host (such as an HTTP/Telegram handler or multi-tool loop) owns a fresh
dependency-injection scope for each independent write or tool invocation, including after an
expected domain refusal that follows an in-transaction flush (for example, a post-flush
`InvalidData` refusal from automatic actual-result recalculation during measurement or boil-step
writes). Disposing the uncommitted transaction after a flush rolls back and intentionally poisons
that Unit of Work so rolled-back tracked entities in `BrewBotDbContext` cannot leak into later
writes; any subsequent call on the same Unit of Work is rejected before mutation with
`InvalidOperationException`. Before executing another independent command, the host must dispose
the previous scope and create a new scope so `IUnitOfWork`, `BrewBotDbContext`, and write
repositories are resolved anew. Never reset or reuse a poisoned Unit of Work, and do not treat
creating a fresh scope as an automatic retry of the refused command.

Clean no-write exits are distinct: when a command exits before any flush or pending change (such as
an idempotency replay, confirmation-required preview, or pre-flush validation refusal) and calls
`RollbackCleanAsync`, the transaction rolls back without poisoning the Unit of Work. Calling
`RollbackCleanAsync` after a flush, pending change, or fault is rejected and poisons the Unit of
Work; the rollback and poisoning rules above are never weakened.

A persistence failure invalidates further writes. In particular, catching a failed save does not
make it safe to commit the transaction. Similarly, an observed server query or transport failure
invalidates the Unit of Work: catching a query error (including synchronous LINQ materialization,
in-flight cancellation during query execution or streaming reader enumeration, and injected late
reader database errors) does not allow subsequent saves or commits, and `CommitAsync()` rejects
the faulted state before provider COMMIT. An active transaction handle can still be rolled back
and disposed cleanly without masking escaping errors. Pure client-side errors (such as untranslatable
LINQ expressions, cardinality mismatches, or top-level projection failures) and queries pre-cancelled
before command acquisition do not falsely claim a database fault, allowing healthy transactions to
commit with uncancelled tokens. Cancellation before commit begins rolls back. Once the provider commit
call starts, an error is reported as `CommitOutcomeUnknownException`; callers must not retry or
compensate automatically because PostgreSQL may have committed before the response was lost.

Caller waits for transaction rollback and disposal each have independent 5-second deadlines.
Ownership of operations that outlive a deadline remains the separate INF-06/07 checkpoint. Implicit
asynchronous disposal does not throw cleanup errors over an exception already leaving the
caller's `await using` body; cleanup faults invalidate the Unit of Work.

Internal best-effort diagnostics report the operation phase and exception type. A throwing
TraceListener cannot replace confirmed commit success, mask an escaping body exception or
prevent remaining cleanup stages. Each collected failure is reported independently. Diagnostic
delivery may be lost when a sink fails. If commit is confirmed but transaction disposal fails,
the successful commit is still returned and the Unit of Work rejects later writes in that scope.

`ExecuteAsync` remains as an optional one-shot compatibility adapter for existing persistence
fixtures. New application code can use the direct methods and does not need to wrap work in a
callback.

The [acceptance record](2026-10-08-unit-of-work-verification.md) lists the selected tests,
real PostgreSQL evidence, cleanup result and review disposition.
