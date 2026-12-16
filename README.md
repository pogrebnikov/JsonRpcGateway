# JsonRpcGateway

JsonRpcGateway is an ASP.NET Core Minimal API project targeting **.NET 11**. The repository is intended to become an HTTP gateway that routes JSON-RPC requests to downstream services.

> **Current implementation status:** The checked-in application is currently a minimal host. `Program.cs` maps a catch-all `GET` endpoint (`/{*slug}`) that responds with the plain text `test`. It does not currently implement JSON-RPC parsing, method routing, downstream forwarding, batch handling, notifications, or health checks. The `Gateway` settings in `appsettings.json` are not currently read by the application.

This README distinguishes the current behavior from the intended direction so that the documentation does not imply that planned functionality is already available.

## Repository layout

```text
JsonRpcGateway/
├── README.md
└── src/
    ├── JsonRpcGateway.slnx
    └── JsonRpcGateway/
        ├── JsonRpcGateway.csproj
        ├── Program.cs
        └── appsettings.json
```

Build output and IDE-generated files are omitted from this overview.

## Technology

| Area | Current project setting |
|---|---|
| Language | C# |
| Web framework | ASP.NET Core Minimal API |
| Target framework | `net11.0` |
| Configuration file | `appsettings.json` |
| HTTP server | Kestrel |

Use a .NET SDK that supports the `net11.0` target framework.

## Prerequisites

- .NET 11 SDK.
- A terminal in the repository root.

## Build and run

From the repository root:

```bash
dotnet restore src/JsonRpcGateway.slnx
dotnet build src/JsonRpcGateway.slnx
dotnet run --project src/JsonRpcGateway/JsonRpcGateway.csproj
```

The supplied Kestrel configuration specifies an HTTP/1 endpoint on port `5000`, bound to all network interfaces:

```text
http://+:5000
```

For local development, you can override the listening URL:

```bash
ASPNETCORE_URLS=http://localhost:5000 dotnet run --project src/JsonRpcGateway/JsonRpcGateway.csproj
```

### Current endpoint

The current application maps:

```http
GET /{*slug}
```

It responds with:

```text
test
```

For example, after starting the application:

```bash
curl http://localhost:5000/anything
```

This is only a placeholder endpoint. There is no `/rpc` endpoint yet, and a successful HTTP response does not indicate that JSON-RPC functionality is available.

## Configuration

The current `appsettings.json` contains a `Gateway` section with a list of downstream destinations and the method names associated with each destination. It also contains logging, allowed-hosts, and Kestrel settings.

The destination configuration currently has this shape:

```json
{
  "Gateway": {
    "Destinations": [
      {
        "Url": "http://localhost:5001",
        "Methods": [
          "Order.Create",
          "Order.List"
        ]
      },
      {
        "Url": "http://localhost:5002",
        "Methods": [
          "Payment.Create",
          "Payment.List"
        ]
      }
    ]
  }
}
```

The example above is illustrative and shortened; the repository configuration also includes destinations for city/street/house and account methods.

**Important:** `Program.cs` does not currently bind or consume the `Gateway` section. Editing these values has no effect on request handling until configuration binding and routing are implemented.

### Configuration observations

- The committed `appsettings.json` currently contains a trailing comma after the `Destinations` array. Standard JSON does not allow trailing commas; remove it before using strict JSON tooling or validating the file.
- The configured destination URLs use plain HTTP and localhost ports `5001`–`5004`. Use environment-appropriate endpoints and HTTPS where required before deploying.
- Do not store credentials or secrets in `appsettings.json` or source control.

## Intended behavior

The repository configuration suggests the intended design: route each JSON-RPC method to a downstream HTTP service according to server-side configuration.

A possible implementation plan is:

1. Define and validate strongly typed gateway options.
2. Add a JSON-RPC 2.0 request/response model and protocol validation.
3. Resolve the incoming `method` against the configured destination method lists.
4. Forward requests to the matching downstream service using `IHttpClientFactory`.
5. Implement JSON-RPC error handling and notification semantics.
6. Add batch request support, if required, including response correlation by request ID.
7. Add health endpoints, structured logging, and automated tests.

These are proposed development steps, not existing features.

## Testing

There are currently no test projects in the supplied repository snapshot. To build the solution:

```bash
dotnet build src/JsonRpcGateway.slnx
```

When tests are added, run them with:

```bash
dotnet test src/JsonRpcGateway.slnx
```

Recommended test coverage for the planned gateway includes:

- Known and unknown method routing.
- Invalid JSON and invalid JSON-RPC request objects.
- Downstream connection failures and timeouts.
- Notification requests (requests without an `id`).
- Batch splitting and response ID correlation, if batch support is implemented.
- Configuration validation, including duplicate method mappings and invalid destination URLs.

## Security considerations for the planned gateway

- Destination URLs must come only from trusted server-side configuration; never let callers choose arbitrary URLs.
- Validate destination URLs and allow only the schemes required by the deployment (normally HTTPS outside local development).
- Define an explicit policy for authentication and HTTP header forwarding.
- Avoid logging credentials, authorization headers, or sensitive RPC parameters.
- Apply request-size and timeout limits.
- Do not automatically retry non-idempotent methods unless the retry semantics are explicitly designed.

## References

- [JSON-RPC 2.0 Specification](https://www.jsonrpc.org/specification)
- [ASP.NET Core configuration](https://learn.microsoft.com/aspnet/core/fundamentals/configuration)
- [HttpClientFactory in .NET](https://learn.microsoft.com/dotnet/core/extensions/httpclient-factory)

## Run with Docker Compose

The repository includes Dockerfiles for both applications and a Compose file at the repository root.

Build the images and start both containers:

```bash
docker compose up --build
```

The gateway is published on `http://localhost:5000`. The OrderService is available to the gateway on the internal Compose network at `http://localhost:5001`.

To stop the containers:

```bash
docker compose down
```

The Compose configuration overrides the first gateway destination (`Order.Create` and `Order.List`) to use the `order-service` container. Other configured destinations are unchanged and will require corresponding services if those methods are used.
