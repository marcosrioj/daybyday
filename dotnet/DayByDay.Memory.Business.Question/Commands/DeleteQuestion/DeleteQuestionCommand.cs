using MediatR;

namespace DayByDay.Memory.Business.Question.Commands.DeleteQuestion;

internal sealed record DeleteQuestionCommand(Guid Id, int Version) : IRequest<bool>;
