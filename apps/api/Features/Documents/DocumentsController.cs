using System.Security.Claims;
using Api.Common;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Features.Documents;

[ApiController]
[Route("api/documents")]
public sealed class DocumentsController(IDocumentService service) : ControllerBase
{
    [Authorize]
    [HttpGet("owned")]
    public async Task<ActionResult<IReadOnlyList<DocumentSummaryDto>>> GetOwned(
        CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return Ok(await service.GetOwnedAsync(userId, ct));
    }

    [Authorize]
    [HttpGet("shared")]
    public async Task<ActionResult<IReadOnlyList<SharedDocumentSummaryDto>>> GetShared(
        CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return Ok(await service.GetSharedAsync(userId, ct));
    }

    [Authorize]
    [HttpPost]
    public async Task<ActionResult<DocumentDetailDto>> Create(
        [FromBody] CreateDocumentRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var document = await service.CreateAsync(userId, request.Title, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = document.Id },
            document);
    }

    [AllowAnonymous]
    [HttpGet("{id:guid}")]
    public async Task<ActionResult<DocumentDetailDto>> GetById(
        Guid id, CancellationToken ct)
    {
        Guid? userId = null;

        if (User.Identity?.IsAuthenticated == true)
        {
            if (!TryGetUserId(out var authenticatedId))
            {
                return Unauthorized();
            }

            userId = authenticatedId;
        }

        try
        {
            return Ok(await service.GetAsync(userId, id, ct));
        }
        catch (ForbiddenException) when (userId is null)
        {
            return Unauthorized();
        }
    }

    [Authorize]
    [HttpPatch("{id:guid}")]
    public async Task<ActionResult<DocumentDetailDto>> Rename(
        Guid id,
        [FromBody] RenameDocumentRequest request,
        CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return Ok(await service.RenameAsync(userId, id, request.Title, ct));
    }

    [Authorize]
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        await service.DeleteAsync(userId, id, ct);

        return NoContent();
    }

    private bool TryGetUserId(out Guid userId)
    {
        return Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out userId);
    }
}
