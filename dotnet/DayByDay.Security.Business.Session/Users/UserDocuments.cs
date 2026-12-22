using DayByDay.Common.Infrastructure.ApiErrorHandling.Exception;
using DayByDay.Security.Common.Domain;
using DayByDay.Security.Common.Persistence.DbContext;
using DayByDay.Security.Common.Persistence.Entities;
using Microsoft.EntityFrameworkCore;

namespace DayByDay.Security.Business.Session.Users;

// The users' small private documents, kept in security.user_documents. A database failure is storage_unavailable.
public sealed class UserDocuments(IDbContextFactory<SecurityDbContext> factory, TimeProvider clock)
    : IUserDocuments
{
    public string? Read(Guid userId, string name) =>
        Run(db =>
            db.UserDocuments.AsNoTracking()
                .Where(row => row.UserId == userId && row.Name == name)
                .Select(row => row.Content)
                .SingleOrDefault()
        );

    public void Write(Guid userId, string name, string content) =>
        Run(db =>
        {
            var now = clock.GetUtcNow();
            var row = db.UserDocuments.SingleOrDefault(item => item.UserId == userId && item.Name == name);
            if (row == null)
            {
                db.UserDocuments.Add(
                    new UserDocumentEntry
                    {
                        UserId = userId,
                        Name = name,
                        Content = content,
                        UpdatedUtc = now,
                    }
                );
            }
            else
            {
                row.Content = content;
                row.UpdatedUtc = now;
            }
            db.SaveChanges();
            return 0;
        });

    public bool Delete(Guid userId, string name) =>
        Run(db =>
            db.UserDocuments.Where(row => row.UserId == userId && row.Name == name).ExecuteDelete() > 0
        );

    public (Guid UserId, string Content)[] All(string name) =>
        Run(db =>
            db.UserDocuments.AsNoTracking()
                .Where(row => row.Name == name)
                .OrderBy(row => row.UserId)
                .Select(row => new { row.UserId, row.Content })
                .Take(1000)
                .AsEnumerable()
                .Select(row => (row.UserId, row.Content))
                .ToArray()
        );

    public void DeleteAll(Guid userId) =>
        Run(db =>
        {
            db.UserDocuments.Where(row => row.UserId == userId).ExecuteDelete();
            return 0;
        });

    private T Run<T>(Func<SecurityDbContext, T> work)
    {
        try
        {
            using var db = factory.CreateDbContext();
            return work(db);
        }
        catch (Exception error)
            when (error is DbUpdateException or InvalidOperationException or System.Data.Common.DbException)
        {
            throw new ApiErrorException("storage_unavailable", 503);
        }
    }
}
