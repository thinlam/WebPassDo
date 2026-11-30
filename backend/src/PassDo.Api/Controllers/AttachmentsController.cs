using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PassDo.Application.Attachments;
using PassDo.Application.Common.Models;

namespace PassDo.Api.Controllers;

[ApiController]
[Authorize]
public class AttachmentsController : ControllerBase
{
    private readonly IMediator _mediator;

    public AttachmentsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost("api/orders/{orderId:guid}/attachments")]
    [EnableRateLimiting("orders")]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<ActionResult<ApiResponse<AttachmentDto>>> Upload(Guid orderId, [FromQuery] string kind, IFormFile file)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(ApiResponse<AttachmentDto>.Fail("Vui lòng chọn tệp ảnh."));
        }

        await using var stream = file.OpenReadStream();
        var result = await _mediator.Send(new UploadAttachmentCommand(orderId, kind, stream, file.ContentType));
        return Ok(ApiResponse<AttachmentDto>.Ok(result, "Attachment uploaded."));
    }

    [HttpGet("api/attachments/{id:guid}")]
    public async Task<IActionResult> Download(Guid id)
    {
        var result = await _mediator.Send(new GetAttachmentQuery(id));
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Security-Policy"] = "sandbox";
        Response.Headers["Cache-Control"] = "private, no-store";
        return File(result.Content, result.ContentType);
    }
}
