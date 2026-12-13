using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Equipment;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Models.Results;

namespace BrewBotApp.Application.Tests.Equipment;

internal sealed class EquipmentActorFake(Guid userId) : IApplicationActorContext
{
    private readonly Guid userId = userId;
    public int ReadCount { get; private set; }
    public Guid UserId
    {
        get
        {
            this.ReadCount++;
            return this.userId;
        }
    }

    public bool CanMutateDomain => false;
}

internal sealed class EquipmentRepositoryFake : IEquipmentRepository
{
    public int CallCount { get; private set; }
    public Guid OwnerId { get; private set; }
    public EquipmentListQuery? ListQuery { get; private set; }
    public EquipmentDetailsQuery? DetailQuery { get; private set; }
    public CancellationToken Token { get; private set; }
    public QueryResult<EquipmentPage> ListResult { get; set; } =
        QueryResult<EquipmentPage>.Success(
            new EquipmentPage(new EquipmentListQuery(), [], 0, false)
        );
    public QueryResult<EquipmentDetails> DetailResult { get; set; } =
        QueryResult<EquipmentDetails>.Failure(
            new QueryError(QueryFailureKind.NotFound, "EquipmentId")
        );

    public Task<QueryResult<EquipmentPage>> ListEquipmentAsync(
        Guid ownerId,
        EquipmentListQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallCount++;
        this.OwnerId = ownerId;
        this.ListQuery = query;
        this.Token = cancellationToken;
        return Task.FromResult(this.ListResult);
    }

    public Task<QueryResult<EquipmentDetails>> GetEquipmentAsync(
        Guid ownerId,
        EquipmentDetailsQuery query,
        CancellationToken cancellationToken = default
    )
    {
        this.CallCount++;
        this.OwnerId = ownerId;
        this.DetailQuery = query;
        this.Token = cancellationToken;
        return Task.FromResult(this.DetailResult);
    }
}
