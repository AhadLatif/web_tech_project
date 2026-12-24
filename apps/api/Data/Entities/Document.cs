namespace Api.Data.Entities;

public sealed class Document
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Title { get; set; } = "Untitled Document";
    public Guid OwnerId { get; set; }
    public ApplicationUser Owner { get; set; } = null!;

    public DocumentVisibility Visibility { get; set; } = DocumentVisibility.Private;
    public DocumentRole PublicRole { get; set; } = DocumentRole.None;

    public byte[]? YjsSnapshot { get; set; }
    public long SnapshotSeq { get; set; }

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<DocumentPermission> Permissions { get; set; } = [];
    public ICollection<DocumentUpdate> Updates { get; set; } = [];
}

