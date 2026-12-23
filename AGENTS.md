# AGENTS.md

Instructions for coding agents working in this repository.

## Project overview

JsonRpcGateway is an ASP.NET Core Minimal API gateway targeting **.NET 11** (`net11.0`). It accepts JSON-RPC 2.0 `POST` requests on any route (`/{*slug}`), routes each `method` to a downstream service configured under `Gateway:Destinations`, supports batch and notification semantics, and forwards incoming HTTP request headers to destinations. `GET /{*slug}` is a placeholder that returns `It works!`.

## Repository layout

- `src/JsonRpcGateway/` — the gateway application. Entry point is `Program.cs`; DI is configured in `Startup.cs`; JSON-RPC handling is in `Handlers/JsonRpcRequestHandler.cs`; options are in `Configuration/`.
- `test/OrderService/` — in-memory demo JSON-RPC service (default port 5001). Also contains the `RpcHistory` middleware/methods used by integration tests.
- `test/PaymentService/` — in-memory demo JSON-RPC service (default port 5002).
- `test/IntegrationTests/` — NUnit end-to-end tests that expect the gateway and both demo services to already be running.
- `test/LoadTests/` — k6 load-test scripts and results (not part of the build).
- `docker-compose.yml` — runs the gateway plus OrderService and PaymentService.
- `README.md` — useful background, but its "current implementation status" section is stale; verify behavior against the code.

## Build

From the repository root:

```bash
dotnet restore src/JsonRpcGateway.slnx
dotnet build src/JsonRpcGateway.slnx
```

Run the gateway:

```bash
dotnet run --project src/JsonRpcGateway/JsonRpcGateway.csproj
```

Run individual demo services:

```bash
dotnet run --project test/OrderService/OrderService/OrderService.csproj
dotnet run --project test/PaymentService/PaymentService/PaymentService.csproj
```

## Tests

The integration tests are not self-contained. They assume:

- gateway at `http://localhost:5000`
- OrderService at `http://localhost:5001`
- PaymentService at `http://localhost:5002`

The full stack can be started with:

```bash
docker compose up --build -d
dotnet test test/IntegrationTests/IntegrationTests.slnx
docker compose down
```

Tests share in-memory service state and may clear repositories themselves. When adding coverage for routing, header forwarding, JSON-RPC errors, batches, or notifications, add NUnit tests under `test/IntegrationTests/IntegrationTests/` following the existing fixtures.

## Implementation notes

- `Program.cs` maps `GET /{*slug}` to a placeholder and all `POST /{*slug}` requests to `JsonRpcRequestHandler.HandleAsync`.
- Destination matching in `Gateway:Destinations` is case-sensitive (`StringComparer.Ordinal`), and the first destination containing the method wins.
- Gateway options are read by `Startup` directly from `appsettings.json` (using its own `ConfigurationBuilder`), so environment-variable/command-line overrides are not currently bound to `GatewayConfiguration`. Edit `appsettings.json` (or `Startup.cs`) when changing destinations for local runs.
- The gateway sends one downstream `POST` per JSON-RPC request (batch items are sent individually). It uses the named `JsonRpcRequestHandler` `HttpClient` with a 30-second timeout.
- Incoming request headers are copied to each destination request. Hop-by-hop/framing headers (including `Host`, `Connection`, `Content-Length`, `Content-Encoding`, `Transfer-Encoding`, `TE`, `Trailer`, `Upgrade`, `Keep-Alive`, and proxy headers) are stripped; headers nominated in the incoming `Connection` header are also stripped. The caller's JSON `Content-Type` is preserved and multi-value headers are kept.
- `Authorization` and `Cookie` are forwarded by design. Do not log request headers or credentials.
- JSON-RPC errors currently map to `-32700` parse error, `-32600` invalid request, `-32601` method not found, and `-32603` internal/destination errors. Notifications (no `id`) must not receive a response (`204 No Content`). Preserve the original JSON type of `id` when constructing errors.
- `appsettings.json` must remain valid JSON (no trailing commas).

## Conventions

- Target framework is `net11.0`; `<ImplicitUsings>enable</ImplicitUsings>` and `<Nullable>enable</Nullable>` are set in all projects.
- Use file-scoped namespaces and records for configuration models (`Configuration/`). Demo services use primary constructors.
- Prefer built-in ASP.NET Core/.NET APIs over adding packages to the gateway.
- Keep changes focused. `bin/` and `obj/` are ignored; do not commit them or add secrets/credentials to configuration.
- After changing gateway behavior, build the gateway solution and, when applicable, verify with the running integration stack.
