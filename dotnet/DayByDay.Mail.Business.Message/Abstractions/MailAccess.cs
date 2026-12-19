using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;

namespace DayByDay.Mail.Business.Message.Abstractions;

internal static class MailAccess
{
    // Reading and sending need the two original Gmail permissions.
    public static async ValueTask<GoogleMailAccess> Require(
        this IGoogleMailCredentials credentials,
        CancellationToken ct
    ) => await credentials.GetAccess(ct) ?? throw new ApiErrorException("gmail_disconnected");

    // Drafts, labels, stars, archive, read status and Trash also need Gmail management.
    public static async ValueTask<GoogleMailAccess> RequireModify(
        this IGoogleMailCredentials credentials,
        CancellationToken ct
    )
    {
        var access = await credentials.Require(ct);
        return access.CanModify ? access : throw new ApiErrorException("gmail_modify_denied");
    }
}
