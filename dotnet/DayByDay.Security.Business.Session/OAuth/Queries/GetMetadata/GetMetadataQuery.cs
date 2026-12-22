using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetMetadata;

// Kind is "resource" for RFC 9728 protected resource metadata or "server" for RFC 8414 server metadata. Address is the
// user whose MCP address the resource metadata describes. Without one it describes the owner's legacy address.
internal sealed record GetMetadataQuery(string Kind, Guid? Address = null) : IRequest<string>;
