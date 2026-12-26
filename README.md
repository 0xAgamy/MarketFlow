# MarketFlow
A modern and scalable e-commerce platform built with ASP.NET Core Web API

## Repository layout

```
MarketFlow/
├── API/
│   ├── src/
│   │   ├── MarketFlow.Domain/          # entities only, zero dependencies
│   │   ├── MarketFlow.Application/     # auth DTOs/interfaces (depends on Domain)
│   │   ├── MarketFlow.Infrastructure/  # EF Core, Identity, auth services, migrations (depends on Application)
│   │   └── MarketFlow.Api/             # AuthController, middleware, Program.cs; Env/ holds all environment config
│   └── test/
│       ├── MarketFlow.UnitTests/
│       ├── MarketFlow.IntegrationTests/
│       └── MarketFlow.ArchitectureTests/
├── Angular/                            # frontend client — scaffolded in a later phase
├── docker-compose.yml                  # SQL Server
└── MarketFlow.slnx
```

Dependencies point inward: `Domain` <- `Application` <- `Infrastructure`/`Api`.
Enforced by `API/test/MarketFlow.ArchitectureTests`.

## Run the backend locally

```bash
cp API/src/MarketFlow.Api/Env/config.example.json API/src/MarketFlow.Api/Env/config.json   # set the sa password + JWT key
cp API/src/MarketFlow.Api/Env/.env.example API/src/MarketFlow.Api/Env/.env                 # MSSQL_SA_PASSWORD must match config.json
docker compose up -d                          # SQL Server
dotnet run --project API/src/MarketFlow.Api   # http://localhost:5227/swagger
```
