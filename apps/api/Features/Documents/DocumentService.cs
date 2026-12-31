using Api.Common;
using Api.Data.Entities;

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
    IDocumentAccessService accessService) : IDocumentService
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

        return await GetAsync(userId, document.Id, ct);
    }

    public async Task<IReadOnlyList<DocumentSummaryDto>> GetOwnedAsync(
        Guid userId, CancellationToken ct = default)
    {
        var documents = await repository.GetOwnedAsync(userId, ct);

        return documents.Select(d =>
            new DocumentSummaryDto(d.Id, d.Title, d.UpdatedAt)).ToList();
    }

    public async Task<IReadOnlyList<SharedDocumentSummaryDto>> GetSharedAsync(
        Guid userId, CancellationToken ct = default)
    {
        var documents = await repository.GetSharedAsync(userId, ct);
        var result = new List<SharedDocumentSummaryDto>();

        foreach (var document in documents)
        {
            var role = await accessService.GetEffectiveRoleAsync(userId, document.Id, ct);

            if (role != EffectiveRole.None)
            {
                result.Add(new SharedDocumentSummaryDto(
                    document.Id, document.Title, document.Owner.DisplayName,
                    role.ToString(), document.UpdatedAt));
            }
        }

        return result;
    }

    public async Task<DocumentDetailDto> GetAsync(
        Guid? userId, Guid id, CancellationToken ct = default)
    {
        var document = await repository.GetByIdAsync(id, ct)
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

        return MapDetail(document, role);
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
    }

    private static string ValidateTitle(string title)
    {
        var trimmed = title.Trim();

        if (trimmed.Length is 0 or > 200)
        {
            throw new DomainValidationException(
                "Title must contain 1 to 200 characters.");
        }

        return trimmed;
    }

    private static DocumentDetailDto MapDetail(Document document, EffectiveRole role) =>
        new(
            document.Id,
            document.Title,
            document.OwnerId,
            document.Owner.DisplayName,
            role.ToString(),
            document.Visibility.ToString(),
            document.PublicRole.ToString(),
            document.CreatedAt,
            document.UpdatedAt);
}
