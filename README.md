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

## Tests

```bash
cd backend && dotnet test
cd frontend && npx ng test --watch=false
```

## Useful API calls

- `GET /api/health`
- `GET /api/public/info`: price, call number, Vodafone Cash number
- `GET /api/slots?from=2027-01-03&to=2027-01-10`: available slots grouped by Cairo date
- `POST /api/bookings`: book a slot (instantly confirmed, returns the manage token)
- `GET /api/bookings/manage/{token}`, `POST …/cancel`, `POST …/reschedule`, `POST …/payment-reference`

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
- [ ] Phase 3: admin portal
- [ ] Phase 4: email + reminders
- [ ] Phase 5: polish and deployment
