namespace Api.Data.Entities;

public sealed class DocumentUpdate
{
    public long Id { get; set; }
    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;

    public Guid? ActorUserId { get; set; }
    public ApplicationUser? ActorUser { get; set; }

    public byte[] UpdateData { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

