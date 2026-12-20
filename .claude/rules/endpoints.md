---
paths:
  - "backend/src/AppTemplate.Web/Endpoints/**"
  - "backend/src/AppTemplate.Web/Extensions/**"
  - "backend/openapi/**"
---

# Endpoints (the template's "controllers")

Extends [AGENTS.md](../../AGENTS.md) §3; when they disagree, AGENTS.md wins. Decisions: ADR 003 (FastEndpoints and Mediator), ADR 009 (problem details), ADR 011 (permissions), ADR 014 (rate limiting), ADR 025 (resource-oriented routes), ADR 026 (a folder per endpoint), ADR 028 (the committed contract). The route design guide is [Designing the API](../../docs/content/guides/api-design.md); read it before adding or changing a route.

The template has no MVC controllers: each HTTP operation is one FastEndpoints class (REPR: Request, Endpoint, Response).

## When this applies
Adding or changing an HTTP operation, its request, validation, response or OpenAPI description. Model on `backend/src/AppTemplate.Web/Endpoints/Users/Update/` (a command with a body and a mapper) and `backend/src/AppTemplate.Web/Endpoints/Users/Get/` (a query with a permission).

## Steps
1. **Design the route** by [Designing the API](../../docs/content/guides/api-design.md): a resource and a standard method first; for a non-CRUD operation try a PATCHed field, then a sub-resource with PUT/DELETE, then a new resource in a related collection. An action route only when none fits, recorded in the guide's Exceptions table. Never a secret in a URL (a code or token goes in the body).
2. **Write the use case first** ([use cases](use-cases.md)). The endpoint folder has the same name: `UseCases/Users/Update/` ↔ `Web/Endpoints/Users/Update/`, namespace `AppTemplate.Web.Endpoints.Users.Update`.
3. **The request,** `<Folder>Request.cs`: a `sealed class` with `{ get; set; }` properties named as the JSON fields, route values included (`Id`), primitives only (`int`, `string`, `Guid`), `required` for required body fields, an XML `<summary>` on anything not obvious (it feeds the OpenAPI document). No Data Annotations.
4. **The validator,** `<Folder>Validator.cs`: `sealed class ... : Validator<<Folder>Request>`. Check shape and limits, using the domain's constants (`UserName.MaxLength`), so a bad value is a 400 and never a thrown exception in the endpoint.

   `backend/src/AppTemplate.Web/Endpoints/Users/Update/UpdateUserValidator.cs`:
   ```csharp
   public sealed class UpdateUserValidator : Validator<UpdateUserRequest>
   // ...
           RuleFor(x => x.Name)
               .NotEmpty()
               .WithMessage("Name is required")
   // ...
               .MaximumLength(UserName.MaxLength)
   ```
5. **The response:** a `<Name>Record` at `Web/Endpoints/<Feature>/` when several endpoints return it (`UserRecord`), or `<Name>Response.cs` / a `Mapper` in the folder when only this one does. Never return an entity, aggregate, value object or use-case DTO directly: map to primitives.
6. **The endpoint,** `<Folder>Endpoint.cs`: `public class <Folder>Endpoint(IMediator mediator) : Endpoint<<Folder>Request, Results<Ok<T>, ProblemHttpResult>>` (or `Created`, `NoContent`, `Accepted`).
7. **`Configure()`**, in this order:
   - the verb and route (`Put("/users/{id}")`);
   - access: nothing for "any signed-in user", `Permissions(Permission.X)` for a coarse check, or `AllowAnonymous()` plus a rate-limit policy;
   - `Summary` (summary, description, an example request, every status in `s.Responses`), `Tags("<Feature>")`, and `Description(b => b.Accepts<...>().Produces<...>(200, ...).ProducesProblem(...))` for each problem status.

   `backend/src/AppTemplate.Web/Endpoints/Authentication/ConfirmEmail/ConfirmEmailEndpoint.cs`:
   ```csharp
   Post("/auth/confirm-email");
   AllowAnonymous();
   Options(builder =>
       builder.RequireRateLimiting(RateLimitingConfigurations.AuthenticationPolicy)
   );
   ```
8. **`ExecuteAsync`**: turn the request into a command or query (value objects built with `From`, which the validator has made safe; an optional field that's blank becomes `null`), send it once, and map the `Result` through `ResultExtensions`.

   `backend/src/AppTemplate.Web/Endpoints/Users/Get/GetUserEndpoint.cs`:
   ```csharp
   var result = await mediator.Send(
       new GetUserQuery(UserId.From(request.Id)),
       cancellationToken
   );
   return result.ToOkResult(Map.FromEntity);
   ```
9. **Regenerate the contract:** `scripts/export-openapi.sh` from the repository root, then `npm run api:generate` in `frontend/`. Commit `backend/openapi/v1.json` and `frontend/src/app/core/types/api-types.ts` with the change; CI fails when either is stale.
10. **Functional tests,** one class per route and verb (`User/UserUpdate`, `Auth/AuthLoginPost`): success, validation (400 with the field), each error's status and `detail`, and authorization ([testing](testing.md)). A new anonymous route goes into `EndpointAuthorization`'s list.

## Rules
- **Thin:** no business rules, no `DbContext`, repository or external SDK. One `mediator.Send` per request (only `GetAntiforgeryToken`, which talks to ASP.NET Core's antiforgery service, sends none).
- **Status codes come only from `ResultExtensions`** (`ToOkResult`, `ToCreatedResult`, `ToNoContentResult`, `ToAcceptedResult`). An endpoint that answers one case its own way switches on the result (`UserId => TypedResults.Created(...)`, `Error error when error == UserErrors.X => …`) and ends with `Error error => error.ToProblem()`. Never build a `ProblemDetails` by hand or switch on `ErrorType`.
- **Email fields use FluentValidation's `EmailAddress()`** and go to the command as a `string`: it only looks for an `@`, so the handler calls `EmailAddress.TryCreate` and returns `AccountErrors.InvalidEmail`. Never call `EmailAddress.Create` on a request's email; it throws (a 500).
- **Never share a request or validator** between endpoints, and never inherit between endpoints. Duplication between two validators is expected.
- **Authorization:** every endpoint is authenticated by default. `Permissions(Permission.UsersRead)` takes the smart enum, never a string. Rules about one resource ("only the owner") are the handler's, not the endpoint's.
- **Anonymous, email-sending or expensive endpoints** get `RateLimitingConfigurations.AuthenticationPolicy` or a named policy of their own. Never FastEndpoints' `Throttle`, which trusts a client header.
- **Naming:** the folder is the use case's verb and the class its full name (`Users/Update/`, `UpdateUserEndpoint`). A few older types keep their names so the OpenAPI schema names don't change (`GetUserByIdRequest`, `GetByIdUserValidator`, `TokenRequest`); new ones use `<Folder>Request` and `<Folder>Validator`.
- **One type per file.**
- **Concurrency headers** (`ETag`, `If-Match`) aren't in this template; copy them from the full template when two people edit the same resource.

## Checklist
- [ ] The route follows the API guide, or is recorded in its Exceptions table.
- [ ] Folder, namespace and class match the use case; request and validator are the endpoint's own.
- [ ] Access is explicit (`Permissions`, `AllowAnonymous` + rate limit, or deliberately any signed-in user).
- [ ] `Summary`, `Tags` and `Description` list every status the use case can return.
- [ ] `v1.json` and `api-types.ts` regenerated; functional tests added; `EndpointAuthorization` updated for a public route.
- [ ] From `backend/`: `dotnet build AppTemplate.slnx` and `dotnet test --project tests/AppTemplate.FunctionalTests` (Docker or Podman).
