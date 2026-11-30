using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PassDo.Application.Common.Models;
using PassDo.Application.Orders.Commands.OrderActions;
using PassDo.Application.Orders.Queries.Admin;
using PassDo.Domain.Constants;

namespace PassDo.Api.Controllers;

public record ReturnCaseRequest(string ReasonCode, string ReasonNote, List<Guid>? EvidenceIds, RefundAccountInput RefundAccount);
public record RejectReturnRequest(string Reason);
public record ReturnShipmentRequest(string Carrier, string TrackingCode);
public record ReturnIssueRequest(string Reason, List<Guid>? EvidenceIds);
public record EvidenceRequest(Guid? AttachmentId, string? Text);
public record ResolveDisputeRequest(string Resolution, string ResolutionNote);

[ApiController]
[Route("api/orders/{id:guid}")]
[Authorize]
public class ReturnsController : ControllerBase
{
    private readonly IMediator _mediator;

    public ReturnsController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpPost("request-return")]
    public Task<IActionResult> RequestReturn(Guid id, ReturnCaseRequest r)
        => Send(new RequestReturnCommand(id, r.ReasonCode, r.ReasonNote, r.EvidenceIds ?? [], r.RefundAccount));

    [HttpPost("dispute")]
    public Task<IActionResult> OpenDispute(Guid id, ReturnCaseRequest r)
        => Send(new OpenDisputeCommand(id, r.ReasonCode, r.ReasonNote, r.EvidenceIds ?? [], r.RefundAccount));

    [HttpPost("withdraw-return")]
    public Task<IActionResult> Withdraw(Guid id) => Send(new WithdrawReturnCommand(id));

    [HttpPost("accept-return")]
    public Task<IActionResult> Accept(Guid id) => Send(new AcceptReturnCommand(id));

    [HttpPost("reject-return")]
    public Task<IActionResult> Reject(Guid id, RejectReturnRequest r) => Send(new RejectReturnCommand(id, r.Reason));

    [HttpPost("return-shipment")]
    public Task<IActionResult> Ship(Guid id, ReturnShipmentRequest r) => Send(new ShipReturnCommand(id, r.Carrier, r.TrackingCode));

    [HttpPost("confirm-return-received")]
    public Task<IActionResult> Received(Guid id) => Send(new ConfirmReturnReceivedCommand(id));

    [HttpPost("report-return-issue")]
    public Task<IActionResult> Issue(Guid id, ReturnIssueRequest r)
        => Send(new ReportReturnIssueCommand(id, r.Reason, r.EvidenceIds ?? []));

    [HttpPost("evidence")]
    public Task<IActionResult> Evidence(Guid id, EvidenceRequest r) => Send(new AddEvidenceCommand(id, r.AttachmentId, r.Text));

    private async Task<IActionResult> Send<T>(IRequest<T> command)
        => Ok(ApiResponse<object>.Ok((await _mediator.Send(command))!));
}

[ApiController]
[Route("api/admin")]
[Authorize(Roles = Roles.Admin)]
public class AdminController : ControllerBase
{
    private readonly IMediator _mediator;

    public AdminController(IMediator mediator)
    {
        _mediator = mediator;
    }

    [HttpGet("disputes")]
    public async Task<IActionResult> Disputes([FromQuery] string? status)
        => Ok(ApiResponse<object>.Ok(await _mediator.Send(new GetAdminDisputesQuery(status))));

    [HttpGet("escalations")]
    public async Task<IActionResult> Escalations()
        => Ok(ApiResponse<object>.Ok(await _mediator.Send(new GetAdminEscalationsQuery())));

    [HttpGet("audit-logs")]
    public async Task<IActionResult> AuditLogs([FromQuery] Guid? orderId)
        => Ok(ApiResponse<object>.Ok(await _mediator.Send(new GetAuditLogsQuery(orderId))));

    [HttpPost("disputes/{id:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid id, ResolveDisputeRequest r)
        => Ok(ApiResponse<object>.Ok(await _mediator.Send(new ResolveDisputeCommand(id, r.Resolution, r.ResolutionNote))));
}
