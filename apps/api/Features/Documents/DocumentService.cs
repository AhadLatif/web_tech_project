using Api.Common;
using Api.Data.Entities;
using Api.Features.Collaboration;
using Microsoft.Extensions.Logging;

namespace Api.Features.Documents;

public interface IDocumentService
{
    Task<DocumentDetailDto> CreateAsync(Guid userId, string? title, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentSummaryDto>> GetOwnedAsync(Guid userId, CancellationToken ct = default);
    Task<IReadOnlyList<SharedDocumentSummaryDto>> GetSharedAsync(Guid userId, CancellationToken ct = default);
    Task<DocumentDetailDto> GetAsync(Guid? userId, Guid id, CancellationToken ct = default);
    Task<DocumentDetailDto> RenameAsync(Guid userId, Guid id, string title, CancellationToken ct = default);
    Task DeleteAsync(Guid userId, Guid id, CancellationToken ct = default);
}

public sealed class DocumentService(
    IDocumentRepository repository,
    IDocumentAccessService accessService,
    IDocumentAccessNotifier accessNotifier,
    ILogger<DocumentService> logger) : IDocumentService
{
    public async Task<DocumentDetailDto> CreateAsync(
        Guid userId, string? title, CancellationToken ct = default)
    {
        var document = new Document
        {
            OwnerId = userId,
            Title = ValidateTitle(title ?? "Untitled Document")
        };

        await repository.AddAsync(document, ct);
        await repository.SaveAsync(ct);

        logger.LogInformation(
            "Document created. DocumentId={DocumentId} UserId={UserId}",
            document.Id,
            userId);

        return await GetAsync(userId, document.Id, ct);
    }

    public Task<IReadOnlyList<DocumentSummaryDto>> GetOwnedAsync(
        Guid userId, CancellationToken ct = default)
    {
        return repository.GetOwnedAsync(userId, ct);
    }

    public async Task<IReadOnlyList<SharedDocumentSummaryDto>> GetSharedAsync(
        Guid userId, CancellationToken ct = default)
    {
        var documents = await repository.GetSharedAsync(userId, ct);

        return documents.Select(d =>
        {
            var canEdit = d.Role == DocumentRole.Editor ||
                (d.Visibility == DocumentVisibility.Public &&
                 d.PublicRole == DocumentRole.Editor);

            var role = canEdit ? EffectiveRole.Editor : EffectiveRole.Viewer;

            return new SharedDocumentSummaryDto(
                d.Id,
                d.Title,
                d.OwnerName,
                role.ToString(),
                d.UpdatedAt);
        }).ToList();
    }

    public async Task<DocumentDetailDto> GetAsync(
        Guid? userId, Guid id, CancellationToken ct = default)
    {
        var document = await repository.GetMetadataAsync(id, ct)
            ?? throw new NotFoundException("Document not found.");

        var role = await accessService.GetEffectiveRoleAsync(userId, id, ct);

        if (role == EffectiveRole.None)
        {
            throw new ForbiddenException();
        }

        return MapDetail(document, role);
    }

    public async Task<DocumentDetailDto> RenameAsync(
        Guid userId, Guid id, string title, CancellationToken ct = default)
    {
        var document = await repository.GetByIdAsync(id, ct)
            ?? throw new NotFoundException("Document not found.");

        var role = await accessService.GetEffectiveRoleAsync(userId, id, ct);

        if (role is not (EffectiveRole.Owner or EffectiveRole.Editor))
        {
            throw new ForbiddenException();
        }

        document.Title = ValidateTitle(title);
        document.UpdatedAt = DateTimeOffset.UtcNow;

        await repository.SaveAsync(ct);

        logger.LogInformation(
            "Document renamed. DocumentId={DocumentId} UserId={UserId}",
            id,
            userId);

        return await GetAsync(userId, id, ct);
    }

    public async Task DeleteAsync(
        Guid userId, Guid id, CancellationToken ct = default)
    {
        var document = await repository.GetByIdAsync(id, ct)
            ?? throw new NotFoundException("Document not found.");

        var role = await accessService.GetEffectiveRoleAsync(userId, id, ct);

        if (role != EffectiveRole.Owner)
        {
            throw new ForbiddenException("Only the owner can delete this document.");
        }

        await repository.DeleteAsync(document, ct);
        await accessNotifier.SyncDocumentAccessAsync(id, ct);

        logger.LogInformation(
            "Document deleted. DocumentId={DocumentId} UserId={UserId}",
            id,
            userId);
    }

    private static string ValidateTitle(string title)
    {
        var trimmed = title.Trim();

        if (trimmed.Length is 0 or > 200)
        {
            const string message = "Title must contain 1 to 200 characters.";

            throw new DomainValidationException(
                message,
                new Dictionary<string, string[]>
                {
                    ["title"] = [message]
                });
        }

        return trimmed;
    }

    private static DocumentDetailDto MapDetail(
        DocumentMetadata document, EffectiveRole role) =>
        new(
            document.Id,
            document.Title,
            document.OwnerId,
            document.OwnerName,
            role.ToString(),
            document.Visibility.ToString(),
            document.PublicRole.ToString(),
            document.CreatedAt,
            document.UpdatedAt);
}
