using Microsoft.EntityFrameworkCore;
using PassDo.Application.Common.Interfaces;
using PassDo.Application.Orders.DTOs;
using PassDo.Domain.Entities;

namespace PassDo.Application.Orders.Mappings;

public static class ReturnCaseLoader
{
    /// <summary>Adds return, dispute and evidence data. Call only after the caller has been authorised.</summary>
    public static async Task<OrderDetailDto> WithReturnCaseAsync(this OrderDetailDto dto, IApplicationDbContext context, CancellationToken ct)
    {
        var ret = await context.ReturnRequests.AsNoTracking().FirstOrDefaultAsync(x => x.OrderId == dto.Id, ct);
        if (ret is not null)
        {
            dto.ReturnRequest = new ReturnRequestDto(ret.ReasonCode, ret.ReasonNote, ret.Status, ret.SellerDueAt,
                ret.ShipDueAt, ret.ShippedAt, ret.Carrier, ret.TrackingCode);
        }

        var dispute = await context.Disputes.AsNoTracking().Where(x => x.OrderId == dto.Id)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (dispute is not null)
        {
            dto.Dispute = new DisputeDto(dispute.Id, dispute.OpenedByType, dispute.ReasonCode, dispute.ReasonNote,
                dispute.Status, dispute.Resolution, dispute.ResolutionNote, dispute.ResolveDueAt);
        }

        var evidence = await context.OrderEvidences.AsNoTracking().Where(x => x.OrderId == dto.Id)
            .OrderBy(x => x.CreatedAt).ToListAsync(ct);
        dto.Evidence = evidence.Select(x => new OrderEvidenceDto(x.Role,
            x.AttachmentId is { } id ? AttachmentKinds.Url(id) : null, x.Text, x.CreatedAt)).ToList();
        return dto;
    }
}
