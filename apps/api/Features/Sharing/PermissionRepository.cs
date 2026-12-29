using Api.Common;
using Api.Data;
using Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Api.Features.Sharing;

// Focused repository scoped strictly to sharing/permission queries.
// Keeps EF Core and PostgreSQL details out of SharingService and SharingController.
public interface IPermissionRepository
{
    Task<Document?> GetDocumentWithPermissionsAsync(Guid documentId, CancellationToken ct = default);
    Task<Document?> GetDocumentAsync(Guid documentId, CancellationToken ct = default);
    Task<ApplicationUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken ct = default);
    Task UpdateVisibilityAsync(Document document, DocumentVisibility visibility, DocumentRole publicRole, CancellationToken ct = default);
    Task<DocumentPermission> UpsertPermissionAsync(Guid documentId, Guid userId, DocumentRole role, Guid grantedById, CancellationToken ct = default);
    Task<bool> RemovePermissionAsync(Guid documentId, Guid userId, CancellationToken ct = default);
}

public sealed class PermissionRepository(AppDbContext dbContext) : IPermissionRepository
{
    public async Task<Document?> GetDocumentWithPermissionsAsync(Guid documentId, CancellationToken ct = default)
    {
        // AsNoTracking avoids change-tracker overhead on read-only sharing dialog loads.
        return await dbContext.Documents
            .AsNoTracking()
            .Include(d => d.Permissions)
                .ThenInclude(p => p.User)
            .FirstOrDefaultAsync(d => d.Id == documentId, ct);
    }

    public async Task<Document?> GetDocumentAsync(Guid documentId, CancellationToken ct = default)
    {
        return await dbContext.Documents
            .FirstOrDefaultAsync(d => d.Id == documentId, ct);
    }

    public async Task<ApplicationUser?> FindUserByEmailAsync(string normalizedEmail, CancellationToken ct = default)
    {
        // Query ASP.NET Core Identity's indexed NormalizedEmail column for case-insensitive lookup.
        return await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.NormalizedEmail == normalizedEmail, ct);
    }

    public async Task UpdateVisibilityAsync(
        Document document,
        DocumentVisibility visibility,
        DocumentRole publicRole,
        CancellationToken ct = default)
    {
        document.Visibility = visibility;
        document.PublicRole = publicRole;
        document.UpdatedAt = DateTimeOffset.UtcNow;

        await dbContext.SaveChangesAsync(ct);
    }

    public async Task<DocumentPermission> UpsertPermissionAsync(
        Guid documentId,
        Guid userId,
        DocumentRole role,
        Guid grantedById,
        CancellationToken ct = default)
    {
        var existing = await dbContext.DocumentPermissions
            .FirstOrDefaultAsync(p => p.DocumentId == documentId && p.UserId == userId, ct);

        if (existing is not null)
        {
            existing.Role = role;
            existing.GrantedById = grantedById;
            await dbContext.SaveChangesAsync(ct);
            return existing;
        }

        var permission = new DocumentPermission
        {
            DocumentId = documentId,
            UserId = userId,
            Role = role,
            GrantedById = grantedById
        };

        dbContext.DocumentPermissions.Add(permission);

        try
        {
            await dbContext.SaveChangesAsync(ct);
            return permission;
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation(out _))
        {
            // Translate PostgreSQL 23505 race condition into a clean domain conflict (HTTP 409)
            // instead of leaking a raw database exception as HTTP 500.
            throw new ConflictException("Permission for this user was modified concurrently. Please retry.", ex);
        }
    }

    public async Task<bool> RemovePermissionAsync(Guid documentId, Guid userId, CancellationToken ct = default)
    {
        var permission = await dbContext.DocumentPermissions
            .FirstOrDefaultAsync(p => p.DocumentId == documentId && p.UserId == userId, ct);

        if (permission is null)
        {
            return false;
        }

        dbContext.DocumentPermissions.Remove(permission);
        await dbContext.SaveChangesAsync(ct);
        return true;
    }
}

