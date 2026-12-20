---
title: "API Reference"
weight: 40
---

# API Reference

The API is documented as an [OpenAPI](https://spec.openapis.org/oas/) document, generated automatically from the FastEndpoints route/DTO/validator metadata - not hand-written. There's nothing to keep in sync manually; add or change an endpoint and the document updates itself.

## The committed contract and the Angular types

The document is also **committed** as `backend/openapi/v1.json`, so a contract change shows up in code review:

1. Change an endpoint, request or response.
2. Run `scripts/export-openapi.sh` from the repo root. It starts the API briefly on a loopback port, before anything connects to Postgres, and writes the document. The output is byte-identical across runs.
3. Run `npm run api:generate` in `frontend/`. [openapi-typescript](https://openapi-ts.dev/) writes `src/app/core/types/api-types.ts`.
4. Commit both files.

Feature services keep using Angular's `HttpClient`. They get **types**, not a generated client: models are aliases such as `ApiSchema<'UserRecord'>`, so a renamed or removed field becomes a compile error. CI regenerates both files and fails if either differs from what is committed.

Non-nullable properties are marked `required` (`RequireNonNullablePropertiesSchemaProcessor`), so `id` is `number` and not `number | undefined`. Nullable ones stay optional.

## Browsing it

All three are wired up in `MiddlewareConfigurations.UseAppMiddleware`. Behind the `/api` prefix (the Angular dev proxy, the published gateway) they're at `/api/scalar/v1` and so on: the proxy sends `X-Forwarded-Prefix: /api`, which the API trusts from its known proxies and uses as its `PathBase`, so their links stay under the prefix. Scalar's page runs an inline script, so the gateway gives `/api/scalar/` its own Content Security Policy, and every other route keeps the app's strict one. The document and Scalar are public in every environment, and Swagger UI is Development only ([ADR 028]({{< relref "architecture-decisions/adr-028-public-api-reference-and-committed-contract" >}})):

- **[Scalar](https://scalar.com/)** at `/scalar/v1` - the recommended interactive reference (try-it-out, code samples).
- **Swagger UI** at `/swagger` - the more traditional alternative, in Development only.
- **Raw document** at `/openapi/v1.json` - what both UIs above render; also what you'd feed to a client code generator (e.g. `openapi-generator`, NSwag's own client generator, or Orval for the Angular side) or import into Postman/Insomnia.

## OpenAPI version

Generation goes through [FastEndpoints.Swagger](https://fast-endpoints.com/docs/swagger-support), which is built on [NSwag](https://github.com/RicoSuter/NSwag) - it targets **OpenAPI 3.0.x**. The [OpenAPI Specification](https://spec.openapis.org/oas/) has since moved to 3.1 and [3.2](https://swagger.io/specification/v3.2/), which add things like JSON Schema 2020-12 alignment and webhooks; NSwag doesn't generate those newer versions yet. If you need 3.1+ output specifically, the alternative is .NET's own `Microsoft.AspNetCore.OpenApi` (via `AddOpenApi()`/`MapOpenApi()`), which does target 3.1 - that's a bigger change (it doesn't understand FastEndpoints metadata the same way NSwag's ASP.NET Core integration does) and isn't something this template does by default.

## Document metadata

Title/version/description for the generated document are set in `Program.cs`:

```csharp
.SwaggerDocument(o =>
{
    o.ShortSchemaNames = true;
    o.DocumentSettings = s =>
    {
        s.Title = "AppTemplate API";
        s.Version = "v1";
        s.Description = "REST API for AppTemplate.";
    };
});
```

Update these (via `scripts/rename-template.sh` for the title, directly for the description) as the API grows beyond the `User` reference feature.

## API conventions

- **REPR pattern** - one FastEndpoints class per endpoint, each in its own folder (`Web/Endpoints/<Feature>/<Verb>/`) with its own request and `Validator<T>`. See [ADR 003]({{< relref "architecture-decisions/adr-003-fastendpoints-mediator" >}}) and [ADR 026]({{< relref "architecture-decisions/adr-026-a-folder-per-endpoint" >}}).
- **Resources** - routes are resources and HTTP methods, with the `/auth/*` action routes as a recorded exception; see [Designing the API]({{< relref "guides/api-design" >}}). Paged collections sort (`sort=name`, `sort=-name`) and search (`q`) on the server ([ADR 027]({{< relref "architecture-decisions/adr-027-server-side-sorting-and-search" >}})).
- **Errors** - a use case failure is an [RFC 9457](https://www.rfc-editor.org/rfc/rfc9457) problem details response (`application/problem+json`); request validation is FastEndpoints' `ErrorResponse`. Only request validation's 400 carries an `errors` object of camelCase field name to messages; a use case's error is a problem whose `detail` is its message. Handlers return `Redakas.Results` unions, and `Web/Extensions/ResultExtensions.cs` is the only place that maps them to a status code ([ADR 021]({{< relref "architecture-decisions/adr-021-results-as-union-types" >}})). See [ADR 009]({{< relref "architecture-decisions/adr-009-problem-details-error-contract" >}}).
- **Routes** - endpoints are unversioned (`/users`), and the browser calls them as `/api/users` through the Angular dev server's proxy (or the production host). When the API gets outside clients and needs breaking changes, add FastEndpoints' URL versioning; the full template's ADR 015 shows how.
