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
- `Jwt:Key` (set a long random secret in production), `Admin:Email`/`Admin:Password` (first admin seed)
- `Smtp:Host/Port/User/Password/From` for acceptance emails (without it, emails are only logged)
- `App:FrontendUrl`, `Cors:Origins`, `ConnectionStrings:Default`

## Tests
`cd backend && dotnet test` and `cd frontend && npm test`. Load test: `node loadtest/load.mjs http://localhost:5000 500`.
