# Amna Scheduler

Booking system for **مركز السلام والدعم النفسي** (Salam Center for Psychological Support).
Clients book 1-hour phone sessions online. The coach manages availability and bookings from an admin portal.

| Part | Tech | Folder |
|---|---|---|
| API | ASP.NET Core (.NET 10), EF Core, PostgreSQL | `backend/` |
| Web | Angular 21, built-in i18n (Arabic first, English) | `frontend/` |
| Dev database | PostgreSQL 17 in Docker | `docker-compose.yml` |

## Run locally

Prerequisites: .NET 10 SDK, Node 22.12+, Docker Desktop.

```bash
# 1. Database
docker compose up -d

# 2. API on http://localhost:5080 (applies migrations and seeds dev data on start)
cd backend
dotnet run --project src/AmnaScheduler.Api

# 3. Web on http://localhost:4200 (Arabic). Use `npm run start -- --configuration en` for English.
cd frontend
npm install
npm start
```

Dev admin login (development only, set in `appsettings.Development.json`): `admin@localhost` / `DevOnly!Change123`.

## Accounts

Clients need an account to book: email + password (email must be confirmed) or "Continue with Google".
Until Brevo is connected (Phase 4), emails are **written to the API console**. Copy the
confirmation or reset link from there.

- Roles: `Admin` (the coach) and `Client`. Clients see and change only their own bookings.
  The admin can open any booking.
- Session: httpOnly cookie `amna.auth` (SameSite=Strict, 14 days sliding). The API returns 401/403, never redirects.
- Passwords: at least 8 characters with a digit. Five wrong attempts lock sign-in for 15 minutes.
- Google: set `Google:ClientId` in appsettings. In Google Cloud Console, add every site origin to
  **Authorized JavaScript origins**: `http://localhost:4200`, `http://localhost:4201` and the production domain.
- Email links use `App:LinkBase` (`{lang}` is replaced with `ar` or `en`).
- Admin account: created on startup from `SeedAdmin:Email` / `SeedAdmin:Password` / `SeedAdmin:Name`
  if it doesn't exist. In production, set these as environment variables for the first start, then remove them.

## Admin portal

Sign in with the admin account and open **لوحة التحكم** (`/admin`):

- **Bookings:** week view with today/next-7-days/unpaid totals; mark paid or unpaid, session done or no-show
  (after the start time), cancel or restore, reschedule, and a private note per booking.
- **Availability:** weekly hours (several ranges per day; 00:00 as an end time means midnight), plus
  per-date days off (whole or partial) and extra hours.
- **Clients:** search by name, mobile or email, with session, upcoming and unpaid counts.
- **Settings:** session length and spacing, buffer, price, notice period, booking horizon, cancellation
  cutoff, per-client limit, reminder time, and the call, Vodafone Cash and WhatsApp numbers.

Private notes are encrypted (AES-256-GCM) with `Encryption:NotesKey` (32 random bytes, base64), which is
kept outside the database. The dev key is in `appsettings.Development.json`. **In production, set it as an
environment variable and back it up.** The API refuses to start without it, and notes can't be read without it.

## Tests

```bash
cd backend && dotnet test
cd frontend && npx ng test --watch=false
```

## Useful API calls

- `GET /api/health`
- `GET /api/public/info`: price, call number, Vodafone Cash number
- `GET /api/slots?from=2027-01-03&to=2027-01-10`: available slots grouped by Cairo date
- `POST /api/auth/register`, `/login`, `/logout`, `/google`, `/confirm-email`, `/resend-confirmation`, `/forgot-password`, `/reset-password`
- `GET /api/auth/me`, `PUT /api/auth/me/profile`
- `POST /api/bookings` (signed-in client): book a slot (instantly confirmed)
- `GET /api/bookings/mine`: the signed-in client's bookings
- `GET /api/bookings/manage/{token}`, `POST …/cancel`, `POST …/reschedule`, `POST …/payment-reference` (owner or admin only)
- Admin only: `GET /api/admin/summary`, `GET /api/admin/bookings?from&to`, `POST /api/admin/bookings/{id}/status|payment`, `PUT /api/admin/bookings/{id}/note`, `GET /api/admin/availability`, `PUT /api/admin/availability/weekly`, `POST|DELETE /api/admin/availability/overrides`, `GET|PUT /api/admin/settings`, `GET /api/admin/clients?search`

Backend tests marked `Category=Integration` need the Docker database running. To run only
the unit tests: `dotnet test --filter Category!=Integration`.

## Translations

UI text is written in Arabic in the templates with `i18n="@@id"` (or `$localize` in code).
English text lives in `frontend/src/locale/en.json`. After adding or changing text:

```bash
cd frontend && npm run i18n
```

This extracts the Arabic source, builds `messages.en.xlf` from `en.json`, and fails if
an English text or placeholder (`{$INTERPOLATION}` etc.) is missing.

Production builds output `dist/frontend/browser/ar` and `dist/frontend/browser/en`.
The web server should redirect `/` to `/ar/`.

## How availability works

Slots are not stored. They're computed from:

1. Weekly hours (e.g. Sunday 10:00–14:00)
2. Date overrides: Blocked (whole day or part) and Extra hours
3. Settings: session length, start interval, buffer, minimum notice, booking horizon
4. Existing bookings

The logic is in `backend/src/AmnaScheduler.Api/Scheduling/SlotGenerator.cs` and
is covered by `SlotGeneratorTests`. A unique index on active bookings' start time
makes double booking impossible at the database level.

## Status

- [x] Phase 0: scaffolding, database model, i18n/RTL shell
- [x] Phase 1: availability engine + tests
- [x] Phase 2: public booking flow (book, confirm, pay instructions, reschedule, cancel)
- [x] Accounts: email/password + Google sign-in, roles, booking ownership
- [x] Phase 3: admin portal (bookings, availability, clients, settings, encrypted notes)
- [ ] Phase 4: email + reminders
- [ ] Phase 5: polish and deployment
