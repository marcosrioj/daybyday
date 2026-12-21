namespace DayByDay.Planning.Business.TaskItem.Persistence;

// A field of a partial edit. Set false means the caller left it out and the stored value stays.
internal readonly record struct Opt<T>(bool Set, T? Value)
{
    public static Opt<T> None => default;

    public static Opt<T> Of(T? value) => new(true, value);
}
