---
title: "ADR 024: Logging with ILogger and source-generated hot paths"
weight: 240
---

# ADR 024: Logging with ILogger and source-generated hot paths

## Status
Accepted. Decided on 2026-12-18. Replaces the logger adapter (`ILoggerAdapter<T>`, after NimblePros/eShopOnWeb) that every layer logged through.

## Context
Core declared `ILoggerAdapter<T>`, and Infrastructure's `LoggerAdapter<T>` forwarded it to `Microsoft.Extensions.Logging`. The aim was to keep Core and UseCases off that package. In practice:
- **It was a smaller copy of `ILogger<T>`:** a few methods, with no scopes, no event ids and no `IsEnabled`. `UserContextEnrichmentMiddleware`, which needs a scope, used `ILogger<T>` anyway.
- **It allocated on every call.** `params object?[]` builds an array and boxes each value before the adapter runs, even when the level is off.
- **It ruled out source-generated logging.** `[LoggerMessage]` parses the template at compile time and takes typed parameters, so nothing is boxed and no array is built. It needs an `ILogger`.
- **The dependency it avoided is small.** `Microsoft.Extensions.Logging.Abstractions` is the provider-neutral interface the whole .NET stack logs through, and the shared kernel already used it.

## Decision
- **Every layer injects `ILogger<T>`.** `T` is the class that logs.
  - Core and UseCases get `Microsoft.Extensions.Logging.Abstractions` from the framework, which includes it since .NET 11, so no project references the package.
  - Core and UseCases never use a provider or a logger factory. `LayerDependencyTests.CoreAndUseCases_LogOnlyThroughTheAbstractions` forbids Serilog, OpenTelemetry, `LoggerFactory` and `ILoggerFactory` there.
  - Choosing and configuring providers stays Web's job.
  - Startup, before the host exists, logs through `startupLoggerFactory.CreateLogger<Program>()` in `Program.cs`, which is passed to each `Add...Configurations` method.
- **Hot paths use source-generated messages.** A hot path is a log that runs on every request or query: `LoggingBehavior` twice per request, `CachingBehavior` on each cache miss.
  - The messages live in their project's `internal static partial class LogMessages` (`AppTemplate.Web/Logging/LogMessages.cs`).
  - Each message is a `public static partial void` that takes the `ILogger` first, so it also works inside `static` lambdas:

    ```csharp
    [LoggerMessage(EventId = 5003, Level = LogLevel.Debug, Message = "Cache miss for {CacheKey}")]
    public static partial void CacheMiss(ILogger logger, string cacheKey);
    ```

  - A project that can't see Web's class gets its own `LogMessages`. Event ids are unique across the app, with one range per project:

    | Project | Ids |
    |---|---|
    | Core | 2000-2999 |
    | UseCases | 3000-3999 |
    | Infrastructure | 4000-4999 |
    | Web | 5000-5999 |

- **Everything else is a plain call,** such as `_logger.LogInformation("User {UserId} registered", notification.UserId)`. That covers startup lines, event handlers and a failed email. CA1848 and CA1873 stay IDE suggestions. Promote a call to `LogMessages` when it moves onto a hot path.
- **Expensive arguments go inside an `IsEnabled` check.** C# evaluates arguments before the call, so a generated method's own level check comes too late for an expensive argument. Ordinary arguments (strings, ids, numbers, elapsed times) never get the check.
- **The rules that don't change:**
  - Use message templates with PascalCase placeholders, never interpolated strings.
  - Log ids and names only: never tokens, passwords, personal data, requests or DTOs. Nothing redacts them.
  - Open scopes with `ILogger.BeginScope`.

## Consequences
- **There is one logging API instead of two.** Scopes, `IsEnabled` and event ids are available everywhere, and the adapter, its registration and its tests are gone.
- **The hot paths stop allocating on every call,** and their events carry stable ids that the logs and the Aspire dashboard can filter on.
- **Tests read logs with `FakeLogger<T>`** (`Microsoft.Extensions.Diagnostics.Testing`), and pass `NullLogger<T>.Instance` where the logs don't matter.
