---
paths:
  - "backend/src/AppTemplate.Core/**"
---

# Domain model: aggregates, value objects, relations, domain services

Extends [AGENTS.md](../../AGENTS.md) §5 and the [design principles](../../docs/content/principles.md); when they disagree, AGENTS.md wins. Decisions: ADR 005 (Vogen ids), ADR 020 (the shared kernel), ADR 022 (domain exceptions), ADR 023 (value objects throw). The persistence side of each step is in [persistence](persistence.md); a complete example is [Adding a feature](../../docs/content/guides/adding-a-feature.md).

## When this applies
Adding or changing an aggregate, a child entity, a value object, an enum, a specification, a domain event or a domain service. Model on `Aggregates/UserAggregate/` (a small root with events) and the `Project` aggregate in Adding a feature.

## Steps: a new aggregate
1. **Folder** `backend/src/AppTemplate.Core/Aggregates/<Name>Aggregate/`, holding the root, its children, its id and primitives, and the sub-folders it needs: `Events/`, `Exceptions/`, `Handlers/`, `Specifications/`. No empty folders.
2. **The id:** a Vogen value object, `<Name>Id`.
   - **By the database,** the default (AGENTS.md §5): `[ValueObject<int>(deserializationStrictness: DeserializationStrictness.AllowAnything)]` with a `Validate` for `> 0`, mapped with `ValueGeneratedOnAdd()` (`UserId`, and `ProjectId` in Adding a feature). EF's temporary keys are negative, hence `AllowAnything`.
   - **By the app,** only when a client must make a child's id so a retried add is idempotent, or the id is needed before saving; say why in the configuration's comment: `[ValueObject<Guid>]` with `New() => From(Guid.CreateVersion7())`, mapped with `ValueGeneratedNever()`.

   ```csharp
   [ValueObject<Guid>]
   public readonly partial struct OrderId
   {
       public static OrderId New() => From(Guid.CreateVersion7());
   }
   ```
3. **The root:** `EntityBase<TSelf, TId>` and `IAggregateRoot` (from the `Redakas.SharedKernel` package, ADR 020), plus Core's own `IHasTimestamps` (`CreatedAtUtc`/`UpdatedAtUtc` with private setters, set only by Infrastructure's `TimestampInterceptor`). Limits are `public const int Max...`.

   `backend/src/AppTemplate.Core/Aggregates/UserAggregate/User.cs`:
   ```csharp
   public class User(UserName name) : EntityBase<User, UserId>, IAggregateRoot, IHasTimestamps
   ```
4. **Construction:** a `public static <Name> Create(...)` that takes valid value objects (and makes the id when the app makes it), guarding what only a bug could get wrong (`Guard.Against.Null`). A root with children has a private parameterless constructor for EF.
5. **State:** properties with `private set`. Children in a `private readonly List<T>`, exposed read-only (`public IReadOnlyCollection<Member> Members => _members.AsReadOnly();`).
6. **Behavior:** one public method per thing the business does (`UpdateName`, `AddMember`). Actions return `void`; one that can be refused throws its rule's exception (ADR 022). Never return `this` (CQS). Time comes in as `DateTimeOffset now`, the acting user as a `UserId`. Make repeats harmless where a client may retry (adding an existing id succeeds and changes nothing; `UpdateName` with the same name raises no event).

   `backend/src/AppTemplate.Core/Aggregates/UserAggregate/User.cs`:
   ```csharp
   public void UpdateName(UserName newName)
   {
       if (Name == newName)
       {
           return;
       }
   ```
7. **Exceptions:** `Exceptions/<Rule>Exception.cs`, one sealed class per rule deriving from `DomainException` (Redakas.SharedKernel's), with a `public const string DefaultMessage` written for the user ([results and exceptions](results-and-exceptions.md)). The `Error`s handlers return go in `UseCases/<Feature>/<Aggregate>Errors.cs`, not here.
8. **Specifications:** `Specifications/<Name>By<What>Specification.cs`. The one a write loads with includes every child it may change; read-only ones end with `.AsNoTracking()`.
9. **Persistence and tests:** a configuration, a migration and the Vogen converter ([persistence](persistence.md)); unit tests per method, `<Root><Method>` ([testing](testing.md)).

## Child entities
- Derive from `EntityBase<TSelf, TId>`, with their own Vogen id and the parent's id as a property.
- **Only the root changes them:** the constructor and every mutator are `internal`, so code outside Core can't bypass the root's rules (`internal void Rename(MemberName name) => Name = name;`).
- A child belongs to exactly one root and is never loaded, saved or referenced on its own: no repository, specification or endpoint of its own outside the root's routes.

## Relations between aggregates
- **Reference another aggregate by its id only** (`Project.OwnerId : UserId`), never by a navigation property or a collection of the other root. Each aggregate is loaded and saved on its own, and a save changes one aggregate, unless half of the change would be wrong; record such an exception.
- **A rule across aggregates** ("fill in the owners' names") goes in the use case, which loads each through its own repository or specification, or, when it's a real domain rule over several objects, in a domain service.
- **What happens on delete** is chosen per reference and written in the configuration with a comment (cascade from the owner, or keep a plain id that may dangle) ([persistence](persistence.md#relations)).
- **A child that represents a relation** (a person on a team) is a child entity of the root that owns the relation, with an idempotent add and a limit.

## Value objects
- **One primitive with an invariant** (a name, an id) → a Vogen `readonly partial struct` with `public const int MaxLength` and a `Validate` that returns `Validation.Invalid("<message for the user>")`; add a `NormalizeInput` when input is trimmed. The converter goes in `VogenEfCoreConverters` ([persistence](persistence.md)).

  `backend/src/AppTemplate.Core/Aggregates/UserAggregate/UserName.cs`:
  ```csharp
  [ValueObject<string>(conversions: Conversions.SystemTextJson)]
  public readonly partial struct UserName
  {
      public const int MaxLength = 100;

      private static Validation Validate(in string name)
  ```
- **Several values that belong together** (an address's local part and domain) → an immutable `sealed class : ValueObject` with a private constructor that validates, and a `Create` that throws an `ArgumentException` for an invalid value (ADR 023). Never a `Result`: Core doesn't reference `Redakas.Results`.

  `backend/src/AppTemplate.Core/ValueObjects/EmailAddress.cs`:
  ```csharp
  public sealed partial class EmailAddress : ValueObject
  // ...
  public static EmailAddress Create(string address) => new(address);
  ```
- **A value a user gives that the request validator can't fully check** → a `TryCreate` beside `Create`: a `bool` with the value as an `out` parameter (`[NotNullWhen(true)]`), which builds the value and turns the constructor's `ArgumentException` into `false`, and no message; the handler returns the `Error`. Add it only when a handler needs it. `Create` is for values already known to be valid: stored ones, seed data, tests.
- Value objects used by one aggregate live in its folder; shared ones in `Core/ValueObjects/`, one file each (namespace `AppTemplate.Core.ValueObjects`). Don't wrap a plain string with no rule.

## Enumerations
- **A plain `enum` by default,** next to its aggregate.
- **A SmartEnum only when each value carries data or behavior** (`Permission`, `Role` with its permissions, in UseCases), stored by name. Renaming a value is a data migration and an API change.

## Domain events
- `Events/<Fact>Event.cs`: a record of a past fact that something else reacts to, carrying ids (not whole entities, not personal data or secrets it doesn't need; never log one that carries them), declared `: DomainEventBase` (Redakas.SharedKernel's, a Mediator `INotification`). Register it in the method that makes the fact true (`User.UpdateName` registers `UserNameUpdatedEvent`); it's published after `SaveChanges` succeeds. An event that needs a database-assigned id is published by the use case after saving (`UserRegisteredDomainEvent`).
- Handlers: `Handlers/<Fact>EventHandler.cs`, in Core only, using only repositories, Core ports (`IEmailSender`) and `ILogger<T>` (`ConventionTests.DomainEventHandlers_LiveInCore`). Best-effort: a failing handler is logged and never fails the request. Work that must happen isn't an event handler's job (the full template has a transactional outbox).
- Add an event only when something reacts to it.

## Domain services
Follow this order, and stop at the first that fits:
1. **The aggregate root,** or an entity inside it, when the behavior belongs to one object (`User.UpdateName`).
2. **A value object** when it's about that value's own data (`EmailAddress`).
3. **A domain service** only for a genuine domain operation, a business rule or calculation, that involves several domain objects and belongs naturally to none of them. Complex logic is not a reason, and neither is making an entity smaller.

When one is warranted:
- **Place and name:** `Core/Services/` (create the folder with the first one), `<Name>.cs`, named for the operation in the domain's language (a policy or a calculation, `PricingPolicy`), not `<Aggregate>Service` or `<Aggregate>Manager`.
- **Shape:** stateless; domain objects come in as arguments; a value comes out. It may change the aggregates it's given only through their public methods.
- **Dependencies:** preferably none, which makes it a `static` class or one created with `new`. A Core abstraction (`IRepository<T>` or a port in `Core/Interfaces`) only when the operation genuinely needs data beyond its arguments. Never `DbContext`, HTTP, email, Identity or anything from Infrastructure (`LayerDependencyTests`).
- **No interface by default.** Add `I<Name>` only for a real second implementation or a dependency that must be inverted.
- **With dependencies:** kept in `private readonly` fields, registered as scoped in `InfrastructureServiceExtensions`.
- **Not a domain service:** ordinary orchestration (load, authorize, save, invalidate the cache, send email), which stays in the UseCases handler even when several handlers share a step; domain event handlers and other classes that merely live in Core.

## Rules
- Core references no other project, only the libraries it declares (Redakas.SharedKernel, GuardClauses, Specification, Vogen, `Mediator.Abstractions` for events, the logging abstractions). Never EF Core, ASP.NET Core or UseCases.
- No public setter, public constructor of a child, or public collection that bypasses the root.
- The domain checks its own invariants even when a request validator repeats them.
- `User` is the profile; credentials belong to the Identity account, never to the aggregate.
- Explicit null checks; no `x is { } y`.

## Checklist
- [ ] The behavior is in the first place that fits: root, value object, then (rarely) a domain service.
- [ ] Private setters, `internal` child mutators and a static `Create`.
- [ ] Methods return `void`, and refusals throw a `DomainException` from `Exceptions/`.
- [ ] Other aggregates referenced by id only.
- [ ] Unit tests for each method's success and each refusal; `dotnet test --project tests/AppTemplate.UnitTests` and `--project tests/AppTemplate.ArchitectureTests`.
