using System.Text.Json;
using DayByDay.Api.Host.Middleware;
using DayByDay.Common.Infrastructure.ApiErrorHandling;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace DayByDay.Common.Infrastructure.Test.IntegrationTest.Tests.Host;

public sealed class ApiErrorHandlingTests
{
    [Theory]
    [InlineData(400, "invalid_input")]
    [InlineData(409, "revision_conflict")]
    [InlineData(422, "bad_schedule")]
    [InlineData(500, "unexpected")]
    public async Task ResponseUsesStableCodesAndRequestCorrelationOnly(int status, string code)
    {
        const string diagnostic = "private sentinel";
        Exception failure = status switch
        {
            400 => new JsonException(diagnostic),
            409 => new DbUpdateConcurrencyException(diagnostic),
            422 => new ApiErrorException("bad_schedule"),
            _ => new InvalidOperationException(diagnostic),
        };
        var correlation = new RequestCorrelation();
        var context = new DefaultHttpContext();
        using var body = new MemoryStream();
        context.Response.Body = body;
        var middleware = new ApiErrorHandlingMiddleware(_ => Task.FromException(failure));

        await middleware.InvokeAsync(context, correlation);

        Assert.Equal(status, context.Response.StatusCode);
        var json = System.Text.Encoding.UTF8.GetString(body.ToArray());
        Assert.DoesNotContain(diagnostic, json);
        Assert.Equal(
            ApiErrorResult.Create(code, correlation.Id),
            JsonSerializer.Deserialize<ApiErrorResult>(json, JsonSerializerOptions.Web)
        );
    }
}
