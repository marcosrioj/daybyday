using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetMetadata;

// With an address, the RFC 9728 metadata of that user's MCP address. Without one, the RFC 8414 server metadata.
internal sealed record GetMetadataQuery(Guid? Address) : IRequest<string>;
