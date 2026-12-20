namespace AppTemplate.IntegrationTests.Data;

/// <summary>
/// <c>TimestampInterceptor</c> sets <see cref="AppTemplate.Core.Interfaces.IHasTimestamps"/> before each save, and moves an
/// aggregate root's <c>UpdatedAtUtc</c> when only an entity inside it changed (the user's phone
/// number, an owned entity).
/// </summary>
public class TimestampInterceptorSavingChanges(PostgresDatabaseFixture database)
    : BaseEfRepoTestFixture(database)
{
    private static CancellationToken CancellationToken => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SetsBothTimestampsOnANewUser()
    {
        var before = DateTimeOffset.UtcNow;

        var user = await SavedUserAsync();

        var saved = await ReloadAsync(user.Id);
        saved.CreatedAtUtc.ShouldBeGreaterThanOrEqualTo(before.AddSeconds(-1));
        saved.UpdatedAtUtc.ShouldBe(saved.CreatedAtUtc);
    }

    [Fact]
    public async Task MovesUpdatedAtForwardAndKeepsCreatedAtWhenTheUserChanges()
    {
        var user = await SavedUserAsync();
        var original = await ReloadAsync(user.Id);

        await ChangeAsync(user.Id, loaded => loaded.UpdateName(UserName.From("Grace Hopper")));

        var renamed = await ReloadAsync(user.Id);
        renamed.CreatedAtUtc.ShouldBe(original.CreatedAtUtc);
        renamed.UpdatedAtUtc.ShouldBeGreaterThan(original.UpdatedAtUtc);
    }

    [Fact]
    public async Task MovesTheUsersUpdatedAtWhenOnlyThePhoneNumberChanges()
    {
        var user = await SavedUserAsync();
        var original = await ReloadAsync(user.Id);

        await ChangeAsync(user.Id, loaded =>
            loaded.UpdatePhoneNumber(new PhoneNumber("+55", "11 98765 4321", null))
        );

        var changed = await ReloadAsync(user.Id);
        changed.PhoneNumber.ShouldNotBeNull();
        changed.UpdatedAtUtc.ShouldBeGreaterThan(original.UpdatedAtUtc);
    }

    [Fact]
    public async Task LeavesTheTimestampsAloneWhenNothingChanged()
    {
        var user = await SavedUserAsync();
        var original = await ReloadAsync(user.Id);

        await ChangeAsync(user.Id, loaded => loaded.UpdateName(loaded.Name));

        (await ReloadAsync(user.Id)).UpdatedAtUtc.ShouldBe(original.UpdatedAtUtc);
    }

    private async Task<User> SavedUserAsync()
    {
        var user = NewUser();
        await GetRepository<User>().AddAsync(user, CancellationToken);
        return user;
    }

    /// <summary>Loads the user in another scope (another request), changes it and saves.</summary>
    private async Task ChangeAsync(UserId id, Action<User> change)
    {
        using var scope = NewScope();
        var users = scope.ServiceProvider.GetRequiredService<IRepository<User>>();
        var loaded = await users.GetByIdAsync(id, CancellationToken);
        change(loaded!);
        await users.SaveChangesAsync(CancellationToken);
    }

    /// <summary>The user as the database has it now, read in a fresh scope.</summary>
    private async Task<User> ReloadAsync(UserId id)
    {
        using var scope = NewScope();
        return await scope
            .ServiceProvider.GetRequiredService<ApplicationDatabaseContext>()
            .UserProfiles.AsNoTracking()
            .SingleAsync(user => user.Id == id, CancellationToken);
    }
}
