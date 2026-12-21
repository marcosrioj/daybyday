namespace DayByDay.Common.EntityFramework.Core.Text;

// Latin letters with marks and the plain letter each one folds to. A stored column holds the folded copy of a text
// so that a search ignores accents without translating every row at query time. The table is part of the schema:
// the generated columns in the migrations spell it out, so a change here needs a new migration.
public static class AccentFold
{
    public const string From =
        "áàâãäåāăąçćčďéèêëēęěíìîïīłñńňóòôõöøōőřśšťúùûüūůűýÿźżž"
        + "ÁÀÂÃÄÅĀĂĄÇĆČĎÉÈÊËĒĘĚÍÌÎÏĪŁÑŃŇÓÒÔÕÖØŌŐŘŚŠŤÚÙÛÜŪŮŰÝŸŹŻŽ";

    public const string To =
        "aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz"
        + "aaaaaaaaacccdeeeeeeeiiiiilnnnoooooooorsstuuuuuuuyyzzz";

    // The generation expression for a stored folded copy of a column. PostgreSQL's translate() is immutable and
    // needs no extension.
    public static string ColumnSql(string column) => $"translate({column}, '{From}', '{To}')";
}
