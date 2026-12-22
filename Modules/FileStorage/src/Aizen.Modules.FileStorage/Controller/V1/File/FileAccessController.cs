using Aizen.Core.CQRS.Abstraction;
using Aizen.Core.Infrastructure.Api;
using Aizen.Modules.FileStorage.Abstraction.Dto.Access;
using Aizen.Modules.FileStorage.Abstraction.Request.Access;
using Aizen.Modules.FileStorage.Abstraction.Request.File;
using Aizen.Modules.FileStorage.Application.Commands.CreateReadUrl;
using Aizen.Modules.FileStorage.Application.Queries.ValidateFileOwnership;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Aizen.Modules.FileStorage.Controller.V1.File;

[ApiController]
[Route("api/v1/files/{fileId:guid}/access")]
[Tags("FileAccess")]
[Authorize]
[DocumentationInfo("File access controller", "API endpoints for generating pre-signed URLs and validating file ownership.")]
public sealed class FileAccessController : AizenWebApiController
{
    private readonly IAizenCQRSProcessor _cqrs;

    public FileAccessController(IHttpContextAccessor httpContextAccessor, IAizenCQRSProcessor cqrs)
        : base(httpContextAccessor)
    {
        _cqrs = cqrs;
    }

    [HttpPost("read-url")]
    [ProducesResponseType(typeof(FileAccessUrlDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<AizenApiResponse<FileAccessUrlDto>>> CreateReadUrl(
        [FromRoute] Guid fileId,
        [FromBody] CreateReadUrlRequest req,
        CancellationToken ct = default)
    {
        var result = await _cqrs.ProcessAsync<FileAccessUrlDto>(
            new CreateReadUrlCommand { FileId = fileId, Request = req }, ct);
        if (result is null) return NotFound();
        return SetResponse(result);
    }

    [HttpPost("validate-ownership")]
    [ProducesResponseType(typeof(FileValidationResultDto), StatusCodes.Status200OK)]
    public async Task<AizenApiResponse<FileValidationResultDto?>> ValidateOwnership(
        [FromRoute] Guid fileId,
        [FromBody] ValidateFileOwnershipRequest req,
        CancellationToken ct = default)
    {
        var result = await _cqrs.ProcessAsync<FileValidationResultDto>(
            new ValidateFileOwnershipQuery(fileId, req), ct);
        return SetResponse(result);
    }
}
