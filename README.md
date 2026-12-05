# Garmin Stats

A multi-user training statistics dashboard for Garmin Connect: synced activities with maps and charts, heart-rate zones, fitness (CTL/ATL/TSB), personal records, sleep, weight, activity comparison and a weekly summary.

Every user signs in, connects **their own** Garmin account from **My account**, and their data is stored in PostgreSQL, separated per user. Nothing is written to files.

| Part | Technology |
| --- | --- |
| `frontend/` | Vue 3 + Pinia + Tailwind v4 + ECharts + Leaflet |
| `backend/` | ASP.NET Core (.NET 10, minimal APIs) + EF Core + PostgreSQL + ASP.NET Identity |
| `garmin-auth/` | Internal microservice (Python/FastAPI + `garminconnect`) **used only for the Garmin login** |
| PostgreSQL 17 | Users, settings, encrypted tokens, activities, sleep, weight, gear, records |

> Why a Python microservice? Garmin's login is protected by Cloudflare/WAF and requires mimicking a mobile client's TLS fingerprint, which there is no reliable way to do in .NET. That service does **only** the login (and MFA) and returns the tokens: all later syncing goes straight from .NET to Garmin's API using the token.

---

## Running with Docker

```bash
cp .env.example .env
# fill in the 3 secrets (the commands to generate them are in .env.example itself)
docker compose up -d --build
```

Open <http://localhost:8080>. The **first account** created becomes the administrator; from then on **sign-up is invitation-only** (see below). Go to **My account → Garmin account** and connect.

Only the `web` container is published (on `127.0.0.1`). The database and the Garmin login service live on an internal network with no exposed ports. **For real use, put a TLS reverse proxy in front** (Caddy, Traefik, nginx…): the production session cookie is `Secure` + `__Host-`, so browsers only accept it over HTTPS (or `http://localhost`). Set `PUBLIC_ORIGIN` to the public URL.

## Development

```bash
# 1. Development PostgreSQL (port 55432 so it doesn't clash with others)
docker run -d --name garminstats-pg -p 55432:5432 -e POSTGRES_USER=garmin -e POSTGRES_PASSWORD=<choose-a-password> -e POSTGRES_DB=garminstats postgres:17-alpine

# 2. Garmin login service
cd garmin-auth && python3 -m venv .venv && . .venv/bin/activate && pip install -r requirements.txt
GARMIN_AUTH_SECRET=<secret of at least 32 characters, e.g. $(openssl rand -hex 32)> uvicorn main:app --port 8001

# 3. API (applies migrations on startup). Development secrets are NOT in the repo: they go in user-secrets
cd backend/src/GarminStats.Api
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=55432;Database=garminstats;Username=garmin;Password=<the password from step 1>"
dotnet user-secrets set "Security:EncryptionKeys:dev" "$(openssl rand -base64 32)"
dotnet user-secrets set "GarminAuth:Secret" "<the same value as GARMIN_AUTH_SECRET from step 2>"
dotnet user-secrets set "Maps:CartoKey" "<your CARTO key>"   # optional: enables the Streets/Dark map layers
cd ../.. && dotnet run --project src/GarminStats.Api --urls http://localhost:5080

# 4. Frontend (proxies /api → :5080)
cd frontend && npm install && npm run dev      # http://localhost:9000
```

Backend tests (one throwaway database per test run and a simulated Garmin): `cd backend && dotnet test`. They read the connection string from the `TEST_PG` environment variable (a server connection string without `Database`) or, by default, from the `ConnectionStrings:Default` user-secret.
Frontend: `npm run typecheck` · `npm run build`.

## Map layers

*Terrain* and *Satellite* need no key. *Streets* and *Dark* use CARTO Basemaps, which needs a key: set `CARTO_API_KEY` in `.env` (Docker) or the `Maps:CartoKey` user-secret (development). The API hands it to the signed-in browser at runtime (`GET /api/auth/client-config`), so changing it never requires rebuilding the frontend. It is a public browser key, not a secret: restrict it to your domain in the CARTO dashboard.

## Access: invitations, accounts and sessions

- **Invitation-only sign-up.** The administrator creates invitations in **My account → Users and roles → Invite** (choosing whether the person joins as a user or an administrator) and shares the link. Each invitation is **single-use**, **bound to the given email or username** and **expires after 7 days**; only its hash is stored in the database and the link is shown once. Without a valid invitation, sign-up returns 403.
- **Languages.** The interface is available in Spanish (Castellano), English and Valencian (Valencià). Each person picks theirs in **My account → Profile → Language** (saved to their account; the login page has a selector too and defaults to the browser language). Known API error messages are translated on the client; text that comes straight from Garmin is not translated.
- **Editing username and email.** Each person can change their name, username and email with the pencil icon in their profile. Changing the username or email requires the current password. You can sign in with either the username or the email, and the email can be removed. Emails are never verified or used to send messages.
- **Accounts without an email.** An invitation can be bound to a **username** (3–50 characters: letters, numbers, `.`, `-`, `_`) instead of an email; that person signs in with that username. Password recovery goes through an administrator (see below).
- **Blocking and deleting users.** In the same panel an administrator can **block** a user (their sessions are closed immediately and they cannot sign in, renew a session or sync; they can be unblocked) or **delete** them together with all their data. You cannot block or delete yourself, and at least one active administrator must always remain.
- **Roles.** There are *administrators* and *users*. The first account is an administrator; administrators can invite and, from **My account → Users and roles**, promote or demote others. At least one administrator must always remain (enforced on the server).
- **You don't have to sign in every time.** The session uses two `HttpOnly` + `SameSite=Strict` cookies: a **15-minute** access cookie and a 30-day **refresh token** that is silently renewed when the access cookie expires. The refresh token **rotates** on every use (if an already-used one is replayed, theft is assumed and the whole session is revoked), expires after 30 days of inactivity and at most 90 days after sign-in, is only sent to `/api/auth`, and only its hash is stored in the database. Signing out or changing the password revokes them. No token is reachable from JavaScript.

### Forgotten password
There is no email delivery and no SMTP dependency. An administrator opens **My account → Users and roles**, clicks **Reset link** next to the user, and shares the link by any channel. The link is single-use and expires after 24 hours; using it sets a new password and closes every session of that user. It works for accounts with or without an email.

## How syncing works

- **Sync** (My account, or the button in the sidebar; it shows progress, e.g. "Downloading activities 12 / 50"): downloads what is new — activities, details (samples, laps, zones, route, gear), sleep, weight, gear, records and thresholds. Stored activities that look incomplete (unfinished details, or a summary saved with no duration) are re-read and repaired, and the most recent days of sleep and weight are re-read too.
- **Single refresh**: the ↻ button on an activity's page re-downloads just that activity.
- **External refresh** (API only, currently without a UI): `POST /api/external/sync` with a personal `gs_…` bearer token loads only the activities that are **not yet** in the system (and completes pending details). Tokens are stored as SHA-256 hashes only.

  ```bash
  curl -X POST https://your-domain/api/external/sync -H "Authorization: Bearer gs_xxxxxxxx"
  ```

Syncs are serialized per user (atomic database lock), spaced out with courtesy pauses, and respect Garmin's rate limit (429).

## Security

- **The Garmin password is never stored.** It is used once to sign in and then discarded; only the session tokens are kept.
- Garmin tokens are encrypted with **AES-256-GCM** (key in `GARMIN_TOKEN_ENCRYPTION_KEY`, kept outside the database, with a *key id* for rotation and the user id as authenticated data). A database dump is useless without that key.
- The session-cookie keys (Data Protection) also live in the database, encrypted with the same key: there are no files or readable keys in a dump.
- Passwords use PBKDF2 (Identity), minimum 8 characters, lockout after 5 failed attempts (15 min).
- `HttpOnly`, `SameSite=Strict`, `Secure` cookie with the `__Host-` prefix; CSRF protection (`X-Requested-With` header + `Origin` check); rate limiting per IP/user on login, Garmin connection, sync and external refresh.
- Security headers and a strict CSP (only map tiles are allowed), unprivileged containers, read-only filesystem and `cap_drop: ALL`.
- The Garmin login service requires a shared secret, keeps no state on disk and has no published ports.
- Each user's data is always filtered by their id; pending MFA sessions are bound to the user who started them.
- No secrets live in the repository: development secrets use `dotnet user-secrets`, and tests generate throwaway keys on every run.

### Rotating the encryption key

Add a new key (`Security__EncryptionKeys__k2`), change `Security__ActiveKeyId` to `k2`, and keep `k1` for as long as data is encrypted with it. If you lose every key, users simply have to reconnect their Garmin account.

## Status and known limits

- The real Garmin login (including MFA) has **not been tested with a real account**; syncing and the full flow are covered by tests with a simulated Garmin. If Garmin changes its login flow, update `garmin-auth/requirements.txt` (`garminconnect`) without touching the rest.
- The backend uses Garmin Connect's unofficial API, which can change without notice.
- The interface has been checked with `vue-tsc`, the production build and requests through nginx; there are no automated browser tests.
