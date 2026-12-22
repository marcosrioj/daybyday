using System.Text.Json;
using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetMetadata;

internal sealed class GetMetadataQueryHandler(OAuthOptions options)
    : IRequestHandler<GetMetadataQuery, string>
{
    public Task<string> Handle(GetMetadataQuery query, CancellationToken ct)
    {
        if (!options.Enabled)
        {
            throw new ApiErrorException("oauth_disabled", 404);
        }
        var document =
            query.Kind == "resource"
                ? new Dictionary<string, object>
                {
                    ["resource"] = query.Address is { } user ? options.ResourceFor(user) : options.Resource,
                    ["authorization_servers"] = new[] { options.Issuer },
                    ["scopes_supported"] = OAuthSecrets.AllScopes,
                    ["bearer_methods_supported"] = new[] { "header" },
                    ["resource_name"] = "DayByDay",
                }
                : new Dictionary<string, object>
                {
                    ["issuer"] = options.Issuer,
                    ["authorization_endpoint"] = options.AuthorizeBase + OAuthRoutes.Authorize,
                    ["token_endpoint"] = options.Issuer + OAuthRoutes.Token,
                    ["registration_endpoint"] = options.Issuer + OAuthRoutes.Register,
                    ["revocation_endpoint"] = options.Issuer + OAuthRoutes.Revoke,
                    ["scopes_supported"] = OAuthSecrets.AllScopes,
                    ["response_types_supported"] = new[] { "code" },
                    ["response_modes_supported"] = new[] { "query" },
                    ["grant_types_supported"] = new[] { "authorization_code", "refresh_token" },
                    ["token_endpoint_auth_methods_supported"] = new[] { "none" },
                    ["revocation_endpoint_auth_methods_supported"] = new[] { "none" },
                    ["code_challenge_methods_supported"] = new[] { "S256" },
                    ["authorization_response_iss_parameter_supported"] = true,
                };
        return Task.FromResult(JsonSerializer.Serialize(document));
    }
}
