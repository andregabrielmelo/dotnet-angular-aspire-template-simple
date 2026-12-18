using AppTemplate.Core.Aggregates.UserAggregate.Events;
using Mediator;
using Microsoft.Extensions.Logging;

namespace AppTemplate.Core.Aggregates.UserAggregate.Handlers;

/// <summary>
/// An example of a domain event handler: it reacts to <see cref="UserRegisteredDomainEvent"/>,
/// which <c>RegisterUserHandler</c> publishes once the account exists, by logging it. Domain event
/// handlers live in Core, next to their aggregate, and use only Core ports and
/// <see cref="ILogger{T}"/> (ADR 024). It logs the id only: the event also carries the email, which
/// is personal data.
/// </summary>
public class UserRegisteredEventHandler(ILogger<UserRegisteredEventHandler> logger)
    : INotificationHandler<UserRegisteredDomainEvent>
{
    private readonly ILogger<UserRegisteredEventHandler> _logger = logger;

    public ValueTask Handle(
        UserRegisteredDomainEvent notification,
        CancellationToken cancellationToken
    )
    {
        _logger.LogInformation("User {UserId} registered", notification.UserId);
        return ValueTask.CompletedTask;
    }
}
