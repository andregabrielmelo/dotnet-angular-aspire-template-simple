using Ardalis.Specification.EntityFrameworkCore;

namespace AppTemplate.Infrastructure.Data;

/// <summary>
/// The Ardalis.Specification repository over <see cref="ApplicationDatabaseContext"/>. Save failures
/// are EF Core's own exceptions, a 500 unless a use case expects one (as registration does for a
/// taken email, inside <c>IdentityService</c>).
/// </summary>
public class EntityFrameworkRepository<T>(ApplicationDatabaseContext dbContext)
    : RepositoryBase<T>(dbContext),
        IReadRepository<T>,
        IRepository<T>
    where T : class, IAggregateRoot;
