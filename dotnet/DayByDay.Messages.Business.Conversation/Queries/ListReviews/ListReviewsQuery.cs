using DayByDay.Models.Messages.Dtos.Conversation;
using MediatR;

namespace DayByDay.Messages.Business.Conversation.Queries.ListReviews;

public sealed record ListReviewsQuery(int Offset, int Limit) : IRequest<MessageReviewPageDto>;
