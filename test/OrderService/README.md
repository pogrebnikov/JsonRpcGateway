# OrderService

A small JSON-RPC 2.0 service built with ASP.NET Core on .NET 11. It stores orders in memory; data is lost when the process restarts.

## Run

```bash
dotnet restore
dotnet run --project src/OrderService
```

The service listens on the URL printed by ASP.NET Core. Send JSON-RPC requests to `POST /rpc` with `Content-Type: application/json`.

## Methods

### `Order.Create`

Creates an order.

Request:

```json
{
  "jsonrpc": "2.0",
  "method": "Order.Create",
  "params": {
    "customerName": "Ada Lovelace",
    "items": [
      { "productName": "Keyboard", "quantity": 2, "unitPrice": 49.90 }
    ]
  },
  "id": 1
}
```

Returns the created order, including its generated `id` and `createdAtUtc`.

Validation: customer name is required; at least one item is required; product name is required; quantity must be greater than zero; unit price cannot be negative.

### `Order.List`

Returns all orders, newest first.

```json
{
  "jsonrpc": "2.0",
  "method": "Order.List",
  "id": 2
}
```

### `Order.Clear`

Removes all orders from the in-memory repository. Returns the number of removed orders.

```json
{
  "jsonrpc": "2.0",
  "method": "Order.Clear",
  "id": 3
}
```

## Error handling

Implements the standard JSON-RPC error codes for parse error (`-32700`), invalid request (`-32600`), method not found (`-32601`), invalid params (`-32602`) and internal error (`-32603`). Requests without an `id` are treated as notifications and receive no JSON-RPC response. Batch requests are supported.

## Notes

- The in-memory repository is registered as a singleton and is safe for concurrent access.
- This is a demo/portfolio baseline, not a production-ready order system. It has no authentication, durable storage, idempotency, or observability configuration.
