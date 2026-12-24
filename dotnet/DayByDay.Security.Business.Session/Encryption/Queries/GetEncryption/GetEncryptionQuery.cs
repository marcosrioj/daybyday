using DayByDay.Models.Security.Dtos.Encryption;
using MediatR;

namespace DayByDay.Security.Business.Session.Encryption.Queries.GetEncryption;

internal sealed record GetEncryptionQuery : IRequest<EncryptionDto>;
