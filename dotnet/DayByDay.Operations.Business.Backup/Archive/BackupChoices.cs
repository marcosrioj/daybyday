namespace DayByDay.Operations.Business.Backup.Archive;

// Which choices for messages a restore writes. A scope that needs no change is left out.
internal static class BackupChoices
{
    private const string Email = "email";

    // What an archive says now counts, and what it does not name for all messages or a channel goes back to no choice. The
    // choices of a mailbox that it does not name stay.
    public static BackupMessageChoice[] Target(BackupSettings archive, BackupMessageChoice[] current)
    {
        if (archive.Messages is { } saved)
        {
            return Changed(
                [
                    .. saved,
                    .. current
                        .Where(row => row.Address == null && Find(saved, row) == null)
                        .Select(row => Nothing(row)),
                ],
                current
            );
        }
        return archive.Mail is { } mail ? Changed(Former(mail, current), current) : [];
    }

    // What the scopes that such a restore wrote said before it.
    public static BackupMessageChoice[] Previous(BackupMessageChoice[] previous, BackupSettings attempted) =>
        [.. Target(attempted, previous).Select(row => Find(previous, row) ?? Nothing(row))];

    // An older archive has one choice for the mail of the user. It counts for every mailbox, and says nothing about anything
    // else that OpenAI can do today.
    private static BackupMessageChoice[] Former(BackupMailSettings mail, BackupMessageChoice[] current)
    {
        var rows = current.Where(row => row.Channel == Email).ToList();
        if (rows.TrueForAll(row => row.Address != null))
        {
            rows.Add(Nothing(Email));
        }
        return
        [
            .. rows.Select(row =>
                row with
                {
                    Sorting = mail.TriageEnabled,
                    Creation = mail.TriageEnabled ? "automatic" : "off",
                    TaskListId = mail.TaskListId,
                    Zone = mail.Zone,
                }
            ),
        ];
    }

    private static BackupMessageChoice[] Changed(
        BackupMessageChoice[] target,
        BackupMessageChoice[] current
    ) => [.. target.Where(row => row != (Find(current, row) ?? Nothing(row)))];

    private static BackupMessageChoice? Find(BackupMessageChoice[] rows, BackupMessageChoice scope) =>
        Array.Find(rows, row =>
            row.Channel == scope.Channel && row.Provider == scope.Provider && row.Address == scope.Address
        );

    private static BackupMessageChoice Nothing(BackupMessageChoice scope) =>
        Nothing(scope.Channel, scope.Provider, scope.Address);

    private static BackupMessageChoice Nothing(
        string channel,
        string? provider = null,
        string? address = null
    ) =>
        new(
            channel,
            provider,
            address,
            false,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            null
        );
}
