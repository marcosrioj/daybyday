using DayByDay.Models.Sms.Dtos.Admin;

namespace DayByDay.Sms.Business.Message.Abstractions;

// What an admin sets up for the whole installation. Nothing here reads a conversation.
public interface ISmsAdminService
{
    Task<SmsAdminDto> Overview(CancellationToken ct);
    Task<Guid> CreateLine(SmsLineRequestDto request, CancellationToken ct);
    Task<bool> UpdateLine(Guid id, SmsLineUpdateRequestDto request, CancellationToken ct);
    Task<bool> AssignLine(Guid id, SmsAssignmentRequestDto request, CancellationToken ct);
    Task<bool> EndAssignment(Guid id, CancellationToken ct);
    Task<bool> Release(CancellationToken ct);
    Task<bool> RecordCharge(SmsChargeRequestDto request, CancellationToken ct);
    Task<bool> Maintain(CancellationToken ct);
}
