using MediatR;

namespace DayByDay.Security.Business.Session.Encryption.Commands.ChangeEncryptionKey;

// Creates the key of the user, or replaces it with a new random one.
internal sealed record ChangeEncryptionKeyCommand : IRequest<bool>;
