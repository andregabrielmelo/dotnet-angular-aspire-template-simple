---
title: "ADR 032: Frontend structure"
weight: 320
---

# ADR 032: Frontend structure

## Status
Accepted. Decided on 2026-12-20, after a project built on this template (Cartly) adopted it.

## Context

The frontend had grown its own layout, one decision at a time:
- **`core/`** was split by topic (`core/auth`, `core/api`), and there was no `shared/` for what features reuse.
- **Features** put their pages, components, services and models side by side (`features/users/users-page.ts`, `users-service.ts`, `features/auth/login-page/`), and the profile page imported the users feature's service. `app.routes.ts` listed every page of every feature.
- **Nothing said** what a component should be named or when to extract one.

Without a standard, each new file needed its own decision, and the answers drifted.

## Decision

Follow the structure of [Ismaestro/angular-example-app](https://github.com/Ismaestro/angular-example-app), a maintained example of a modern standalone Angular app:
- **`core/`** is what the app runs on, by kind: `constants`, `enums`, `interceptors`, `router` (guards and routing helpers), `services` (app-wide singletons), `types` (the generated API types and the problem details reader), and `providers` and `tokens` when there are any.
- **`shared/`** is what any feature can reuse, by kind: `components` (the layouts and header, the data table, the field errors, the reveal toggle), `validators` (`fieldErrorsFrom`), and `directives`, `pipes` and `types` when there are any. Spartan's generated `ui` and the spec helpers in `testing` stay there too.
- **Each feature** has a `{feature}.routes.ts` that `app.routes.ts` loads with `loadChildren`, and `pages`, `components`, `services`, `types`, `testing` and `validators` as it needs them, with a folder per component.
- **A component is named for its feature's entity and what it does** (`resend-confirmation`, and in a feature with an entity such as a project, `project-form-dialog`); a collection page is plural or `-list-page`, one entity's page `-detail-page`, an action's page the action's name.
- **A component is extracted** for an interaction, its own state, or a substantial part of a screen, never only to wrap markup: components that only pass events through add inputs, outputs and specs without adding behavior.

The rules, with the tree, are in `.github/instructions/frontend.instructions.md` (Project structure).

Where the example app differs, AppTemplate keeps its own choice:
- **File names without suffixes** (`auth-service.ts`, `user-list-page.ts`), Angular's current style guide, which the project already followed. The example app uses `.component.ts` and `.service.ts`.
- **`shared/ui`** stays where Spartan's CLI generates into (`components.json`, the `@spartan-ng/helm/*` paths), rather than becoming `shared/components/ui`.
- **No empty folders:** a folder of the structure appears with its first file, so the tree shows what exists.

## Alternatives

- **Keep the folders by topic** (`core/auth`, `core/api`). Fewer moves, but every new piece needed its own folder decision, and "where is the guard?" depended on knowing the topic someone chose.
- **Flat features,** pages and components side by side. Fine for three files; as a feature grows, its routed pages become hard to tell from their parts.
- **One component per piece of the screen,** as before. Smaller files, but components that only pass events through add inputs, outputs and specs without adding behavior.

## Consequences

- A new file has one place: what the app runs on, what features share, or its feature, then the folder for its kind.
- `app.routes.ts` holds only the layouts and one `loadChildren` per feature; a feature's pages, guards and parameters live in its routes file.
- Features never import from each other: a piece two features need moves to `shared/` or `core/`, and an API call belongs to the feature that makes it. The profile page's save moved from `UsersService` to the profile feature's `ProfileService`.
- `npm run lint` checks the structure (`scripts/check-structure.mjs`, beside the theme token check): the allowed folders, where components go and how they're named, imports between features, and empty folders. A rule the check doesn't cover, such as naming for the entity, is the reviewer's.
- The generated API types moved to `core/types/api-types.ts`, so `npm run api:generate`, the ESLint ignore, the CI staleness check and `scripts/BuildTestFormat.cs` follow the new path.
- Older ADRs and guides that name the earlier paths (`core/auth`, `core/api`) describe the code as it was then; the rules file and the frontend guide are current.
