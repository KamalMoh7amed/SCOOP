# Events Platform

One platform for many events. `backend/` is ASP.NET Core 8 (EF Core, SQLite, JWT). `frontend/` is React + Vite + TypeScript (Cairo font, Material Symbols icons).

## Run
Backend: `cd backend/src/Scope.Api && Admin__Email=you@x.com Admin__Password=Strong123 dotnet run --urls http://localhost:5000`
Frontend: `cd frontend && npm i && npm run dev` (proxies /api to :5000)

## Config (env or appsettings)
- `Jwt:Key` (set a long random secret in production), `Admin:Email`/`Admin:Password` (first admin seed)
- `Smtp:Host/Port/User/Password/From` for acceptance emails (without it, emails are only logged)
- `App:FrontendUrl`, `Cors:Origins`, `ConnectionStrings:Default`

## Tests
`cd backend && dotnet test` and `cd frontend && npm test`. Load test: `node loadtest/load.mjs http://localhost:5000 500`.
