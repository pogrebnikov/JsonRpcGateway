# PaymentService

A JSON-RPC 2.0 service built with ASP.NET Core on .NET 11. It stores payments in memory; all data is lost when the process restarts.

## Run

```bash
dotnet restore PaymentService/PaymentService.csproj
dotnet run --project PaymentService/PaymentService.csproj
```

The service listens at `http://localhost:5002`. Send JSON-RPC requests to `POST /` with `Content-Type: application/json`.

## Methods

### `Payment.Create`

Creates a payment with `Pending` status.

Request:

```json
{
  "jsonrpc": "2.0",
  "method": "Payment.Create",
  "params": {
    "orderId": "33333333-3333-3333-3333-333333333333",
    "amount": 125.50,
    "currency": "USD"
  },
  "id": 1
}
```

`orderId` must be a non-empty GUID, `amount` must be greater than zero, and `currency` must be a three-letter alphabetic code. Currency is normalized to uppercase. The response includes the generated payment `id`, status and creation timestamp.

### `Payment.List`

Returns all payments, newest first.

```json
{
  "jsonrpc": "2.0",
  "method": "Payment.List",
  "id": 2
}
```

### `Payment.Clear`

Removes all payments from the in-memory repository. Returns the number of removed payments.

```json
{
  "jsonrpc": "2.0",
  "method": "Payment.Clear",
  "id": 3
}
```

## In-memory test data

Two sample payments are seeded at startup:
- USD 149.90, `Completed`
- EUR 75.00, `Pending`

The repository is registered as a singleton and uses a concurrent dictionary.

## JSON-RPC behavior

Supports JSON-RPC 2.0 requests, notifications, and batch requests. Standard error codes are used for parse error (`-32700`), invalid request (`-32600`), method not found (`-32601`), invalid params (`-32602`) and internal error (`-32603`).

## Docker

```bash
docker build -f PaymentService/Dockerfile -t payment-service .
docker run --rm -p 5002:5002 payment-service
```

This is a demo/portfolio baseline, not a production-ready payment processor. It has no real payment-provider integration, durable storage, authentication, idempotency, or reconciliation.
