namespace DayByDay.Security.Common.Domain;

public sealed class Machine(string path)
{
    public string Read(string name) => File.ReadAllText(Path.Combine(path, name)).Trim();
}
