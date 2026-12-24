namespace Api.Data.Entities;

public sealed class DocumentPermission
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid DocumentId { get; set; }
    public Document Document { get; set; } = null!;

    public Guid UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public DocumentRole Role { get; set; }
    public Guid? GrantedById { get; set; }
    public ApplicationUser? GrantedBy { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

