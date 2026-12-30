using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Memory.Business.Question.Projections;
using DayByDay.Memory.Common.Persistence.DbContext;
using DayByDay.Models.Memory.Dtos.Question;
using DayByDay.Security.Common.Domain;
using MediatR;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Memory.Business.Question.Queries.GetQuestion;

internal sealed class GetQuestionQueryHandler(MemoryDbContext db, IUserKeys keys)
    : IRequestHandler<GetQuestionQuery, QuestionDto>
{
    public async Task<QuestionDto> Handle(GetQuestionQuery query, CancellationToken ct)
    {
        var row = await db
            .Questions.AsNoTracking()
            .Where(row => row.Id == query.Id)
            .Project(includeTagIds: true)
            .SingleOrDefaultAsync(ct)
            ?? throw new ApiErrorException("question_not_found", 404);
        return row.Open(await keys.Get(db.UserScope, ct));
    }
}
