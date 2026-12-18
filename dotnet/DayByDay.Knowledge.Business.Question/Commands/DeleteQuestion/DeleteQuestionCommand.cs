using MediatR;

namespace DayByDay.Knowledge.Business.Question.Commands.DeleteQuestion;

internal sealed record DeleteQuestionCommand(Guid Id, int Version) : IRequest<bool>;
