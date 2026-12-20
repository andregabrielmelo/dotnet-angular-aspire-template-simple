---
title: "ADR 025: Pragmatic resource-oriented endpoints"
weight: 250
---

# ADR 025: Pragmatic resource-oriented endpoints

## Status
Accepted. Decided on 2026-12-20, after a project built on this template (Cartly) replaced most of its action routes with resources.

## Context
An endpoint that isn't create, read, update or delete tempts an action route: `POST /items/{id}/check`, `POST /lists/{id}/archive`. A client then has to learn each verb instead of guessing from resources and HTTP methods. The [Zalando RESTful API guidelines](https://opensource.zalando.com/restful-api-guidelines/) require verb-free URLs [141] and resources instead of actions [138]. Vinay Sahni's [pragmatic guide](https://www.vinaysahni.com/best-practices-for-a-pragmatic-restful-api) agrees, but accepts an action route when nothing maps sensibly. Following every rule mechanically would invent nouns that help no one, and turn non-idempotent operations into PUTs.

## Decision
- **API design follows [Designing the API]({{< relref "guides/api-design" >}}).** Prefer resources. For an operation that isn't CRUD, try in order:
  1. a field changed with PATCH;
  2. a sub-resource added with PUT and removed with DELETE;
  3. a new resource in a related collection;
  4. only then an action route, recorded in the guide's exceptions.
- **The `/auth/*` routes stay action-shaped,** on purpose. They follow ASP.NET Core Identity's own endpoints, the Angular app, the rate-limit policy and the emailed links use them, and renaming them to resources (sessions, accounts, password resets) would gain a client nothing. The guide lists them as an exception.
- **A secret never goes in a URL.** An operation keyed by a secret takes it in a POST body, even when it only reads.

## Consequences
- A client uses fewer verbs, and new endpoints have an order of designs to try first.
- The guide's exceptions list is the one place that explains each departure. A new action route without an entry there is a review finding.
