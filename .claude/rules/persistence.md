---
paths:
  - "backend/src/AppTemplate.Infrastructure/**"
---

# Persistence: tables, configurations, relations, migrations

Extends [AGENTS.md](../../AGENTS.md) §2, §4 (query services) and §6; when they disagree, AGENTS.md wins. Decisions: ADR 004 (Postgres), ADR 005 (Vogen), ADR 027 (sorting and search), ADR 034 (migrations in production). The domain side of each step is in [domain model](domain-model.md); the worked example is [Adding a feature](../../docs/content/guides/adding-a-feature.md).

## When this applies
Mapping a new aggregate, entity or value object; adding a relation, column, index or query service; writing a migration; adding an Infrastructure adapter.

## Steps: mapping a new aggregate
1. **A `DbSet`** on `ApplicationDatabaseContext` for the root only (`public DbSet<Project> Projects => Set<Project>();`). Children are reached through the root. The profile's is `UserProfiles`, since Identity's `DbSet` is `Users`.
2. **The Vogen converters:** add `[EfCoreConverter<NewId>]` (and one per new Vogen primitive) to `backend/src/AppTemplate.Infrastructure/Data/Converters/VogenEfCoreConverters.cs`.
3. **One configuration per entity,** `Data/Configurations/<Entity>Configuration.cs`, `IEntityTypeConfiguration<T>`:
   - **The table:** `builder.ToTable("<snake_case_plural>")`, always explicit; a child's table is prefixed with its root's name (`project_members`). Columns are snake_case by convention (`EFCore.NamingConventions`); name them only when the convention's name is wrong.
   - **The id:** `ValueGeneratedOnAdd().HasVogenConversion()` for a database identity (`users`, the default), `ValueGeneratedNever().HasVogenConversion()` for an id the app makes (UUIDv7, [domain model](domain-model.md)), with a comment saying why.
   - **Lengths from the domain:** `HasMaxLength(UserName.MaxLength)`, never a literal. Constants with no domain home live in `DataSchemaConstants`.
   - **Nullable Vogen properties** use the named converter, since `HasVogenConversion()` is for non-null ones: `.HasConversion<VogenEfCoreConverters.<Name>EfCoreValueConverter>()`.
   - **Value objects with several values** are complex types (`ComplexProperty`), or owned types where EF needs them (`OwnsOne(user => user.PhoneNumber)`, columns `phone_number_<part>`).
   - **Computed properties** are ignored (`builder.Ignore(...)`) or stored on purpose for SQL, with a comment.
   - **Indexes** on every foreign key a query filters by, and on columns lists are sorted or looked up by.
4. **The migration** (below), then the integration tests.

`backend/src/AppTemplate.Infrastructure/Data/Configurations/UserConfiguration.cs`:
```csharp
// The DbSet is UserProfiles (Identity's DbSet is Users); the table keeps the domain's name.
builder.ToTable("users");

builder
    .Property(entity => entity.Id)
    .ValueGeneratedOnAdd()
    .HasVogenConversion()
    .IsRequired();
```

## Relations
**A child of the aggregate:** a navigation from the root only, a foreign key on the child, cascade delete, and field access so EF fills the private list:

```csharp
builder
    .HasMany(project => project.Members)
    .WithOne()
    .HasForeignKey(member => member.ProjectId)
    .OnDelete(DeleteBehavior.Cascade);
builder.Navigation(project => project.Members).UsePropertyAccessMode(PropertyAccessMode.Field);
```

**Another aggregate:** a foreign key with no navigation on the domain side (`HasOne<Other>().WithMany()`), so the database keeps the reference valid while the domain holds only the id. Choose the delete behavior deliberately and say why in a comment:

`backend/src/AppTemplate.Infrastructure/Data/Configurations/ApplicationUserConfiguration.cs`:
```csharp
// Deleting a user (their profile) deletes their account, and Identity's own foreign keys
// take its roles, claims and tokens with it.
builder
    .HasOne(account => account.Profile)
    .WithOne()
    .HasForeignKey<ApplicationUser>(account => account.ProfileId)
    .OnDelete(DeleteBehavior.Cascade);
```

- **Cascade** when the row means nothing without the other aggregate (an account without its profile, a membership without its user).
- **No foreign key, a plain id** when the row must outlive the other aggregate, or the relation doesn't matter to queries (the guide's `Project.OwnerId`), with a comment.
- **A join entity** (a person on a team) is a child of the aggregate that owns the relation, with a composite key (`HasKey(member => new { member.ProjectId, member.UserId })`), not a many-to-many skip navigation.
- Never a navigation from one root to another, and never `Include` across aggregates.

## Query services
For lists, pages and read models that don't need the aggregate (AGENTS.md §4):
- The interface is in the use case's folder (`IListUsersQueryService`); the class is `Data/Queries/<Name>QueryService.cs`, registered as scoped in `InfrastructureServiceExtensions`, keeping the context in `private readonly ApplicationDatabaseContext _db = db;`.
- `FromSqlRaw` selects **every mapped column** by its snake_case name and filters with `WHERE`; input goes only through `{0}` placeholders, never interpolated. Ordering, paging, the DTO projection and the count are LINQ on top, with a stable order: the entity's `ApplyOrdering(sort)` extension (`Data/Queries/UserQueryExtensions.cs`), which ends with the id. Searches ignore case and accents (`unaccent`, ADR 027).
- `AsNoTracking()`, the request's `CancellationToken`, and a bounded page size.

## Migrations
1. From `backend/`:
   ```bash
   dotnet ef migrations add <PascalCaseName> --project src/AppTemplate.Infrastructure --startup-project src/AppTemplate.Web -o Data/Migrations
   ```
2. **Read the generated code:** table and column names, types and lengths, the delete behaviors, the indexes. A non-null column added to an existing table gets a `defaultValue` from EF to fill old rows: drop it in the same migration unless the model declares that default.
3. `dotnet csharpier format .` (migrations are generated unformatted).
4. `dotnet test --project tests/AppTemplate.IntegrationTests --filter "FullyQualifiedName~MigrationDrift"`: it fails when the model and the migrations disagree.

Never edit an applied migration; add a new one. Never rename a table or column without a migration that keeps the data. In production the migrations run as a bundle before the API starts (ADR 034), so a migration must work against the running release's data.

## The save pipeline
- Interceptors run in their registration order: `TimestampInterceptor` (timestamps, and the root's `UpdatedAtUtc` when only a child changed), then `EventDispatchInterceptor` (publishes domain events after the save). Keep that order when adding one.
- Never name an EF Core or Npgsql exception type in UseCases.
- Code that opens its own transaction runs it inside `Database.CreateExecutionStrategy().ExecuteAsync(...)` (Aspire's retrying strategy); a single `SaveChanges` needs nothing.

## Other adapters
- A class that talks to the outside world implements a port (`Core/Interfaces` or `UseCases/Interfaces`), lives in the folder for its concern (`Email/`, `Identity/`, `Caching/`), keeps its dependencies in `private readonly` fields, and is registered behind the interface only.
- Its settings are an options class validated at startup ([backend conventions](backend-conventions.md#options)).
- Only Infrastructure uses ASP.NET Core Identity, EF Core, Npgsql, MailKit and StackExchange.Redis.

## Checklist
- [ ] Explicit snake_case plural table; lengths from domain constants; ids generated as the domain intends.
- [ ] Converters registered; nullable Vogen properties use the named converter.
- [ ] Every foreign key has a chosen, commented delete behavior and an index if queried.
- [ ] Migration reviewed, formatted, and `MigrationDrift` passes.
- [ ] Integration tests for new queries and constraints (`BaseEfRepoTestFixture`), marked `RequiresDocker`.
