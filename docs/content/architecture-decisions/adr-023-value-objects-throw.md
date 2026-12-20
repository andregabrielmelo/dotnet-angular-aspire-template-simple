---
title: "ADR 023: Value objects throw, and TryCreate checks user input"
weight: 230
---

# ADR 023: Value objects throw, and TryCreate checks user input

## Status
Accepted. Decided on 2026-12-18. Amends [ADR 005]({{< relref "architecture-decisions/adr-005-vogen-strongly-typed-ids" >}}): it adds how a value object that isn't a Vogen type is built.

## Context
A result tells a user something; an exception tells a developer something. A value object built from an invalid value is usually a bug: seed data, converters and tests know their values are valid. A few invalid values still come from users after request validation. For example, FluentValidation's email rule only looks for an `@`, so `ada@localhost` passes it.

`EmailAddress` had a public constructor that threw, so a handler that built one from user input answered 500 for an address the request validator let through.

Alternatives considered:
- **Return a `Result<T>` from every factory.** Callers that know the value is valid would have to unwrap a result that can only fail through a bug. The domain would also write the API's messages.
- **Only throw, and catch the exception in each handler.** Every handler would repeat the `catch`, and one that forgot it would answer 500.
- **A `TryCreate` that returns a `Result<T>`.** It keeps the reason, but in .NET a name starting with `Try` means a `bool` (`TryParse`).

## Decision
**A value object built from an invalid value throws. Input that a user gave is checked with `TryCreate`.**
- **The private constructor validates,** so each rule is written once and no instance can break it, including instances that EF Core loads.
- **`Create` throws the constructor's `ArgumentException`.** Its message names the broken rule, and never personal data, because exceptions are logged.
- **`TryCreate` returns a `bool`, with the value in an `out` parameter,** on the types that a handler builds from user input. Today that's `EmailAddress`.
- **The handler returns the error,** a ready-made one from UseCases: `if (!EmailAddress.TryCreate(command.Email, out var email)) return AccountErrors.InvalidEmail;`. So commands carry the email as a `string`, and the endpoint passes the request's text as it is.
- **`EmailAddress` is structured:**
  - It has a `LocalPart` and a `Domain`, and `Address` is the whole address.
  - Equality ignores case, but the address keeps the case it was typed in.
  - It serializes as a string. That changes the cached shape of `GetCurrentUserQuery`, so its cache key gains a `v2`.
- **Core doesn't reference `Redakas.Results`;** UseCases does. `LayerDependencyTests.Core_ThrowsInsteadOfReturningResults` keeps it that way.
- **Vogen types don't change.** Their `From` already throws, and endpoints call it after the request validator has checked the value.

## Consequences
- Code that knows a value is valid just builds it, and a wrong assumption fails at once, with a stack trace.
- A handler that calls `Create` on unchecked input answers 500 instead of 400. The functional tests cover the emails.
- A refused input costs an exception inside `TryCreate`. Only what the request validators let through gets that far, so it's rare.
- `TryCreate` says no, not why, so the handler's message covers every rule the request validator leaves to it.
