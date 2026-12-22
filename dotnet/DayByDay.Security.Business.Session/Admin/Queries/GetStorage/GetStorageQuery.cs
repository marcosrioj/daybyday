using DayByDay.Models.Security.Dtos.Admin;
using MediatR;

namespace DayByDay.Security.Business.Session.Admin.Queries.GetStorage;

internal sealed record GetStorageQuery : IRequest<StorageDto>;
