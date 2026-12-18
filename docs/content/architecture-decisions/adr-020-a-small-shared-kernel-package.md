---
title: "ADR 020: A small shared kernel as a package"
weight: 200
---

# ADR 020: A small shared kernel as a package

## Status
Accepted. Decided on 2026-12-18. Amends [ADR 001]({{< relref "architecture-decisions/adr-001-clean-architecture-layering" >}}): the base types and domain event dispatch come from a package, and there is no `AppTemplate.SharedKernel` project.

## Context
`AppTemplate.SharedKernel` held the types any project with an aggregate needs: `EntityBase` (with its `int`, `TId` and `TId`-plus-`TKey` variants), `ValueObject`, `IAggregateRoot`, `IDomainEvent` (a Mediator `INotification`), `DomainEventBase`, `IHasDomainEvents`, `HasDomainEventsBase`, the `IDomainEventDispatcher` port, Mediator's dispatcher and its handler interface, and the repositories on `Ardalis.Specification`. It also held two persistence exceptions that the repository threw instead of EF Core's.

Every project started from the template got its own copy, and a fix in one copy never reached the others.

Alternatives considered:
- **Keep copying.** It costs nothing today, and the copies drift apart.
- **A package with no dependencies at all,** leaving Mediator's dispatcher to each project. Every project publishes its events through Mediator, so each would repeat the dispatcher and declare `INotification` on every event.
- **A git submodule or a source package.** Shares the code, but without versions a project can pin and update one at a time.

## Decision
**The base types, Mediator's domain event dispatch, the repositories, `DomainException` and `Optional<T>` come from the `Redakas.SharedKernel` package. The results come from `Redakas.Results` ([ADR 021]({{< relref "architecture-decisions/adr-021-results-as-union-types" >}})). The persistence exceptions go, and `AppTemplate.SharedKernel` is removed.**
- **`Redakas.SharedKernel`** ([its repository](https://github.com/andregabrielmelo/Redakas.SharedKernel), namespace `Redakas.SharedKernel`, `net10.0` and `net11.0`):
  - It holds the types listed above.
  - It also holds `DomainException`, the base of the exceptions an aggregate throws ([ADR 022]({{< relref "architecture-decisions/adr-022-aggregates-throw-domain-exceptions" >}})).
  - It also holds `Optional<T>`, for PATCH-like changes (`default` means "not given", and a given `null` removes the field).
  - It depends on `Mediator.Abstractions`, `Ardalis.Specification` and the logging abstractions, which are part of the framework on `net11.0`. `LayerDependencyTests.RedakasSharedKernel_DependsOnlyOnItsDeclaredPackages` fails if it ever references anything else.
- **`Redakas.Results`** ([its repository](https://github.com/andregabrielmelo/Redakas.Results)) has no dependencies, which `LayerDependencyTests.RedakasResults_DependsOnlyOnTheBcl` checks. UseCases references it and Core doesn't ([ADR 023]({{< relref "architecture-decisions/adr-023-value-objects-throw" >}})).
- **Core references `Redakas.SharedKernel`, `Ardalis.Specification` and `Mediator.Abstractions` itself.** The projects above get them through Core, and each imports what it uses through its global usings.
- **The persistence exceptions go.** Nothing caught `UniqueConstraintViolationException`, and `ConcurrencyConflictException` only wrapped EF Core's `DbUpdateConcurrencyException`. The repository no longer translates save failures. A use case that expects one, as registration expects a taken email, catches it in Infrastructure, where EF Core is visible (`IdentityService.CreateUserAsync`).
- **Events work as before.** `IDomainEvent` is an `INotification`, so an event is declared `: DomainEventBase`. The package's `MediatorDomainEventDispatcher`, registered by Infrastructure, publishes it.
- **Updates arrive like any other package update,** and the lock files pin the exact build.

## Consequences
- **A fix to a base type is made once,** in the package's repository, and reaches each project through a version bump.
- **A change to a base type is a release,** not an edit. A breaking change needs a new major version of the package.
- **Every project that uses the kernel gets Mediator and Specification,** because the template uses both.
- **ADR 001 loses a layer.** Core is the innermost project and references nothing in the solution. `ProjectReferenceTests` and `LayerDependencyTests` check four layers.
- **A save failure that no use case expects is a 500,** as any unhandled exception is.
