using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Api.Features.Sharing;

// Thin HTTP adapter for owner-only sharing management endpoints (docs/api-contract.md Section 3).
// Authorization rules and domain invariants live in SharingService; exceptions map centrally via GlobalExceptionHandler.
[ApiController]
[Authorize]
[Route("api/documents/{documentId:guid}")]
public sealed class SharingController(ISharingService sharingService) : ControllerBase
{
    [HttpGet("sharing")]
    [ProducesResponseType<SharingSettingsDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SharingSettingsDto>> GetSharing(Guid documentId, CancellationToken ct)
    {
        if (!TryGetCallerUserId(out var callerUserId))
        {
            return Unauthorized();
        }

        var result = await sharingService.GetSharingAsync(callerUserId, documentId, ct);
        return Ok(result);
    }

    [HttpPut("visibility")]
    [ProducesResponseType<VisibilityResponseDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<VisibilityResponseDto>> UpdateVisibility(
        Guid documentId,
        [FromBody] UpdateVisibilityRequest request,
        CancellationToken ct)
    {
        if (!TryGetCallerUserId(out var callerUserId))
        {
            return Unauthorized();
        }

        var result = await sharingService.UpdateVisibilityAsync(callerUserId, documentId, request, ct);
        return Ok(result);
    }

    [HttpPost("permissions")]
    [ProducesResponseType<PermissionDto>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PermissionDto>> UpsertPermission(
        Guid documentId,
        [FromBody] UpsertPermissionRequest request,
        CancellationToken ct)
    {
        if (!TryGetCallerUserId(out var callerUserId))
        {
            return Unauthorized();
        }

        var result = await sharingService.UpsertPermissionAsync(callerUserId, documentId, request, ct);
        return Ok(result);
    }

    [HttpDelete("permissions/{userId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RemovePermission(Guid documentId, Guid userId, CancellationToken ct)
    {
        if (!TryGetCallerUserId(out var callerUserId))
        {
            return Unauthorized();
        }

        await sharingService.RemovePermissionAsync(callerUserId, documentId, userId, ct);
        return NoContent();
    }

    private bool TryGetCallerUserId(out Guid userId)
    {
        var rawId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(rawId, out userId);
    }
}

