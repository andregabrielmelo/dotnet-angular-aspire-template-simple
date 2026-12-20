# Changelog

All notable changes to **this template** are documented here (not changes to projects started *from* it). Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

## [2.0.1] - 2026-12-20

### Fixed

- `main` builds again: resolving the conflict when `main` was merged into `release/2.0.0` kept 1.2.1's signature of `IdentityService`'s private `SendEmailConfirmationAsync`, without the `CancellationToken` its body and callers use, so 2.0.0 didn't compile.

## [2.0.0] - 2026-12-20

Breaking for code built on 1.x: .NET 11 and Aspire 17, the shared kernel and results from the `Redakas.SharedKernel` and `Redakas.Results` packages, a folder per endpoint with renamed use case types, the JWT key always required and `AccountLinks:ClientUrl` renamed to `WebApp:Url`, account email links with their codes in the fragment, and the frontend's new folders (`core/types/api-types.ts`). The ADRs named below say why.

### Added

- Claude Code rules in `.claude/rules/`, each loaded for the paths it names: backend conventions, endpoints, use cases, results and exceptions, the domain model, persistence, testing and the frontend, with steps and checklists built on the `User` slice.
- Design principles (KISS, YAGNI, DRY, SOLID, CQS, fail fast, and what wins when they collide) in `AGENTS.md`, explained in `docs/content/principles.md`.
- A production deployment published by the AppHost (ADR 033): a Docker Compose file with a YARP gateway (routes, SPA fallback, security headers, Scalar's own CSP) on `127.0.0.1:8080`, behind a reverse proxy on the host (`deploy/nginx/`), images pushed to a registry and tagged with the commit, and `publish.yml` with an SSH `Deploy` job running `deploy/server/deploy.sh`.
- Migrations as an EF Core bundle the API waits for in the Compose file (`AddEFMigrations`, ADR 034).
- The API trusts `X-Forwarded-Prefix` from its known proxies, as its `PathBase`, and walks back through every trusted hop (`ForwardLimit = null`); the Angular dev proxy sends the prefix too.
- Spartan UI (ADR 030): Helm components vendored in `shared/ui`, a light and dark theme from tokens that follows the system until toggled, a top bar with an account menu, and data tables (TanStack) that sort, search and page through the URL; `npm run lint` fails on palette colors (`check-tokens.mjs`).
- Signal Forms (ADR 031): every error of a field is listed under it (`<app-field-errors>`), the API's 400 field errors included (`fieldErrorsFrom`); other failures show the API's `detail` through `problemMessage`.
- Email templates in Liquid (ADR 029): an email is an `IEmail` record rendered by `LiquidEmailRenderer` (Fluid) from its `Subject`, `Text` and `Html` files and a shared layout, and sent with both bodies.
- SMTP login: `Mailserver:Username`, `Password` and `Security`, with startup validation that a password only travels over TLS, and the matching `mailserver-*` AppHost parameters.
- `DomainExceptionMiddleware`: a business rule an aggregate refuses is a `DomainException`, answered with 409 (ADR 022).
- `EmailAddress.TryCreate`, and handlers that answer an email the request validator let through but the value object refuses with a 400 (ADR 023).
- `GET /users` sorts (`sort=name`, `sort=-name`) and searches names ignoring case and accents (`q`), before paging (ADR 027), with the `unaccent` extension.
- `IHasTimestamps` and `TimestampInterceptor`: `User` gets an `UpdatedAtUtc`, set with `CreatedAtUtc` on every save, also when only its phone number changes.
- `ForwardedHeaders:KnownNetworks`, for a proxy without a fixed address.
- `ApplicationDatabaseContextFactory`, so EF's tools build the context without starting the API.
- `CodeStyleTests`: no empty property pattern to null-check (`x is { } y`).
- Docs: "Designing the API" (ADR 025).

### Changed

- The toaster loads once the browser is idle (`@defer`), which takes the initial bundle from 524 kB to 467 kB, under its 500 kB budget.
- `User.UpdateName` and `UpdatePhoneNumber` return nothing (CQS), as does the guide's `Project.Rename`.
- The frontend's folders follow Ismaestro/angular-example-app (ADR 032): `core/` by kind, `shared/` for what features reuse, and `features/<feature>/` with its own routes, pages, components and services; `npm run lint` checks it (`check-structure.mjs`). The generated API types moved to `core/types/api-types.ts`.
- The confirmation and reset links carry their code in the fragment (`/auth/confirm-email#userId=…&code=…`), never the query string, and the pages clear it from the address. `AccountEmailSender` is gone (ADR 029).
- `IEmailSender` sends an `IEmail` template, or a message given whole with a text and an optional HTML body.
- The base types and domain event dispatch come from the `Redakas.SharedKernel` package, and the `AppTemplate.SharedKernel` project and its persistence exceptions are gone (ADR 020).
- Results are C# 15 unions from `Redakas.Results`, replacing Ardalis.Result. Errors are ready-made values in UseCases (`UserErrors`, `AccountErrors`), with no codes and no request fields, so a use case's 400 has a `detail` and no `errors` (ADR 021).
- Every layer logs through `ILogger<T>`, and the per-request logs are source-generated (`Web/Logging/LogMessages`), replacing `ILoggerAdapter<T>` (ADR 024).
- A failed confirmation or reset email is logged, and the request still succeeds.
- Each endpoint has its own folder with its own request, validator and mapper, one type per file (`Web/Endpoints/<Feature>/<Verb>/`), and use case types start with their folder's verb (ADR 026). OpenAPI operation ids changed with the namespaces; schema names didn't.
- The API reference (`/openapi/v1.json` and Scalar at `/scalar/v1`) is public in every environment; Swagger UI stays Development only (ADR 028).
- The JWT signing key is always required: the AppHost generates its `jwt-signing-key` parameter when none is set, and `DevelopmentJwtSigningKey` is gone.
- `AccountLinks:ClientUrl` is now `WebApp:Url` (`WebAppSettings`).
- The event dispatch and timestamp interceptors live in `Infrastructure/Data/Interceptors/`, and the Vogen converters in `Data/Converters/`.
- Functional tests cache through one shared Testcontainers Redis (`RedisTestCache`).

## [1.2.1] - 2026-11-17

Releases 1.0.0 (2026-11-12) to 1.2.1 were made without changelog sections of their own; this is everything up to 1.2.1.

### Added

- Bearer tokens for non-browser clients: `POST /auth/token`, accepted next to the session cookie (ADR 018), after NimblePros/eShopOnWeb's token service.
- `ILoggerAdapter<T>` and `LoggerAdapter<T>`: every layer logs through the adapter, and Core and UseCases no longer reference `Microsoft.Extensions.Logging`.
- Signed-in requests tag their trace with `user.id` and their logs with `UserId` (`UserContextEnrichmentMiddleware`).
- `scripts/BuildTestFormat.cs`: runs every CI check locally, with a pass/fail summary.
- A Playwright browser test on the shared AppHost (`AppTemplate.AspireTests/EndToEnd`).
- A dev container (`.devcontainer/`).
- Docs: a patterns page and an FAQ.
- Derived from [dotnet-angular-aspire-template](https://github.com/andregabrielmelo/dotnet-angular-aspire-template) at commit 84209d9, keeping the features most projects use. The removed features (background jobs, outbox and inbox, auditing, caching, file storage, ETags, API versioning, third-party sign-in, the custom password reset endpoint, business metrics and the end-to-end tests) remain in that repository.

[Unreleased]: https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/compare/v2.0.1...HEAD
[2.0.1]: https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/compare/v2.0.0...v2.0.1
[2.0.0]: https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/compare/e7d6364...v2.0.0
[1.2.1]: https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/tree/e7d6364
