namespace DayByDay.Security.Business.Session.OAuth;

// An error in the shape RFC 6749 and RFC 7591 define, so a client library can read it.
public sealed class OAuthException : Exception
{
    public OAuthException(string error, string description, int status = 400)
        : base(error)
    {
        Error = error;
        Description = description;
        Status = status;
    }

    public string Error { get; }
    public string Description { get; }
    public int Status { get; }
}
