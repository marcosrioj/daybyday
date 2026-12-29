using DayByDay.Models.Sms.Dtos.Sms;
using MediatR;

namespace DayByDay.Sms.Business.Message.Queries.ListSmsReviews;

public sealed record ListSmsReviewsQuery(int Offset, int Limit) : IRequest<SmsReviewPageDto>;
