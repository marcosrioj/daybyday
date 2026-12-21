using MediatR;

namespace DayByDay.Security.Business.Session.OAuth.Queries.GetMetadata;

// Kind is "resource" for RFC 9728 protected resource metadata or "server" for RFC 8414 server metadata.
internal sealed record GetMetadataQuery(string Kind) : IRequest<string>;
