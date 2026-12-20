using AppTemplate.Core.Aggregates.UserAggregate.Events;
using AppTemplate.Core.Interfaces;
using Ardalis.GuardClauses;

namespace AppTemplate.Core.Aggregates.UserAggregate;

/// <summary>
/// A person's profile: what the application knows about them. Their account (email, password,
/// roles, lockout) is ASP.NET Core Identity's, kept in Infrastructure and linked to this profile
/// by its id, so the domain never sees credentials (ADR 013). Its timestamps are kept by
/// Infrastructure (<see cref="IHasTimestamps"/>).
/// </summary>
public class User(UserName name) : EntityBase<User, UserId>, IAggregateRoot, IHasTimestamps
{
    public UserName Name { get; private set; } = name;

    public PhoneNumber? PhoneNumber { get; private set; }

    public DateTimeOffset CreatedAtUtc { get; private set; }

    public DateTimeOffset UpdatedAtUtc { get; private set; }

    public static User Create(UserName name) => new(name);

    public User UpdateName(UserName newName)
    {
        if (Name == newName)
        {
            return this;
        }
        Name = newName;
        this.RegisterDomainEvent(new UserNameUpdatedEvent(Id, newName));
        return this;
    }

    public User UpdatePhoneNumber(PhoneNumber newPhoneNumber)
    {
        PhoneNumber = Guard.Against.Null(newPhoneNumber);
        return this;
    }
}
