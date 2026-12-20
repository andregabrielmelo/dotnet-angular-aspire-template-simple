---
paths:
  - "backend/tests/**"
---

# Backend tests

Extends [AGENTS.md](../../AGENTS.md) §9; when they disagree, AGENTS.md wins. Decisions: ADR 006 (the test stack), ADR 019 (Microsoft.Testing.Platform).

## When this applies
Every backend change: a change in observable behavior changes or adds tests in the same commit.

## Which project
| What changed | Test it in | Folder and class |
|---|---|---|
| An aggregate or value object method | `AppTemplate.UnitTests` | `Core/<Name>Aggregate/<Root><Method>` (`UserUpdateName`), `Core/ValueObjects/<Type><Member>` (`EmailAddressTryCreate`) |
| A handler's decisions | `AppTemplate.UnitTests` | `UseCases/<Feature>/<VerbNoun>HandlerHandle` (`UpdateUserHandlerHandle`) |
| A configuration, migration, query service, repository or Identity adapter | `AppTemplate.IntegrationTests` (real Postgres) | on `BaseEfRepoTestFixture` (`Data/ListUsersQueryServiceList`) |
| An HTTP contract: route, status, problem body, headers, validation, authorization | `AppTemplate.FunctionalTests` | `<Feature>/<Resource><Verb>` (`User/UserUpdate`, `Auth/AuthLoginPost`), cross-cutting in `Security/`, `Caching/`, `Middleware/` |
| Layering, placement or naming | `AppTemplate.ArchitectureTests` | fix the code, not the rule (AGENTS.md §9) |
| The AppHost's composition, or a critical user journey | `AppTemplate.AspireTests` (`AppHostStartup`, Playwright in `EndToEnd/`) | journeys only, never rules |

## Steps
1. **Pick the project** from the table; a domain rule gets a unit test even when a functional test covers the route.
2. **Name** the class `<Type><Member>` and each method as a sentence about the behavior (`RaisesNothingGivenTheSameName`, `UpdatesTheCallersOwnProfileWithoutPermissions`). One behavior per test, Arrange-Act-Assert separated by blank lines.

   `backend/tests/AppTemplate.UnitTests/Core/UserAggregate/UserUpdateName.cs`:
   ```csharp
   [Fact]
   public void ChangesTheName()
   {
       var user = TestUsers.Saved();
       var newName = UserName.From("Grace Hopper");

       user.UpdateName(newName);

       user.Name.ShouldBe(newName);
   }
   ```
3. **Unit tests of handlers** substitute the repository and ports with NSubstitute and call `Handle` directly; no EF Core, no in-memory provider.
4. **Functional tests** sign in for real and use their own data:

   `backend/tests/AppTemplate.FunctionalTests/User/UserUpdate.cs`:
   ```csharp
   [Trait(TestCategories.Name, TestCategories.RequiresDocker)]
   public class UserUpdate(CustomWebApplicationFactory<Program> factory)
       : IClassFixture<CustomWebApplicationFactory<Program>>
   {
   // ...
       [Fact]
       public async Task UpdatesTheCallersOwnProfileWithoutPermissions()
       {
           var (me, session) = await factory.CreateSignedInSessionAsync();
   ```
   - `factory.CreateSignedInSessionAsync(role)` returns the user and a `TestSession` (a cookie jar that sends the antiforgery token); `factory.CreateUserAsync(role)` only creates the account.
   - Shared calls for a feature go in a static helper, imported with `using static`.
   - Status codes with `Ardalis.HttpClientTestExtensions` or by asserting the response; emails through `factory.EmailSender` (`LastLinkParamsTo(email)` follows an emailed link).
5. **Run** the project you touched, then the whole solution before calling it done.

## What to cover
- **Aggregate methods:** success, each refusal (`Should.Throw<TooManyMembersException>(...)`), limits at the boundary, idempotent repeats, the events raised (and not raised).
- **Value objects:** valid, each invalid input, normalization (trimming), equality.
- **Handlers:** every result they can return, through `backend/tests/Shared/ResultAssertions.cs` (`ShouldSucceed()` returns the value, `ShouldFailWith(error or type)` the `Error`): success, `NotSignedIn`, `NotFound`, the `Forbidden` for someone else's resource, the permission that overrides ownership, the `Invalid` error for a value `TryCreate` refuses, and the cache tags removed after saving.
- **Endpoints:** the success status and body, a 400 with the field name, each failure status and `detail`, 401 signed out, and for a public route its entry in `EndpointAuthorization`.
- **Persistence:** constraints, cascades, a query service's paging, filtering and ordering.

## Rules
- **`TestContext.Current.CancellationToken`** wherever something takes a token.
- **`[Trait(TestCategories.Name, TestCategories.RequiresDocker)]`** on every class that needs Postgres or Redis (integration, functional); a machine without Docker skips them with `--filter "Category!=RequiresDocker"`.
- **Each test makes its own users and data;** classes in a project share one database, and functional classes run one at a time (FastEndpoints' static state).
- **Shouldly** for assertions, **NSubstitute** for doubles; no other assertion or mocking library.
- **The clock:** a test that moves `factory.Time` gets its own factory (as `SessionStampValidation` does). A test expecting a cache hit right after a removal advances the clock first.
- **Writes outside a use case** (helpers creating users) drop the cache tags the use case would.
- **Never use EF Core's in-memory provider,** and no test authentication handler.
- **Microsoft.Testing.Platform options:** `--max-parallel-test-modules 1` keeps a solution-wide run from starting containers while the browser test runs (Chromium abandons its request, `net::ERR_NETWORK_CHANGED`), `--project` picks the project, `--output Detailed` lists every test, and a project a filter leaves empty fails with exit code 8 (`--ignore-exit-code 8`).
- Underscores are allowed in test method names (CA1707 is off in `tests/`), but sentence names without them are the norm.

## Checklist
- [ ] Every new `Result` path and every new status code has a test.
- [ ] Classes named `<Type><Member>`, methods as sentences, AAA.
- [ ] `RequiresDocker` on container-backed classes.
- [ ] From `backend/`: `dotnet test AppTemplate.slnx --max-parallel-test-modules 1` (Podman: `DOCKER_HOST` and `TESTCONTAINERS_RYUK_DISABLED=true`), or `dotnet scripts/BuildTestFormat.cs` from the root, and report the actual results.
