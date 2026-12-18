# Changelog

All notable changes to **this template** are documented here (not changes to projects started *from* it). Format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/).

## [Unreleased]

### Added

- Bearer tokens for non-browser clients: `POST /auth/token`, accepted next to the session cookie (ADR 018), after NimblePros/eShopOnWeb's token service.
- `DomainExceptionMiddleware`: a business rule an aggregate refuses is a `DomainException`, answered with 409 (ADR 022).
- `EmailAddress.TryCreate`, and handlers that answer an email the request validator let through but the value object refuses with a 400 (ADR 023).
- Signed-in requests tag their trace with `user.id` and their logs with `UserId` (`UserContextEnrichmentMiddleware`).
- `scripts/BuildTestFormat.cs`: runs every CI check locally, with a pass/fail summary.
- A Playwright browser test on the shared AppHost (`AppTemplate.AspireTests/EndToEnd`).
- A dev container (`.devcontainer/`).
- Docs: a patterns page and an FAQ.
- Derived from [dotnet-angular-aspire-template](https://github.com/andregabrielmelo/dotnet-angular-aspire-template) at commit 84209d9, keeping the features most projects use. The removed features (background jobs, outbox and inbox, auditing, caching, file storage, ETags, API versioning, third-party sign-in, the custom password reset endpoint, business metrics and the end-to-end tests) remain in that repository.

### Changed

- The base types and domain event dispatch come from the `Redakas.SharedKernel` package, and the `AppTemplate.SharedKernel` project and its persistence exceptions are gone (ADR 020).
- Results are C# 15 unions from `Redakas.Results`, replacing Ardalis.Result. Errors are ready-made values in UseCases (`UserErrors`, `AccountErrors`), with no codes and no request fields, so a use case's 400 has a `detail` and no `errors` (ADR 021).
- Every layer logs through `ILogger<T>`, and the per-request logs are source-generated (`Web/Logging/LogMessages`), replacing `ILoggerAdapter<T>` (ADR 024).
- A failed confirmation or reset email is logged, and the request still succeeds.

[Unreleased]: https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/commits/main
