using Api.Common;
using Api.Data.Entities;
using Api.Features.Collaboration;

namespace Api.Features.Sharing;

// Owns sharing authorization and domain invariants.
// Throws HTTP-agnostic DomainExceptions so GlobalExceptionHandler maps them centrally to RFC 7807 ProblemDetails.
public interface ISharingService
{
    Task<SharingSettingsDto> GetSharingAsync(Guid callerUserId, Guid documentId, CancellationToken ct = default);
    Task<VisibilityResponseDto> UpdateVisibilityAsync(Guid callerUserId, Guid documentId, UpdateVisibilityRequest request, CancellationToken ct = default);
    Task<PermissionDto> UpsertPermissionAsync(Guid callerUserId, Guid documentId, UpsertPermissionRequest request, CancellationToken ct = default);
    Task RemovePermissionAsync(Guid callerUserId, Guid documentId, Guid targetUserId, CancellationToken ct = default);
}

public sealed class SharingService(
    IPermissionRepository permissionRepository,
    IDocumentAccessService accessService,
    IDocumentAccessNotifier accessNotifier) : ISharingService
{
    public async Task<SharingSettingsDto> GetSharingAsync(
        Guid callerUserId,
        Guid documentId,
        CancellationToken ct = default)
    {
        var document = await permissionRepository.GetDocumentWithPermissionsAsync(documentId, ct)
            ?? throw new NotFoundException("Document not found.");

        await EnsureOwnerAsync(callerUserId, documentId, ct);

        var permissions = document.Permissions
            .OrderBy(p => p.CreatedAt)
            .Select(p => MapPermission(p, p.User))
            .ToList();

        return new SharingSettingsDto(
            document.Visibility.ToString(),
            document.PublicRole.ToString(),
            permissions);
    }

    public async Task<VisibilityResponseDto> UpdateVisibilityAsync(
        Guid callerUserId,
        Guid documentId,
        UpdateVisibilityRequest request,
        CancellationToken ct = default)
    {
        var document = await permissionRepository.GetDocumentAsync(documentId, ct)
            ?? throw new NotFoundException("Document not found.");

        await EnsureOwnerAsync(callerUserId, documentId, ct);

        if (!Enum.TryParse<DocumentVisibility>(request.Visibility, ignoreCase: true, out var visibility) ||
            !Enum.IsDefined(visibility))
        {
            throw new DomainValidationException(
                "Invalid visibility value.",
                new Dictionary<string, string[]> { ["visibility"] = ["Visibility must be 'Private' or 'Public'."] });
        }

        if (!Enum.TryParse<DocumentRole>(request.PublicRole, ignoreCase: true, out var publicRole) ||
            !Enum.IsDefined(publicRole))
        {
            throw new DomainValidationException(
                "Invalid public role value.",
                new Dictionary<string, string[]> { ["publicRole"] = ["PublicRole must be 'None', 'Viewer', or 'Editor'."] });
        }

        // Enforce the same invariant as PostgreSQL constraint CK_documents_public_role before hitting the DB:
        // Private documents must always have PublicRole = None; Public documents must grant Viewer or Editor.
        if (visibility == DocumentVisibility.Private && publicRole != DocumentRole.None)
        {
            throw new DomainValidationException(
                "Private documents must have PublicRole set to 'None'.",
                new Dictionary<string, string[]> { ["publicRole"] = ["Private documents must have PublicRole set to 'None'."] });
        }

        if (visibility == DocumentVisibility.Public && publicRole == DocumentRole.None)
        {
            throw new DomainValidationException(
                "Public documents must grant either 'Viewer' or 'Editor' access.",
                new Dictionary<string, string[]> { ["publicRole"] = ["Public documents must set PublicRole to 'Viewer' or 'Editor'."] });
        }

        await permissionRepository.UpdateVisibilityAsync(document, visibility, publicRole, ct);

        // Recompute roles for all active SignalR connections on this document (guests and link visitors)
        // so tightening visibility immediately downgrades or evicts affected sessions.
        await accessNotifier.SyncDocumentAccessAsync(documentId, ct);

        return new VisibilityResponseDto(visibility.ToString(), publicRole.ToString());
    }

    public async Task<PermissionDto> UpsertPermissionAsync(
        Guid callerUserId,
        Guid documentId,
        UpsertPermissionRequest request,
        CancellationToken ct = default)
    {
        var document = await permissionRepository.GetDocumentAsync(documentId, ct)
            ?? throw new NotFoundException("Document not found.");

        await EnsureOwnerAsync(callerUserId, documentId, ct);

        if (!Enum.TryParse<DocumentRole>(request.Role, ignoreCase: true, out var role) ||
            role is not (DocumentRole.Viewer or DocumentRole.Editor))
        {
            throw new DomainValidationException(
                "Collaborator role must be 'Viewer' or 'Editor'.",
                new Dictionary<string, string[]> { ["role"] = ["Role must be 'Viewer' or 'Editor'."] });
        }

        var normalizedEmail = request.Email.Trim().ToUpperInvariant();
        var targetUser = await permissionRepository.FindUserByEmailAsync(normalizedEmail, ct)
            ?? throw new NotFoundException("No user account was found with that email address.");

        // Domain invariant: owners already hold implicit Owner rights and must never appear in document_permissions.
        if (targetUser.Id == document.OwnerId)
        {
            throw new DomainValidationException(
                "The document owner already has full access.",
                new Dictionary<string, string[]> { ["email"] = ["You cannot add the document owner as a collaborator."] });
        }

        var permission = await permissionRepository.UpsertPermissionAsync(
            documentId,
            targetUser.Id,
            role,
            callerUserId,
            ct);

        // Push any live role change (e.g., Editor downgraded to Viewer) to this user's active tabs.
        await accessNotifier.SyncUserAccessAsync(documentId, targetUser.Id, ct);

        return MapPermission(permission, targetUser);
    }

    public async Task RemovePermissionAsync(
        Guid callerUserId,
        Guid documentId,
        Guid targetUserId,
        CancellationToken ct = default)
    {
        var document = await permissionRepository.GetDocumentAsync(documentId, ct)
            ?? throw new NotFoundException("Document not found.");

        await EnsureOwnerAsync(callerUserId, documentId, ct);

        if (targetUserId == document.OwnerId)
        {
            throw new DomainValidationException("Cannot remove the document owner's access.");
        }

        var removed = await permissionRepository.RemovePermissionAsync(documentId, targetUserId, ct);
        if (!removed)
        {
            throw new NotFoundException("Collaborator permission was not found.");
        }

        // Recompute the removed user's effective role and evict their live connections if access dropped to None.
        await accessNotifier.SyncUserAccessAsync(documentId, targetUserId, ct);
    }

    private async Task EnsureOwnerAsync(Guid callerUserId, Guid documentId, CancellationToken ct)
    {
        // Always delegate role resolution to DocumentAccessService so authorization stays single-sourced.
        var effectiveRole = await accessService.GetEffectiveRoleAsync(callerUserId, documentId, ct);
        if (effectiveRole != EffectiveRole.Owner)
        {
            throw new ForbiddenException("Only the document owner can manage sharing settings.");
        }
    }

    private static PermissionDto MapPermission(DocumentPermission permission, ApplicationUser user) =>
        new(
            user.Id,
            user.Email ?? string.Empty,
            user.DisplayName,
            user.AvatarUrl,
            permission.Role.ToString(),
            permission.CreatedAt);
}

