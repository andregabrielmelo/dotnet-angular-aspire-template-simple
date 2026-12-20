using AppTemplate.Core.Interfaces;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Infrastructure.Data.Interceptors;

/// <summary>
/// Sets <see cref="IHasTimestamps"/> before each save, to the save's time: both timestamps on an
/// added entity, and <c>UpdatedAtUtc</c> on a changed one. A change to an entity inside an
/// aggregate (a user's phone number) also sets its root's <c>UpdatedAtUtc</c>, so it says when the
/// aggregate last changed. The time comes from <see cref="TimeProvider"/>, so tests can move it.
/// </summary>
internal sealed class TimestampInterceptor(TimeProvider time) : SaveChangesInterceptor
{
    private readonly TimeProvider _time = time;

    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result
    )
    {
        SetTimestamps(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    )
    {
        SetTimestamps(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    private void SetTimestamps(DbContext? context)
    {
        if (context is null)
        {
            return;
        }
        var now = _time.GetUtcNow();
        var entries = context.ChangeTracker.Entries().ToList();

        // Roots whose aggregate changed only through an entity inside it.
        var touchedRoots = AggregateEntries.RootsChangedThroughChildren(
            entries,
            typeof(IHasTimestamps)
        );

        foreach (var entry in entries.Where(entry => entry.Entity is IHasTimestamps))
        {
            if (entry.State == EntityState.Added)
            {
                entry.Property(nameof(IHasTimestamps.CreatedAtUtc)).CurrentValue = now;
                entry.Property(nameof(IHasTimestamps.UpdatedAtUtc)).CurrentValue = now;
            }
            else if (entry.State == EntityState.Modified || touchedRoots.Contains(entry))
            {
                entry.Property(nameof(IHasTimestamps.UpdatedAtUtc)).CurrentValue = now;
            }
        }
    }
}
