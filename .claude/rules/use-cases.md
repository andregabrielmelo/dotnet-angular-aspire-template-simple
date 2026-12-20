---
paths:
  - "backend/src/AppTemplate.UseCases/**"
---

# Use cases: commands, queries and handlers

Extends [AGENTS.md](../../AGENTS.md) §4; when they disagree, AGENTS.md wins. Decisions: ADR 003 (Mediator), ADR 011 (permissions), ADR 017 (caching). Results and errors are in [results and exceptions](results-and-exceptions.md).

## When this applies
Adding or changing what the application does for one request. Model on `backend/src/AppTemplate.UseCases/Users/Update/` (a command with resource-based authorization and cache invalidation), `Users/GetCurrent/` (a cached query) and `Users/List/` (a query service).

## Steps
1. **Folder** `UseCases/<Feature>/<Verb>/`: `<Feature>` is the plural noun of the aggregate root (`Users`), of a child collection with use cases of its own (no repository of its own), or of a feature without an aggregate (`Authentication`); `<Verb>` is only the verb (`Update`, `Register`, `GetCurrent`), the type inside keeps the full name (`UpdateUserCommand`). The endpoint folder is the same.
2. **The message,** `<VerbNoun>Command.cs` or `<VerbNoun>Query.cs`: a `record` implementing `ICommand<Result<T>>` / `ICommand<Result>` for a change, or `IQuery<Result<T>>` for a read (CQS: a query changes nothing). Its properties are value objects and ids where the endpoint can build them safely (`UserId`, `UserName`), and raw primitives where building the value can fail (an email as a `string`, built in the handler with `TryCreate`). An XML comment says what's not obvious (PATCH-like fields, idempotency, who may call it).

   `backend/src/AppTemplate.UseCases/Users/Update/UpdateUserCommand.cs`:
   ```csharp
   public record UpdateUserCommand(
       UserId UserId,
       UserName UserName,
       string? PhoneNumber,
   // ...
   ) : ICommand<Result<UserDto>>;
   ```
3. **The handler,** `<VerbNoun>Handler.cs`: `public class <VerbNoun>Handler(deps...) : ICommandHandler<TCommand, Result<T>>` (or `IQueryHandler`), using the primary-constructor parameters directly. Dependencies: `IRepository<TRoot>`, a query service, `ICurrentUser`, `TimeProvider`, `HybridCache`, the ports in `UseCases/Interfaces` and `Core/Interfaces`. Never `DbContext`, EF Core or anything from Infrastructure or Web (`LayerDependencyTests`).
4. **The handler's body, in this order:**
   1. **Who is calling**, when it matters: `var userId = currentUser.Id; if (userId is null) return AuthenticationErrors.NotSignedIn;`
   2. **Load** the aggregate by id or through its specification, whole, with the children the change needs.
   3. **Access:** hide what the caller may not know exists with the feature's `NotFound`; refuse what they may see but not do with a `Forbidden` error on `<Aggregate>Errors`, one per refused action (`UserErrors.CannotUpdateOthers`). A permission that overrides ownership is checked with `currentUser.HasPermission(Permission.X)`.
   4. **Build** values that can fail: `if (!EmailAddress.TryCreate(command.Email, out var email)) return AccountErrors.InvalidEmail;`. `Create` throws, so it's never for what a user sent (ADR 023).
   5. **Change** the aggregate through its methods. A refused rule throws a `DomainException`, which `DomainExceptionMiddleware` answers (ADR 022); don't catch it.
   6. **Save once:** `AddAsync` for a new aggregate, `DeleteAsync` to remove one, `UpdateAsync` for a root without children (`UpdateUserHandler`), and `SaveChangesAsync` for a tracked root whose children have ids the app makes, since `Update()` would mark a new child as an existing row.
   7. **After saving:** invalidate cache tags, publish an event that needs a database-assigned id (`RegisterUserHandler` publishes `UserRegisteredDomainEvent`), ask a port for an email.
   8. **Return** a DTO, never the aggregate.

   `backend/src/AppTemplate.UseCases/Users/Update/UpdateUserHandler.cs`:
   ```csharp
   var user = await repository.GetByIdAsync(command.UserId, cancellationToken);
   if (user == null)
       return UserErrors.NotFound;

   var isOwnProfile = currentUser.Id == user.Id;
   if (!isOwnProfile && !currentUser.HasPermission(Permission.UsersWrite))
       return UserErrors.CannotUpdateOthers;
   ```
5. **Unit tests,** `<VerbNoun>HandlerHandle` in `AppTemplate.UnitTests/UseCases/<Feature>/`, one test per `Result` the handler returns ([testing](testing.md)).
6. **The endpoint** ([endpoints](endpoints.md)).

## Repository or query service?
- **`IRepository<TRoot>` + a specification** to load an aggregate, change it and save it, or to read one aggregate by id. Read-only specifications call `.AsNoTracking()`.
- **A query service** for read models: lists, pages, joins, projections, sums in SQL. The interface goes in the use case's folder (`Users/List/IListUsersQueryService.cs`), returns DTOs, and is implemented in `Infrastructure/Data/Queries/` ([persistence](persistence.md#query-services)).
- Don't add a repository method per query, and don't load whole aggregates to show a list.

## DTOs
- `<Name>Dto` records, in `UseCases/<Feature>/` when shared by several use cases (`UserDto`), or in the use case's folder when only it returns one (`CurrentUserDto`). A static `FromEntity` factory is welcome once two handlers build the same one (`ProjectDto.FromEntity` in [Adding a feature](../../docs/content/guides/adding-a-feature.md)).
- Value objects inside DTOs are fine (`UserId`, `UserName`); Web maps them to primitives.
- Fill in what the caller needs and nothing more.

## Caching
- A query opts in by implementing `ICacheable`: `CacheKey` is `nameof` the query plus every value the result depends on (defaults filled in), `CacheTags` from `CacheTags`, and a `CacheProfile` when the default lifetimes don't fit. The handler has no cache code.

  `backend/src/AppTemplate.UseCases/Users/GetCurrent/GetCurrentUserQuery.cs`:
  ```csharp
  public record GetCurrentUserQuery(UserId UserId) : IQuery<Result<CurrentUserDto>>, ICacheable
  {
  // ...
      public string CacheKey => $"{nameof(GetCurrentUserQuery)}-v2-{UserId.Value}";
  ```
- **A cached shape that changes gets a new key** (the `v2` above): old entries no longer deserialize.
- **Never cache a query whose handler authorizes per caller:** a hit skips the handler. Never cache a caller-dependent result under a key without the caller's id.
- **Every write that changes a cached result removes its tags** after saving, with `HybridCache.RemoveByTagAsync`:

  `backend/src/AppTemplate.UseCases/Users/Update/UpdateUserHandler.cs`:
  ```csharp
  await cache.RemoveByTagAsync(
      [CacheTags.User(user.Id), CacheTags.UserList],
      cancellationToken
  );
  ```

## Rules
- **Mediator only** (martinothamar/Mediator, source-generated), never MediatR. A handler never sends another command; shared steps are a private method, a specification or a domain method.
- **Domain event handlers don't live here** (they're in Core, `Aggregates/<Aggregate>/Handlers/`, `ConventionTests.DomainEventHandlers_LiveInCore`). A reaction that needs a UseCases port (an account email through `IIdentityService`) is done by the use case itself, as `RegisterUserHandler` does.
- **Resource-based authorization lives here,** through `ICurrentUser`, checked against freshly loaded data every time.
- **No business rule** that belongs to an aggregate or value object; the handler orchestrates.
- **Async with the `CancellationToken`** passed to every call.
- **Log through `ILogger<T>`** only what an `Unexpected`/`Unavailable` error hides from the caller; never the command.
- **Constants** that aren't one aggregate's live in `UseCases/Constants/` (`PasswordConstants`, `PaginationConstants`).

## Checklist
- [ ] Folder and names match: `<VerbNoun>Command`/`Query`, `<VerbNoun>Handler`, same folder as the endpoint.
- [ ] `NotSignedIn`, `NotFound` and `Forbidden` handled before any change.
- [ ] One save, with the repository method that fits the aggregate.
- [ ] Cache tags removed by every write that affects a cached query; no per-caller query cached.
- [ ] Unit tests for every result; `dotnet test --project tests/AppTemplate.UnitTests` and `--project tests/AppTemplate.ArchitectureTests`.
