---
title: "ADR 022: Aggregates throw domain exceptions"
weight: 220
---

# ADR 022: Aggregates throw domain exceptions

## Status
Accepted. Decided on 2026-12-18. Amends [ADR 009]({{< relref "architecture-decisions/adr-009-problem-details-error-contract" >}}): an aggregate doesn't return a result for a rule it refuses, it throws.

## Context
The template kept `UserErrors` in Core (`Aggregates/UserAggregate/Errors/`), as `Result` values that an aggregate could return. Returning results from aggregates has three costs:
- **The result type runs through the whole domain.** Every method that can refuse returns a result, even though nearly every call succeeds.
- **Every call needs a check and a pass-on.** `var added = list.AddItem(...); if (!added.IsSuccess) return added;` in each handler, the seed data and the tests. A forgotten check drops the refusal without a sound.
- **The domain makes HTTP decisions.** The aggregate picks `Conflict` or `NotFound`, which are statuses that exist for the API.

Alternatives considered:
- **Return results.** It works, but keeps the three costs.
- **Throw, and have each handler catch the exception and return a result.** It needs a `try`/`catch` per call, which is more ceremony than the checks it replaces.

## Decision
**An aggregate refuses a business rule by throwing a `DomainException`, and Web answers it with problem details.**
- **The base comes from `Redakas.SharedKernel`** ([ADR 020]({{< relref "architecture-decisions/adr-020-a-small-shared-kernel-package" >}})). `DomainException` is abstract and means "the domain refused the action". There's one base, not one per status, because the status is Web's decision.
- **Each rule gets its own sealed exception** in its aggregate's `Exceptions/` folder, such as `Aggregates/ShoppingListAggregate/Exceptions/TooManyItemsException`. Its message is written for the user and kept in a `public const string DefaultMessage`.
- **A method that can be refused returns `void`** and throws. A repeat that changes nothing still succeeds without a sound.
- **`Web/Middleware/DomainExceptionMiddleware` answers a `DomainException` with 409.**
  - The exception's message becomes the `detail`, and the answer goes through `ResultExtensions.ToProblem`, so the body looks like every other refusal.
  - An exception that names something not in the aggregate (an item that isn't in the list, say) is a 404: list its type in the middleware.
  - Nothing is logged, because a refusal is an expected outcome.
- **Handlers keep returning results** for what the use case decides: who is calling (401), what they may see (404) and what they may do (403). The ready-made values live in UseCases (`Users/UserErrors`, `Authentication/AccountErrors`). When a handler checks a rule first, its error reuses the exception's `DefaultMessage`.

## Consequences
- **Aggregate methods read as the rule.** Callers just call them, and no result check is left to forget.
- **"Never throw for an expected outcome" has one exception:** a business rule refused inside an aggregate. Anything else a user can cause is still a result, and a programming error is still a guard clause.
- **A refusal costs an exception with its stack trace.** Refusals are rare. A hot loop should check first rather than catch.
- **Code outside a request sees the throw.** The seed data and the tests call the methods directly, and nothing catches the exception for them.
- **The template's `User` has no rule that refuses anything yet,** so `DomainExceptionMiddlewareInvoke` (functional) pins the mapping with an exception it declares itself.
