---
title: "Design principles"
weight: 21
---

# Design principles

The rules are in [`AGENTS.md`](https://github.com/andregabrielmelo/dotnet-angular-aspire-template-simple/blob/main/AGENTS.md) (Design principles). This page explains them with the template's own examples.

| Principle | What it means here | Example |
|---|---|---|
| **KISS** | The simplest design that meets today's need. | The browser signs in with Identity's cookie and its defaults, instead of a token flow with refresh tokens ([ADR 015]({{< relref "architecture-decisions/adr-015-cookie-sessions-aspnetcore-identity" >}})). The template moved off Keycloak and its own refresh tokens to get there. |
| **YAGNI** | Nothing built for a predicted need. | One email sender for every email (`IEmailSender`). Each email is a record, a small template class and its Liquid files, with no provider-hosted templates ([ADR 029]({{< relref "architecture-decisions/adr-029-email-templates-and-fragment-links" >}})). No ETags, outbox or background jobs: the full template has them, ready to copy when a feature needs one. |
| **DRY** | One home per piece of knowledge, not per look-alike line. | Each user error's message lives once, on `UserErrors`. Request validators stay separate per endpoint even when they look alike ([ADR 026]({{< relref "architecture-decisions/adr-026-a-folder-per-endpoint" >}})), because they change for different reasons. |
| **SOLID** | Clean Architecture's boundaries. | Ports (`IEmailSender`, `IIdentityService`) only for external resources. Each is defined by the layer that needs it and implemented by Infrastructure (DIP). No endpoint base classes. |
| **CQS** | Commands change state, queries answer. | Aggregate actions return `void`, never `this` (`User.UpdateName`). A query handler changes nothing. |
| **Fail fast** | Programming errors throw at once. What a user can cause is a result, or a domain exception when an aggregate refuses it. | `EmailAddress.Create` throws for an invalid address, so handlers check user input with `EmailAddress.TryCreate` ([ADR 023]({{< relref "architecture-decisions/adr-023-value-objects-throw" >}})). An aggregate refusing a rule throws a `DomainException`, which the API answers with 409 ([ADR 022]({{< relref "architecture-decisions/adr-022-aggregates-throw-domain-exceptions" >}})). A missing user is `UserErrors.NotFound`. |
| **Invariants where they live** | The domain checks its own rules even when a validator repeats them. | `UserName` refuses more than 100 characters, although the request validator already does. |

## When principles collide

1. **Correctness and security win** over everything else.
2. **Then KISS and YAGNI.**
3. **DRY vs KISS:** removing a duplicate that needs flags or many parameters costs more than the duplicate. Keep look-alike code that encodes different rules apart.
4. **DRY vs YAGNI:** don't build a generic helper for a duplicate you only expect. Write the second copy, and extract when the third arrives, or when the copies must change together.
5. **OCP vs YAGNI:** keep code concrete until a real second case needs the extension point.

Record a deliberate exception where the next reader will look: a comment, an ADR, or the guide it belongs to (for example the [API guide's Exceptions]({{< relref "guides/api-design#exceptions" >}})).

Sources: [SOLID, DRY, KISS, YAGNI: design principles](https://geeksprogramming.com/key-principles-in-software-and-acronyms/#when-principles-collide) and [KISS, DRY, SOLID, YAGNI: a simple guide](https://medium.com/@hlfdev/kiss-dry-solid-yagni-a-simple-guide-to-some-principles-of-software-engineering-and-clean-code-05e60233c79f).
