---
title: "ADR 021: Results as C# union types"
weight: 210
---

# ADR 021: Results as C# union types

## Status
Accepted. Decided on 2026-12-18. Replaces Ardalis.Result. Amends [ADR 009]({{< relref "architecture-decisions/adr-009-problem-details-error-contract" >}}): a use case's error is a `detail`, never `errors` by field. Also amends [ADR 017]({{< relref "architecture-decisions/adr-017-hybrid-cache" >}}): it changes how a cached result round-trips.

## Context
Handlers and Identity's adapter returned [Ardalis.Result](https://github.com/ardalis/Result)'s `Result` and `Result<T>`. It worked, with three costs:
- **A failure was a status plus loose strings,** such as `Result.NotFound()` or `Result.Invalid(new ValidationError { … })`. An error had no identity that a test or an endpoint could match, so tests asserted `ResultStatus.NotFound`.
- **Nothing made a caller look at the failure.** `result.Value` could be read on a failed result.
- **The library brought its own vocabulary:** nine statuses (`Error` and `CriticalError` are both 500), plus `ValidationError` with identifiers, severities and codes.

C# 15 (.NET 11) has union types. `union Result<T>(T, Error)` is a struct that holds exactly one of its cases, converts implicitly from each, and is matched exhaustively by `switch`.

Alternatives considered:
- **Keep Ardalis.Result.** It keeps the three costs.
- **ErrorOr, FluentResults or OneOf.** Each is another dependency, where the language now has the construct.
- **Exceptions for every failure.** Aggregates throw for their rules ([ADR 022]({{< relref "architecture-decisions/adr-022-aggregates-throw-domain-exceptions" >}})). The outcomes handlers expect (not signed in, not found, forbidden) work better as values.

## Decision
**Results are C# unions from the `Redakas.Results` package ([ADR 020]({{< relref "architecture-decisions/adr-020-a-small-shared-kernel-package" >}})). Every error is a named value with a message and a type.**
- **The types:**
  - `Result<T>` is the union of a value and an `Error`, for a use case that returns a value.
  - `Result` is the union of `Success` and an `Error`, for one that doesn't. `Result.Success` is its one success value.
  - Both have `IsSuccess` and `Error`. `Result<T>.GetValue()` returns the typed value, because a union's own `Value` is an `object`. So code that goes on after a success reads `if (!created.IsSuccess) return created.Error;`.
  - All three members throw for an empty `default` result, so no empty result can pass for either a success or a failure.
- **`Error`** is a sealed record with a `Description`, one sentence written for people, and an `ErrorType`. `Result`'s factories make one of each type: `Result.Invalid(description)`, `Result.NotFound(…)`, and so on. It has no code and no request field. Two errors are equal when their description and type are equal.
- **`ErrorType`** maps to a status:

  | ErrorType | Status |
  |---|---|
  | `Invalid` | 400 |
  | `Unauthorized` | 401 |
  | `Forbidden` | 403 |
  | `NotFound` | 404 |
  | `Conflict` | 409 |
  | `PreconditionFailed` | 412 |
  | `Unavailable` | 503 |
  | `Unexpected` | 500 |

  The descriptions of `Unavailable` and `Unexpected` never reach the client.
- **Errors are ready-made values in UseCases,** in `<Aggregate>Errors` classes: `Users/UserErrors`, `Authentication/AccountErrors` and `Authentication/AuthenticationErrors`.
  - A handler returns one as is: `return UserErrors.NotFound;`.
  - An error that needs data is a method: `AccountErrors.PasswordRejected(descriptions)`.
- **Web's `ResultExtensions` is still the only place results become HTTP responses.**
  - `ToOkResult`, `ToCreatedResult`, `ToNoContentResult` and `ToAcceptedResult` switch over the union.
  - `ToProblem(Error)` maps the type to the status and the description to the `detail`.
  - An endpoint that answers one error its own way switches on the result itself, ending with `Error error => error.ToProblem()`.
- **Errors name no field.** A refusal from a use case or from Identity is a 400 with a `detail`. Only request validation answers with `errors` by field.
- **The frontend tells two 400s apart by whether `errors` is there, never by the text.** The reset-password page shows its invalid-link state for a 400 without `errors`, because request validation answers every password rule first. The profile page shows a 400 without `errors` from change-password as a wrong current password.
- **Caching:** `Result<T>` carries `[JsonUnion]` with a structural classifier, so System.Text.Json tells a value from an `Error` by its shape, and HybridCache round-trips it with no serializer of our own. `CachingBehavior` never caches a result that holds an `Error` (`IUnion { Value: Error }`).
- **Tests use `tests/Shared/ResultAssertions`.** `ShouldSucceed()` returns the value. `ShouldFail()` and `ShouldFailWith(type or error)` return the `Error`.

## Consequences
- **Ardalis.Result is gone** from every project.
- **Tests assert the error itself:** `ShouldFailWith(UserErrors.NotFound)`.
- **The 400 contract changes for errors from use cases.** A wrong confirmation or reset code, a wrong current password, a refused password and an incomplete phone number used to be `errors.<field>`. They are now a `detail`.
- **Several messages become one.** Identity's broken password rules are joined into one description, and a phone number missing both parts is one error.
- **An `ErrorType` with no status is a build error.** `ToProblem` switches on the type with no discard arm, and `AppTemplate.Web.csproj` makes CS8509 (a switch that misses a case) an error. `backend/.editorconfig` turns CS8524 off for `ResultExtensions.cs` alone, because CS8524 only concerns unnamed enum values, which only a cast can make. `ResultExtensionsToProblem` checks every status.
- **Unions are new.** They need the .NET 11 SDK and C# 15. Tools that don't know unions yet see a struct with an `object Value`.
