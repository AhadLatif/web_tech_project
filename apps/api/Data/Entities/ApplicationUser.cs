using Microsoft.AspNetCore.Identity;

namespace Api.Data.Entities;

public sealed class ApplicationUser : IdentityUser<Guid>
{
    public string DisplayName { get; set; } = string.Empty;
    public string? AvatarUrl { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<Document> OwnedDocuments { get; set; } = [];
    public ICollection<DocumentPermission> DocumentPermissions { get; set; } = [];
}

