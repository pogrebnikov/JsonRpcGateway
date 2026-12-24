# OrderService

A small JSON-RPC 2.0 service built with ASP.NET Core on .NET 11. It stores orders in memory; data is lost when the process restarts.

## Run

```bash
dotnet restore
dotnet run --project src/OrderService
```

The service listens on the URL printed by ASP.NET Core. Send JSON-RPC requests to `POST /` with `Content-Type: application/json`.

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

### `RpcHistory.Get`

Returns the requests captured by the history middleware. A request is captured when it is a `POST` request and contains the `history` header. For a batch request, `methods` contains each method name in the batch; for a single request, it contains one method name.

Example request:

```json
{
  "jsonrpc": "2.0",
  "method": "RpcHistory.Get",
  "id": 4
}
```

Example result:

```json
[
  { "index": 1, "methods": ["Order.Create", "Order.List"] },
  { "index": 2, "methods": ["Order.List"] }
]
```

### `RpcHistory.Clear`

Deletes all captured history entries and resets the next history index to `1`. Returns the number of deleted entries.

```json
{
  "jsonrpc": "2.0",
  "method": "RpcHistory.Clear",
  "id": 5
}
```

To add a request to history, include the `history` header in the HTTP POST request, for example `-H "history: true"`. Requests without this header, and non-POST requests, are not tracked.
