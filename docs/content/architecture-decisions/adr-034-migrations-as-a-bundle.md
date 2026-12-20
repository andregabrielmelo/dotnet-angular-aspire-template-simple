---
title: "ADR 034: Migrations run as an EF Core bundle the API waits for"
weight: 340
---

# ADR 034: Migrations run as an EF Core bundle the API waits for

## Status
Accepted for publishing; run mode waits for Aspire 17.1. Decided on 2026-12-20, after a project built on this template (Cartly) adopted it.

## Context
The API applies EF Core migrations itself on startup in Development. In a deployment that means a bad migration stops the API from starting, two instances race to migrate, and the API needs permission to change the schema. The Compose deployment ([ADR 033]({{< relref "architecture-decisions/adr-033-compose-deployment" >}})) needs migrations as a step of their own that finishes before the new API starts.

Aspire's `AddEFMigrations()` (`Aspire.Hosting.EntityFrameworkCore`) runs EF Core's own tools: `dotnet ef database update` locally, and a [migration bundle](https://learn.microsoft.com/ef/core/managing-schemas/migrations/applying#bundles) in a container when publishing, the form EF Core's docs recommend for deployments.

Alternatives considered:
- **A worker project of our own** that runs `MigrateAsync` and exits. A project to keep, an image to build, and a second registration of the context.
- **A bundle run from CI.** CI would need to reach the production database.
- **A SQL script** (`dotnet ef migrations script --idempotent`) applied by hand. A manual step in every release.

## Decision
**The AppHost adds the migrations to the API project with `AddEFMigrations()`, in publish mode.**
- `api.AddEFMigrations("migrations").WithMigrationsProject(...)` points at `AppTemplate.Infrastructure`, which holds the migrations; the API is the startup project.
- `PublishAsMigrationBundle(publishContainer: true, baseImage: "mcr.microsoft.com/dotnet/aspnet:11.0")` publishes the bundle as the `migrations` image (the default base image falls back to .NET 10's runtime), pushed and tagged like the others; `PublishAsDockerComposeService` sets `restart: "no"`.
- `api.WaitForCompletion(migrations)` becomes `depends_on: condition: service_completed_successfully`, so the API never starts on an old schema.
- `ApplicationDatabaseContextFactory` (Infrastructure) builds the context for EF's tools without running the API's `Program.cs`, which needs settings publishing doesn't have.
- **Run mode has no `migrations` resource yet:** up to Aspire 17.0.2, an API that waits for it starts without its reference-derived environment and fails ([microsoft/aspire#18860](https://github.com/microsoft/aspire/issues/18860), fixed by [#20198](https://github.com/microsoft/aspire/pull/20198), planned for 17.1). Locally the API migrates on startup, as it does in Development, or with `Database:ApplyMigrationsOnStartup`. Move the resource out of the publish branch once a release has the fix.

## Consequences
- No migrations project, and a migrations image that holds only the bundle.
- The model is described twice: `AddApplicationDatabase` for the app, the factory for the tools. A change to one (a convention, a provider option) has to be made in both; `MigrationDrift` catches a model they disagree on.
- Run mode and publish mode work differently, so a problem in the bundle shows only when publishing.
- The SQL isn't reviewed as a script before it runs; review the migration's code and its generated `Up`. Every migration must suit the release still running (add before you remove).
- `Aspire.Hosting.EntityFrameworkCore` is a preview package.
