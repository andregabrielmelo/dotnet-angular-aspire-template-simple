---
paths:
  - "frontend/**"
---

# Frontend (Angular)

Extends [AGENTS.md](../../AGENTS.md) §10; when they disagree, AGENTS.md wins. The full rules, with every UI pattern, are in [`.github/instructions/frontend.instructions.md`](../../.github/instructions/frontend.instructions.md): read the section for what you're building. Decisions: ADR 015 (cookie sessions), ADR 027 (server-side tables), ADR 030 (Spartan UI), ADR 031 (Signal Forms), ADR 032 (project structure). Worked example: [Adding a feature, step 8](../../docs/content/guides/adding-a-feature.md).

## When this applies
Any change under `frontend/`. Model on `frontend/src/app/features/users/` (a server-paged table) and `features/profile/` (forms).

## Where a file goes
- `core/`: what the app runs on, by kind: `constants/`, `enums/`, `interceptors/`, `router/` (guards), `services/` (`AuthService`, `CurrentUserService`, `ThemeService`), `types/` (generated API types, `api-schema.ts`, `problem.ts`).
- `shared/`: what two features use: `components/`, `validators/`, `testing/`, and `ui/` (Spartan's generated Helm components; change them only to change the whole app).
- `features/<feature>/`: everything else, with `<feature>.routes.ts` and only the folders it needs: `pages/`, `components/`, `services/`, `types/`, `testing/`, `validators/`.
- **Features never import each other,** and `core/`/`shared/` never import a feature. A component two features need moves to `shared/components/`. An API call belongs to the feature that makes it.
- **No empty folders.** `npm run lint` checks all of this (`frontend/scripts/check-structure.mjs`).

## Naming
| Thing | Convention | Example |
|---|---|---|
| Files | kebab-case, named after the class, no `.component`/`.service` suffix | `users-service.ts` holds `UsersService` |
| Components | the feature's entity, singular, plus what it does; one folder each with `.ts`, `.html`, `.css`, `.spec.ts` | `project-form-dialog/`, `ProjectFormDialog`, `app-project-form-dialog` |
| Pages | collection: plural or `-list-page`; one entity: `-detail-page`; an action: its name | `user-list-page`, `profile-page`, `login-page` |
| Routes constant | `<FEATURE>_ROUTES` | `USERS_ROUTES` |
| Enums | an `as const` object with a union type of the same name | `Permission`, `Theme` |
| API types | aliases of the generated schema in `<feature>-model.ts` | `UserRow = ApiSchema<'UserRecord'>` |
| Fields | `private readonly` for injected services, `protected readonly` for what the template reads | `private readonly http = inject(HttpClient);` |

## Steps: a new feature or page
1. **API first:** the backend endpoint exists, `backend/openapi/v1.json` is regenerated, and `npm run api:generate` has updated `frontend/src/app/core/types/api-types.ts` (never edit it by hand).
2. **Types:** alias the schemas in `features/<feature>/types/<feature>-model.ts`.

   `frontend/src/app/features/users/types/users-model.ts`:
   ```ts
   export type UserRow = ApiSchema<'UserRecord'>;
   ```
3. **Service:** `services/<feature>-service.ts`, `@Injectable({ providedIn: 'root' })`, `inject(HttpClient)`, relative URLs from `API_BASE`, methods returning `Observable`s. Only `*-service.ts` files may import `HttpClient` (ESLint).

   `frontend/src/app/features/users/services/users-service.ts`:
   ```ts
   const BASE = `${API_BASE}/users`;
   // ...
   @Injectable({ providedIn: 'root' })
   export class UsersService {
     private readonly http = inject(HttpClient);
   ```
4. **Routes:** `<feature>.routes.ts` with lazy `loadComponent`s, loaded from `app.routes.ts` with `loadChildren` under the guarded `AppLayout` parent (or `AuthLayout` for account pages).
5. **Pages and components:** `ng g c features/<feature>/pages/<name>-page`; standalone, `templateUrl` (never inline `template:`), `inject()` in field initializers, state in `signal()`/`computed()`, native `@if`/`@for`.
6. **Forms:** Signal Forms only: a `signal` model, `form(model, (path) => { ... })` with validators carrying their messages, `[formField]` on each control, `<app-field-errors>` under it, and `submit(form, action)` whose action returns `fieldErrorsFrom(error, { apiField: form.x })` and shows any other failure with `problemMessage(error, '<fallback>')`.

   `frontend/src/app/features/profile/pages/profile-page/profile-page.ts`:
   ```ts
   readonly form = form(this.model, (path) => {
     required(path.name, { message: 'Enter your name.' });
   ```
7. **UI:** build from Spartan's Helm components (`ng g @spartan-ng/cli:ui <name>` to add one), Tailwind with the theme's tokens only (`bg-background`, `text-muted-foreground`, `text-destructive`; no palette colors, hex values or `dark:`), lucide icons through `@ng-icons`. Create and edit in a dialog component; destructive actions confirmed in an alert dialog; success as a toast; errors inline with `role="alert"`.
8. **Specs** next to each file: find elements by role, label and accessible name; overlays (dialogs, menus, toasts) in `document` through `shared/testing`; the feature's builders in `testing/`.

## Rules
- **Sessions:** the HttpOnly cookie only. Never store a credential, add an `Authorization` header, call `POST /auth/token` or turn off XSRF; call `fetchAntiforgeryToken()` after anything that changes who is signed in.
- **Guards are UX,** never security: the API enforces every permission.
- **Errors:** the status decides what the page does; the text comes from the API's `detail`. Never write functions that map statuses to sentences; add the message in the backend's `Result` instead.
- **No secrets or environment URLs** in frontend code; no inline scripts or `eval` (strict CSP, sent by the gateway in production).
- **Type-only imports** are `import type`. ESLint is type-aware (`strictTypeChecked`); disable a rule on one line only, with a reason.
- **Accessibility:** a `<label>` per input, `aria-describedby` to its errors, an `aria-label` and tooltip on icon-only buttons; fix template accessibility findings, don't disable them.
- **Tables** (the full rules: the instructions' Tables part of the UI section, ADR 027):
  - a collection the API pages is sorted, searched and paged by the API, with the state in the URL: bind `page`, `size`, `sort` and `q` as inputs and spread `injectTableQuery(...).tableOptions()` into `injectTable`, as `features/users/pages/user-list-page` does;
  - the identifying column opens the row (a `routerLink`) and can't be hidden; the "…" menu holds the other actions, never "View";
  - selection is the page's, cleared when the query changes; bulk confirmations state the count and the effect;
  - loading, `error`, `emptyMessage` and `noResultsMessage` stay distinct;
  - numbers get `meta: { align: 'end' }`, optional columns `meta: { hideBelow: 'md' }`;
  - `app-data-table` never learns what it shows; register only the sort and filter functions a table uses.
- **Keep the Aspire browser test's labels** ("Email", "Password", "Sign in") stable, or update `backend/tests/AppTemplate.AspireTests/EndToEnd` in the same commit.

## Checklist
From `frontend/`:
- [ ] `npm run format:check` (`npm run format` to fix)
- [ ] `npm run lint` (ESLint, the token check, the structure check)
- [ ] `npm run build`
- [ ] `npm run test`
- [ ] `api-types.ts` regenerated if the API changed.
