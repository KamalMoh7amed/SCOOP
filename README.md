# Events Platform

One platform for many events. `backend/` is ASP.NET Core 8 (EF Core, SQLite, JWT). `frontend/` is React + Vite + TypeScript (Cairo font, Material Symbols icons).

## Architecture
The backend follows the same layered (clean) architecture used in Microsoft's reference applications:

```
backend/src/
  Scope.Domain/          Entities (one type per file) and pure domain logic (QuizEngine). No dependencies.
  Scope.Application/     Business rules: services (Auth, Event, Quiz, Registration), DTOs,
                         interfaces (IEmailSender, IFileStorage, repositories), security primitives.
  Scope.Infrastructure/  EF Core (ScopeDb, repositories), SMTP/log email senders, local file storage, seeding.
  Scope.Api/             Thin controllers (HTTP only), middleware, Program.cs composition root.
```

Dependencies point inward only: Api -> Application -> Domain, and Infrastructure implements the
interfaces Application defines. Controllers contain no business logic; they map HTTP requests to
service calls and translate `ServiceResult` back to responses.

## Run
Backend: `cd backend/src/Scope.Api && Admin__Email=you@x.com Admin__Password=Strong123 dotnet run --urls http://localhost:5000`
Frontend: `cd frontend && npm i && npm run dev` (proxies /api to :5000)

## Config (env or appsettings)
- `Jwt:Key` (required, 32+ random characters; the app refuses to start without it. Development uses a dev-only key from appsettings.Development.json), `Admin:Email`/`Admin:Password` (first admin seed)
- `Smtp:Host/Port/User/Password/From` for acceptance emails (without it, emails are only logged)
- `App:FrontendUrl`, `Cors:Origins`, `ConnectionStrings:Default`

## Engineering practices
- Analyzers on and warnings treated as errors (`backend/Directory.Build.props`, `.editorconfig`).
- Typed, validated options (`JwtOptions`, `AppOptions`, `SmtpOptions`); no secrets in code.
- Passwords: PBKDF2-SHA256, 600k iterations, versioned format, old hashes upgraded on login; login lockout and rate limiting.
- Global exception handler (RFC 7807, no internals leaked), `/health` endpoint, security headers.
- Frontend is strictly typed (no `any`); models live in `frontend/src/types.ts`.
- CI: `docs/ci.workflow.yml` builds, lints and tests backend and frontend. Copy it to `.github/workflows/ci.yml` to enable it (a token needs the `workflow` scope to push that path).

## Tests
`cd backend && dotnet test` and `cd frontend && npm test`. Load test: `node loadtest/load.mjs http://localhost:5000 500`.
