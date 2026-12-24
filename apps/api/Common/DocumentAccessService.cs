using Api.Data;
using Api.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Api.Common;

public interface IDocumentAccessService
{
    Task<EffectiveRole> GetEffectiveRoleAsync(
        Guid? userId,
        Guid documentId,
        CancellationToken ct = default);
}

public sealed class DocumentAccessService(AppDbContext dbContext) : IDocumentAccessService
{
    public async Task<EffectiveRole> GetEffectiveRoleAsync(
        Guid? userId,
        Guid documentId,
        CancellationToken ct = default)
    {
        var doc = await dbContext.Documents
            .AsNoTracking()
            .Where(d => d.Id == documentId)
            .Select(d => new { d.OwnerId, d.Visibility, d.PublicRole })
            .FirstOrDefaultAsync(ct);

        if (doc is null)
        {
            return EffectiveRole.None;
        }

        if (userId.HasValue && doc.OwnerId == userId.Value)
        {
            return EffectiveRole.Owner;
        }

        if (userId.HasValue)
        {
            var explicitRole = await dbContext.DocumentPermissions
                .AsNoTracking()
                .Where(p => p.DocumentId == documentId && p.UserId == userId.Value)
                .Select(p => (DocumentRole?)p.Role)
                .FirstOrDefaultAsync(ct);

            if (explicitRole == DocumentRole.Editor)
            {
                return EffectiveRole.Editor;
            }

            if (explicitRole == DocumentRole.Viewer)
            {
                return doc.Visibility == DocumentVisibility.Public && doc.PublicRole == DocumentRole.Editor
                    ? EffectiveRole.Editor
                    : EffectiveRole.Viewer;
            }
        }

        if (doc.Visibility == DocumentVisibility.Public)
        {
            return doc.PublicRole switch
            {
                DocumentRole.Editor => EffectiveRole.Editor,
                DocumentRole.Viewer => EffectiveRole.Viewer,
                _ => EffectiveRole.None
            };
        }

        return EffectiveRole.None;
    }
}

