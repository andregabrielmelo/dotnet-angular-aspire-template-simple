---
title: "Designing the API"
weight: 25
---

# Designing the API

Read this before you add or change an endpoint. An API is a user interface for developers: aim for one a client can guess, with resources and standard HTTP methods. A rule below is a default, not a law. Where a different design serves the client better, use it and record why under [Exceptions](#exceptions). [ADR 025]({{< relref "architecture-decisions/adr-025-pragmatic-resource-oriented-endpoints" >}}) records the decision.

Two references sit behind this page:

- **The [Zalando RESTful API guidelines](https://opensource.zalando.com/restful-api-guidelines/):** the detailed rules. The numbers in brackets below, such as [141], are its rule numbers.
- **Vinay Sahni's [Best practices for a pragmatic RESTful API](https://www.vinaysahni.com/best-practices-for-a-pragmatic-restful-api):** how to weigh those rules in practice, especially for operations that aren't create, read, update or delete.

## Operations that aren't CRUD

Many operations don't map neatly to a method on a resource: complete a task, archive a project, copy it, accept an invitation. Try these designs in order:

1. **A field of the resource, changed with PATCH.** Fits an operation with no parameters of its own that sets something the resource already has. Completing a task is `PATCH /tasks/{id} { "completed": true }`.
2. **A sub-resource that is added with PUT and removed with DELETE.** Fits a state that is on or off and can be reversed, like GitHub's `PUT`/`DELETE /gists/{id}/star`: archiving a project is `PUT /projects/{id}/archival`, and restoring it `DELETE` on the same URL. Both are idempotent: repeating one changes nothing.
3. **Creating something in a related collection with POST.** Fits an operation whose result is a new thing:
   - A copy is a new resource: `POST /projects/{id}/copies`, as GitHub's `POST /repos/{owner}/{repo}/forks`.
   - Accepting an invitation makes a membership: `POST /projects/{id}/members { "invitationToken": "…" }`.
4. **An action route,** such as `POST /invitations/preview`, only when none of the above fits. That happens when the operation:
   - takes its own parameters;
   - has side effects beyond one resource;
   - isn't idempotent;
   - or when the resource's natural URL can't be used (it would contain a secret).

   Add every action route to [Exceptions](#exceptions), with its reason.

Don't invent a noun just to avoid a verb. A `POST /invitation-previews` that creates nothing is harder to understand than an honest `POST /invitations/preview`.

## Rules we follow

### URLs

- **Paths use nouns, never verbs** [141][138]. The method says what happens; the path says to what.
- **Use plural, kebab-case names from the domain** [134][129][142]: `/users`, `/shopping-lists`. Avoid generic names such as `/lists` or `/items` at the top level.
- **A sub-resource is a path segment under its owner** [143], at most 3 levels deep [147]: `/projects/{id}/members/{userId}`.
- **`me` names the caller's own resource:** `/users/me`.
- **Query parameters are snake_case** [130]: `per_page`.
- **Secrets never go in a URL,** whether in the path or the query. URLs reach server and proxy logs, browser history and `Referer` headers. A request that needs a secret sends it in a POST body, even for a read, as Zalando allows when a GET would need a body.

### Methods and status codes

| Method | Use | Success |
|---|---|---|
| `GET` | Read; never changes anything | 200 |
| `POST` | Create in a collection; or, rarely, an action route | 201 with `Location` and the new resource; 200 or 204 for an action |
| `PUT` | Create or replace the whole resource at a URL the client knows; idempotent | 200 with the resource |
| `PATCH` | Change only the fields sent | 200 with the resource |
| `DELETE` | Remove; idempotent | 204 |

- **Writes return the resource they changed,** so the client never needs a second request.

| Status | When |
|---|---|
| 400 | The request is invalid: FastEndpoints' `ErrorResponse` when its validator refuses it, or problem details when the use case does (a value object's rule, Identity's refusal), with the error's description as `detail`; only the validator's carries `errors` by field ([ADR 009]({{< relref "architecture-decisions/adr-009-problem-details-error-contract" >}}), [ADR 021]({{< relref "architecture-decisions/adr-021-results-as-union-types" >}})) |
| 401 | Not signed in |
| 403 | Signed in, and the caller can see the resource, but may not make the change |
| 404 | Doesn't exist, or the caller may not know it exists (prefer 404 to 403 for a resource that isn't the caller's to see) |
| 409 | The resource's state doesn't allow the change (a domain exception, [ADR 022]({{< relref "architecture-decisions/adr-022-aggregates-throw-domain-exceptions" >}})), or a unique value is taken |
| 429 | Rate limited, with `Retry-After` ([ADR 014]({{< relref "architecture-decisions/adr-014-rate-limiting-and-security-headers" >}})) |

### Bodies

- **JSON field names are camelCase,** as ASP.NET Core writes them by default.
- **Money is a decimal amount with its currency,** never a float or a number of cents. Dates are `YYYY-MM-DD`, and instants are ISO 8601 in UTC.
- **Errors are problem details** (RFC 9457), never a body built by hand. The one exception is a request its validator refuses, which gets FastEndpoints' `ErrorResponse`.

### Sorting and searching collections

A collection the API pages also sorts and searches it, so a client never sorts or filters one page as if it were the whole collection ([ADR 027]({{< relref "architecture-decisions/adr-027-server-side-sorting-and-search" >}})). The parameters follow Vinay Sahni's guide:

- **`sort=<field>` sorts ascending, and `sort=-<field>` descending,** by one field from the list the endpoint documents (`GET /users`: `id`, the default, and `name`). A leading `+` isn't used, since it means a space in a query string. Every order ends with the id, so equal values keep a stable order from page to page.
- **`q=<text>` searches,** ignoring case and accents, for the text anywhere in the fields the endpoint documents (the user's name). It's at most 100 characters, and `%`, `_` and `\` in it are matched literally. In Postgres it's `unaccent(column) ILIKE '%' || unaccent({0}) || '%'`, in the query service's `FromSqlRaw`.
- **Both apply before paging,** and the count is the count of what matches. The `Link` header's page links keep them (`HttpContextExtensions.AddPaginationLinks`).
- **Paging is `page`, from 1, and `per_page`, at most 100.** A page past the last one is an empty 200, and a `page` above `PaginationConstants.MaxPage` is a 400 on `page`, since the rows to skip would no longer fit in an `int`.
- **An unknown sort field is a 400 on `sort`,** naming the fields it accepts, and a `q` that's too long is a 400 on `q`. Several sort fields (`sort=-name,id`) aren't accepted until a client needs them.
- **The use case gets them typed:** an enum of the sortable fields (`UserSortField`), a `SortOrder<TField>` (`UseCases/Sorting`) parsed by `SortParameter` (`Web/Extensions`), and the search text. A cached query puts both in its cache key.

## Exceptions

Where the template departs from the guidelines on purpose. Add a row whenever you do.

| Exception | Why |
|---|---|
| `/auth/*` (`login`, `logout`, `register`, `token`, `confirm-email`, …) | Shaped like ASP.NET Core Identity's own endpoints. The Angular app, the rate-limit policy and the emailed links all use them, and renaming them to resources (sessions, accounts, password resets) would change all of those for no gain to a client. |
| `me` instead of Zalando's `self` [143] | `/users/me` is the common name, and the one the Angular app uses. |
