# Grafana k6 load test

## Order.List

`order-list-load.js` creates 10 orders with `Order.Create` in k6's `setup()` phase. The setup phase completes before k6 starts the virtual users. The test then exercises `Order.List` with a ramp-up to 10 virtual users, holds that load, and ramps down.

The test verifies that each `Order.List` response is a successful JSON-RPC response and contains all 10 orders created during setup.

### Run

Start the gateway and its OrderService dependency from the repository root:

```bash
docker compose up --build -d
```

Run the test:

```bash
k6 run test/LoadTests/order-list-load.js
```

The default gateway URL is `http://localhost:5000`. Override it when needed:

```bash
k6 run -e BASE_URL=http://localhost:5000 test/LoadTests/order-list-load.js
```

### Load profile and thresholds

- Ramp up to 10 virtual users over 30 seconds.
- Hold 10 virtual users for 1 minute.
- Ramp down to 0 virtual users over 30 seconds.
- Require fewer than 1% failed HTTP requests.
- Require the 95th-percentile HTTP request duration to be below 1 second.
- Require more than 99% of checks to pass.

Each test run creates 10 additional orders in the OrderService's in-memory repository. Restart the OrderService container to clear its data between runs:

```bash
docker compose restart order-service
```

## Batch load test

`batch-load.js` creates 5 orders and then 5 payments in k6's `setup()` phase. Each payment references the ID of the corresponding order returned by `Order.Create`. k6 completes this setup phase before starting virtual users.

During the load phase, each iteration sends a single HTTP POST containing a JSON-RPC batch with both `Order.List` and `Payment.List`. The test validates both JSON-RPC responses and verifies that all 5 seeded orders and all 5 seeded payments are present.

Run the batch load test:

```bash
k6 run test/LoadTests/batch-load.js
```

The test uses the same load profile and thresholds as `order-list-load.js`. The default gateway URL is `http://localhost:5000`; override it with `-e BASE_URL=http://localhost:5000` when needed.

Each run adds 5 orders and 5 payments to the in-memory repositories. To clear the test data between runs, restart both services:

```bash
docker compose restart order-service payment-service
```
