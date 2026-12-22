namespace DayByDay.Api.Host.Configuration;

// Pages with an address of their own, so a provider's consent page and anyone else can link to them. They hold nothing
// private: the web app shows them without a session (public-page.tsx).
public static class PublicPages
{
    public static bool Contains(PathString path) => path.Value is "/privacy" or "/terms";

    // The web build writes each page as a file with its text in the HTML, so it can be read without running scripts.
    public static Task Open(HttpContext context, RequestDelegate next)
    {
        if (Contains(context.Request.Path))
        {
            context.Request.Path += ".html";
        }
        return next(context);
    }
}
