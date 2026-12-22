# MarketFlow
A modern and scalable e-commerce platform built with ASP.NET Core Web API

## Repository layout

```
MarketFlow/
├── API/
│   ├── src/
│   │   ├── MarketFlow.Domain/          # entities only, zero dependencies
│   │   ├── MarketFlow.Application/     # interfaces + specifications (depends on Domain)
│   │   ├── MarketFlow.Infrastructure/  # EF Core, Redis cart, migrations (depends on Application)
│   │   └── MarketFlow.Api/             # controllers, DTOs, middleware, Program.cs composition root
│   └── test/
│       ├── MarketFlow.UnitTests/
│       ├── MarketFlow.IntegrationTests/
│       └── MarketFlow.ArchitectureTests/
├── Angular/                            # frontend client — scaffolded in a later phase
├── env/config.json                     # local secrets (gitignored, see env/config.example.json)
├── docker-compose.yml                  # SQL Server + Redis
└── MarketFlow.slnx
```

Dependencies point inward: `Domain` <- `Application` <- `Infrastructure`/`Api`.
Enforced by `API/test/MarketFlow.ArchitectureTests`.

## Run the backend locally

```bash
cp env/config.example.json env/config.json   # set the sa password
cp .env.example .env                          # set SA_PASSWORD to the same value
docker compose up -d                          # SQL Server + Redis
dotnet run --project API/src/MarketFlow.Api   # http://localhost:5227/swagger
```
