namespace DayByDay.Api.Host.Configuration;

// Pages with an address of their own, so a provider's consent page and anyone else can link to them. They hold nothing
// private: the web app shows them without a session (public-page.tsx).
public static class PublicPages
{
    public static bool Contains(PathString path) => path.Value is "/privacy" or "/terms";

    // Both are the web app's entry page.
    public static Task Open(HttpContext context, RequestDelegate next)
    {
        if (Contains(context.Request.Path))
        {
            context.Request.Path = "/index.html";
        }
        return next(context);
    }
}
