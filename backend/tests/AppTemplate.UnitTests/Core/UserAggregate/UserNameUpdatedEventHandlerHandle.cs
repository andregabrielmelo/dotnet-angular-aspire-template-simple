using AppTemplate.Core.Aggregates.UserAggregate.Events;
using AppTemplate.Core.Aggregates.UserAggregate.Handlers;
using Microsoft.Extensions.Logging.Testing;

namespace AppTemplate.UnitTests.Core.UserAggregate;

public class UserNameUpdatedEventHandlerHandle
{
    private readonly FakeLogger<UserNameUpdatedEventHandler> _logger = new();

    [Fact]
    public async Task LogsTheUsersIdButNotTheirName()
    {
        var updated = new UserNameUpdatedEvent(UserId.From(5), UserName.From("Grace Hopper"));

        await new UserNameUpdatedEventHandler(_logger).Handle(
            updated,
            TestContext.Current.CancellationToken
        );

        var record = _logger.Collector.GetSnapshot().ShouldHaveSingleItem();
        record.Message.ShouldBe("User 5's name was updated");
        record.Message.ShouldNotContain("Grace Hopper");
    }
}
