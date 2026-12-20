---
title: "ADR 027: Server-side sorting and search"
weight: 270
---

# ADR 027: Server-side sorting and search

## Status
Accepted. Decided on 2026-12-20, after a project built on this template (Cartly) added it to every paged collection.

## Context
`GET /users` paged, but couldn't sort or search. A client that sorted or filtered the page it had would show the wrong order and miss matches on other pages, and a table that only pretends to sort the whole collection is worse than one that can't.

## Decision
- **A collection the API pages also sorts and searches it,** before paging. The parameters follow Vinay Sahni's [pragmatic guide](https://www.vinaysahni.com/best-practices-for-a-pragmatic-restful-api):
  - `sort=<field>` sorts ascending, `sort=-<field>` descending, by one field from the list the endpoint documents (`GET /users`: `id`, the default, and `name`). An unknown field is a 400 on `sort` that names the accepted ones. Every order ends with the id, so equal values keep a stable order from page to page.
  - `q=<text>` searches for the text anywhere in the fields the endpoint documents (the user's name), ignoring case and accents, at most 100 characters. `%`, `_` and `\` in it match themselves.
- **The use case gets them typed:** an enum of the sortable fields (`UserSortField`), a `SortOrder<TField>` (`UseCases/Sorting`) that the endpoint parses with `SortParameter` (`Web/Extensions`), and the search text. A cached query puts both in its cache key.
- **The query service searches in SQL and sorts in LINQ.** Its `FromSqlRaw` filters with `unaccent(column) ILIKE '%' || unaccent({0}) || '%' ESCAPE '\'` (Postgres's `unaccent` extension, created by a migration), the text escaped by `SearchPatterns.Literal`; ordering (`UserQueryExtensions.ApplyOrdering`), paging, projection and the count go on top in LINQ, so the count is of what matches.
- **A page past the last one is an empty 200,** and a `page` above `PaginationConstants.MaxPage` is a 400 on `page`, since the rows to skip would no longer fit in an `int`.

## Consequences
- Sorting and search work across the whole collection, and the cache keeps one entry per combination.
- `ILIKE '%…%'` reads every row. Fine for the collections a template starts with; a large one would add a trigram index on `unaccent(column)`, which needs an immutable wrapper function.
- One sort field per request. Several (`sort=-name,id`) wait until a client needs them.
