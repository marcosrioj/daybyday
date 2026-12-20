using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteTag;

internal sealed record DeleteTagCommand(Guid Id, string Revision, string Source) : IRequest<bool>;
