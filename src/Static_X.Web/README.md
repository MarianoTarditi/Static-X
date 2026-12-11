# Static-X Web

React 19 + TypeScript (strict) + Vite client for Static-X, included in `Static-X.sln`
as a JavaScript project (`Static_X.Web.esproj`). Router: React Router 7. Server
state: TanStack Query 5. Tests: Vitest + Testing Library + jsdom. Styling uses the
design system as-is (see [Visual system](#visual-system)); there is no Tailwind,
component library or CSS-in-JS.

## Local startup

Use Node **22.15+** and npm. Run all commands from `src/Static_X.Web` and install
the locked dependencies with `npm ci`.

The browser must use **HTTPS** so the API's Secure, HttpOnly, SameSite=Strict
cookies work. Export a localhost certificate to the ignored `.certs` directory, for
example `dotnet dev-certs https --export-path .certs/localhost.pfx --password <local-password>`
(trusting it is a separate local decision). Then create `.env.local` manually:

```dotenv
API_PROXY_TARGET=https://localhost:7226
HTTPS_PFX_PATH=.certs/localhost.pfx
HTTPS_PFX_PASSWORD=your-local-certificate-password
ALLOW_UNTRUSTED_LOCAL_API=false
```

Run `npm run dev` and open **https://localhost:5173**. The dev server binds to
localhost and proxies `/api` to the HTTPS API on loopback, preserving Host/Origin
for antiforgery (`changeOrigin: false`). `npm run dev` launches Node with
`--use-system-ca` so already-trusted Windows .NET development certificates work;
otherwise provide a CA through `NODE_EXTRA_CA_CERTS`. `ALLOW_UNTRUSTED_LOCAL_API=true`
disables backend certificate validation for this loopback proxy only. No setting
uses `VITE_*`, so nothing from `.env.local` reaches the bundle. The app never
starts the API.

`STATIC_X_PLAIN_HTTP=true npx vite` serves the UI over plain HTTP **for local
visual checks only** (no certificate needed). Secure cookies make sign-in fail in
that mode; use it with mocked API responses.

### Visual Studio

Select **Static-X - API + Web** (or **Web only** / **API only**) in the Start
dropdown and press F5. The **Static-X Web (HTTPS)** profile in
`.vscode/launch.json` starts Vite with `--use-system-ca`. Automatic npm install
and build are disabled in the `.esproj` (`ShouldRunNpmInstall=false`,
`ShouldRunBuildScript=false`); run `npm ci` and `npm run build` explicitly.
Starting the API also starts its outbox workers, which can send pending email.

## Commands

```text
npm run build       # tsc --noEmit + production bundle
npm run lint        # ESLint (typescript-eslint, react-hooks), no warnings allowed
npm test -- --run   # Vitest, mocked fetch only
```

On Windows PowerShell 5.1, if npm swallows `--run`, use `npm.cmd --% test -- --run`.

## Routes and e-mailed links

| Route | Screen |
| --- | --- |
| `/login` | Sign in. Lands on `/gyms` (platform), `/memberships` (no gym selected), `/students` (GymAdmin/Trainer) or `/app` (Student). |
| `/forgot-password` | Request a reset link (`POST /api/account/forgot-password`). |
| `/reset-password#reset-password=<token>` | Set `PasswordRecovery__FrontendUrl` to this page. The token is read once and removed from the URL. |
| `/activate#activation=<token>` | Set `Activation__FrontendUrl` to this page. New people create a password; signed-in people accept the invitation (`POST /api/account/activation/accept`). |
| `/memberships`, `/account` | Gym selection; account: display name (`/api/account/profile`), verified sign-in email change with a code (`/api/account/login-email/request` and `/confirm`, then sign in again), password change, active sessions with individual close (`/api/account/sessions`), gyms and sign-out. |
| `/students`, `/students/:id?tab=pagos` | Student directory and ficha with payments, coverage and void (GymAdmin/Trainer); bulk app invitations from the selection with a preview (`/api/accounts/invitations/students/bulk[/preview]`, GymAdmin). |
| `/dashboard` | GymAdmin panel: `/api/dashboard`, payment summary, monthly collections, overdue and latest payments. |
| `/payments?vista=cuotas&cuota=vencidas` | Cobros: transactions, collections, tariff, cash closing (`/api/payments/cash/*`) and closing history (GymAdmin); cuota table and payment registration with the enrollment fee and cash discount breakdown (staff). `?desde=&hasta=` opens a report month's collected payments. |
| `/payments/:id/recibo`, `/app/pagos/:id/recibo` | Printable receipt for staff and for the Student who owns the payment (`?imprimir=1` opens the print dialog). |
| `/reportes?reporte=asistencias&meses=3` | Reports (GymAdmin): period selector (`?meses=` or `?desde=&hasta=`), metrics and tabs (`?reporte=`) for collections by method (`/api/payments/collections/report`), class attendance by activity (`/api/classes/attendance/report`, one request per month), roster movements (`/api/students/movements/report`), retention over completed days (`/api/students/retention/report`) and peak hours (`/api/reception/report`), plus the dropout-risk list (`/api/students/dropout-risk/report`) linking to each ficha. |
| `/configuracion?seccion=gimnasio\|planes\|cobros` | Settings (GymAdmin): gym profile and private logo (`/api/gym/settings/profile[/logo]`, the logo is raw image bytes and is only shown through the authorized GET), plan catalog with effective prices keyed to coverage start (`/api/gym/settings/plans`), general tariff, enrollment fee and cash discount (`/api/gym/settings/student-payments`). Check-in rules stay in `/recepcion`. |
| `/setup` | Resumable setup wizard (GymAdmin), full screen: profile and logo, plans and prices, payments, optional Excel student import (preview, then confirm with the same file and `previewToken`) and the final summary. The shared cursor (`/api/gym/settings/setup`) only moves forward. `/setup?paso=alumnos` reopens the import after completion. |
| `/trainers` | Trainer access and Trainer invitations (GymAdmin). |
| `/agenda?semana=&clase=` | Mi agenda (Trainer): assigned classes in seven-day windows (`/api/trainer/me/classes`) and manual attendance from class start (`/api/classes/{id}/attendance`). |
| `/recepcion` | Check-in panel: manual entry, open visits and exits (GymAdmin/Trainer); today's attempts, summary, hourly report and the expiry warning rule (GymAdmin). |
| `/recepcion/modo` | Full-screen reception mode for the tablet: QR pass from a keyboard-wedge reader or name search, decision panel and door charge. |
| `/recepcion/tablets` | Reception tablets: register (credential shown once) and revoke (GymAdmin); offline record review (GymAdmin/Trainer). |
| `/app/pase` | Student single-use QR pass, re-issued every 30 seconds while the page is visible. |
| `/students/:id/rutina` | Routine builder (Trainer): `GET/PUT /api/students/{id}/routine` with `expectedRevision`, unsaved-changes guard, video library panel. |
| `/videos` | Video library: list and play (Trainer, Student with coverage); upload, replace and delete (Trainer, multipart with CSRF). |
| `/app`, `/app/rutina`, `/app/videos`, `/app/pagos` | Student app (mobile-first): profile, coverage, routine, videos and own payments from `/api/student/me/*`. |
| `/gyms`, `/gyms/:id` | Platform gyms (platform administrators): subscriptions, provisioning, price, manual payments, enable/suspend/resume and administrator invitations. An operation with an unknown outcome can only be retried as the same request (same key) until confirmed or definitely rejected; the attempt is kept in memory for the current session only. |

## Integration and security boundaries

- All requests are same-origin relative `/api` calls; server error bodies are never
  read or displayed. Statuses map to safe Spanish copy (`src/lib/http.ts`).
- CSRF tokens come from `GET /api/account/csrf`, live only in memory and are sent
  as `X-CSRF-TOKEN`. Identity transitions (login, membership selection, logout,
  password change) cancel in-flight work, clear the query cache and fetch a fresh
  token (`src/app/session.ts`). Identity responses are validated before use.
- Invitation and reset tokens are read from the URL fragment once, scrubbed from
  the address bar and kept in memory only.
- The theme choice is stored per device in `localStorage` (`static-x-theme`) and
  applied before first paint by a small script in `index.html`.

## Production hosting

Deploy `dist/` behind HTTPS with `/api/*` routed to the API on the same origin.
All non-file paths need a history fallback to `index.html`. Fonts load from Google
Fonts (Inter, Saira Condensed); allow them in the Content Security Policy.

## Structure

```text
src/
  app/                 router, providers, session, route guards, landing rules
  lib/                 http client, formatters (es-AR), theme, page title
  components/ui/       design-system primitives as typed components (sx-* classes)
  components/layout/   AppShell, Sidebar, Topbar, UserMenu, AuthLayout
  features/<feature>/  api.ts (DTOs + TanStack hooks), components/, screens/
  styles/design-system vendored tokens.css + bundle.css (do not edit)
  test/                Vitest suites and the fetch mock
```

## Visual system

`src/styles/design-system/tokens.css` and `bundle.css` are vendored from the design
system and imported globally; do not edit them. Components only apply `sx-*`
classes. Styles that exist only in a screen's design preview live in a CSS Module
next to the screen and use tokens (`var(--…)`) only, never hex values.
`public/brand/static-x-mark.svg` is the provisional mark from the design system.
