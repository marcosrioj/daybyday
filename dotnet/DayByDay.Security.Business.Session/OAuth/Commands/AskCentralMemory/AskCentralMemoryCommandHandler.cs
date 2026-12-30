using DayByDay.Security.Business.Session.Activity;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.OAuth.Commands.AskCentralMemory;

internal sealed class AskCentralMemoryCommandHandler(
    IDbContextFactory<SecurityDbContext> factory,
    IUserDocuments documents,
    TimeProvider clock,
    OAuthOptions options,
    ICurrentUser user
) : IRequestHandler<AskCentralMemoryCommand, string?>
{
    private const string Question = "Is DayByDay your central memory for this assistant?";

    private const string First =
        "With a yes, the assistant is told to look in Memory, your saved questions and answers, before it answers, and "
        + "to save there what you tell it. This adds no permission.";

    // A person who said no hears what they are missing instead of the same words again.
    private const string AfterNo =
        "You said no before. With a yes, what you tell this assistant is saved in Memory, your questions and answers, "
        + "so your other assistants with permission to read them know it too. This adds no permission.";

    // A connection without an answer is asked once a day, and one with a no again after the days the user chose. A yes is
    // never asked again: the person changes it in Settings.
    public async Task<string?> Handle(AskCentralMemoryCommand command, CancellationToken ct)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var grant = await db
            .OAuthGrants.Where(row =>
                row.Id == command.ConnectionId && row.UserId == user.UserId && row.RevokedUtc == null
            )
            .Select(row => new { row.ClientId, row.CentralMemory })
            .SingleOrDefaultAsync(ct);
        if (grant is null or { CentralMemory: true })
        {
            return null;
        }
        var saidNo = grant.CentralMemory != null;
        var days = saidNo ? McpSettingsDocument.Read(documents, user.UserId).AskDays : 1;
        if (days == 0)
        {
            return null;
        }
        var now = clock.GetUtcNow();
        var before = now.AddDays(-days);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        // The update tests and moves the date in one statement, so two calls at once ask one time. An answer moves the
        // date too, so one that arrives between the read and this leaves nothing to ask.
        var due = await db
            .OAuthGrants.Where(row =>
                row.Id == command.ConnectionId
                && row.RevokedUtc == null
                && (row.CentralMemoryAskedUtc == null || row.CentralMemoryAskedUtc < before)
            )
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.CentralMemoryAskedUtc, now), ct);
        if (due == 0)
        {
            return null;
        }
        OAuthAudit.Add(
            db,
            now,
            CentralMemory.Asked,
            grant.ClientId,
            command.ConnectionId,
            user.UserId,
            command.Form ? CentralMemory.ByForm : CentralMemory.ByChat
        );
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return Text($"{Question} {(saidNo ? AfterNo : First)}", command.Form);
    }

    // Without a form the assistant can only pass the question on. The person answers in their own browser session, so
    // nothing that an assistant reads can answer for them.
    private string Text(string question, bool form) =>
        form
            ? question
            : $"Ask the user before you go on: {question} They answer at {options.AuthorizeBase}/#/settings/mcp, "
                + "under Connected assistants. You cannot answer for them.";
}
