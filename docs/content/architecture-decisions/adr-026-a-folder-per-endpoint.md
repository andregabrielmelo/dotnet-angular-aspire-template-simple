---
title: "ADR 026: A folder per endpoint, one type per file"
weight: 260
---

# ADR 026: A folder per endpoint, one type per file

## Status
Accepted. Decided on 2026-12-20. Supersedes in part [ADR 003]({{< relref "architecture-decisions/adr-003-fastendpoints-mediator" >}}): its one-file-per-endpoint layout. The rest of ADR 003 stands.

## Context
Each endpoint's request, validator, response and mapper lived in the endpoint's file. That works for a handful of endpoints, but in a project built on this template (Cartly) it led to:
- files with up to nine types;
- requests and validators shared between endpoints;
- base classes that several endpoints inherited.

A change to one endpoint's input could silently change another's, and a type was hard to find from its name.

The use cases already had a folder each, named after the verb: `UseCases/Users/Update/`. The reference projects (ardalis/CleanArchitecture, jasontaylordev/CleanArchitecture) name use case folders the same way.

## Decision
- **`<Feature>/<Verb>/`, the same in UseCases and Web/Endpoints.** `<Feature>` is the plural noun: an aggregate root (`Users`), a child collection with use cases of its own, or a feature without an aggregate (`Authentication`). The folder is the verb only (`Get`, `List`, `Update`, `Delete`), with a second word only when the verb alone is ambiguous (`GetCurrent`, `ChangePassword`).
- **Types keep their full names** (`UpdateUserCommand`, `UpdateUserEndpoint`, `UpdateUserRequest`), so they stay unique in the solution, in logs and in tests. `ConventionTests` checks that a command or query starts with its folder's name.
- **Each endpoint has its own folder,** `Web/Endpoints/<Feature>/<Verb>/`, with the namespace `AppTemplate.Web.Endpoints.<Feature>.<Verb>`. It holds the endpoint and its own request, validator and, when it needs them, response and mapper.
- **Each endpoint has its own request and validator,** never shared, and endpoints don't inherit from each other.
- **Avoid more than one type per file;** name the file after its type. A second type is fine only when it can't be used on its own. This is a guideline, so no test enforces it.
- **Types several endpoints return stay at the feature level,** one per file: `UserRecord`.

## Consequences
- More, smaller files. A type's file and folder follow from its name.
- Endpoints with the same input each declare it, which is a little repetition, but each can change on its own.
- OpenAPI operation ids include the namespace, so they changed with the move. Schema names didn't, and the Angular app uses only those.
