using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace AppTemplate.Infrastructure.Data.Interceptors;

/// <summary>
/// Finds the aggregate roots a save changes only through an entity inside them, such as a user
/// whose only change is a new phone number (an owned entity). Those roots' own rows aren't
/// modified, so <see cref="TimestampInterceptor"/> uses this to reach them; an interceptor that
/// keeps an aggregate's version would too.
/// </summary>
internal static class AggregateEntries
{
    /// <summary>
    /// The tracked roots of type <paramref name="rootType"/> that own an added, modified or
    /// deleted entity in <paramref name="entries"/>.
    /// </summary>
    public static HashSet<EntityEntry> RootsChangedThroughChildren(
        IReadOnlyList<EntityEntry> entries,
        Type rootType
    ) =>
        entries
            .Where(entry =>
                entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted
                && entry.Entity is not IAggregateRoot
            )
            .SelectMany(child => RootsOf(child, entries, rootType))
            .ToHashSet();

    /// <summary>
    /// The tracked roots <paramref name="child"/> belongs to: principals of type
    /// <paramref name="rootType"/> that navigate to it, as <c>User.PhoneNumber</c> does. A foreign
    /// key the principal doesn't navigate along is a reference to another aggregate, not
    /// ownership.
    /// </summary>
    private static IEnumerable<EntityEntry> RootsOf(
        EntityEntry child,
        IReadOnlyList<EntityEntry> entries,
        Type rootType
    )
    {
        foreach (var foreignKey in child.Metadata.GetForeignKeys())
        {
            if (
                foreignKey.PrincipalToDependent is null
                || !rootType.IsAssignableFrom(foreignKey.PrincipalEntityType.ClrType)
            )
            {
                continue;
            }
            var keyValues = foreignKey
                .Properties.Select(property => child.Property(property.Name).CurrentValue)
                .ToArray();
            var root = entries.FirstOrDefault(entry =>
                entry.Metadata == foreignKey.PrincipalEntityType
                && foreignKey
                    .PrincipalKey.Properties.Select(property =>
                        entry.Property(property.Name).CurrentValue
                    )
                    .SequenceEqual(keyValues)
            );
            if (root is not null)
            {
                yield return root;
            }
        }
    }
}
