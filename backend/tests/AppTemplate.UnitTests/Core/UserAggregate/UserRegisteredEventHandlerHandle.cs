using AppTemplate.Core.Aggregates.UserAggregate.Events;
using AppTemplate.Core.Aggregates.UserAggregate.Handlers;
using Microsoft.Extensions.Logging.Testing;

namespace AppTemplate.UnitTests.Core.UserAggregate;

public class UserRegisteredEventHandlerHandle
{
    private readonly FakeLogger<UserRegisteredEventHandler> _logger = new();

    [Fact]
    public async Task LogsTheNewUsersIdOnly()
    {
        var registered = new UserRegisteredDomainEvent(
            UserId.From(5),
            UserName.From("Ada Lovelace"),
            EmailAddress.Create("ada@example.com")
        );

        await new UserRegisteredEventHandler(_logger).Handle(
            registered,
            TestContext.Current.CancellationToken
        );

        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldBe("User 5 registered");
        record.Message.ShouldNotContain("ada@example.com");
        record.Message.ShouldNotContain("Ada Lovelace");
    }
}
