import http from 'k6/http';
import { check } from 'k6';

const BASE_URL = (__ENV.BASE_URL || 'http://localhost:5000').replace(/\/$/, '');
const RPC_URL = `${BASE_URL}/rpc`;
const JSON_HEADERS = {
  headers: {
    'Content-Type': 'application/json',
    Accept: 'application/json',
  },
};

export const options = {
  stages: [
    { duration: '30s', target: 10 },
    { duration: '1m', target: 10 },
    { duration: '30s', target: 0 },
  ],
  thresholds: {
    checks: ['rate>0.99'],
    http_req_failed: ['rate<0.01'],
    http_req_duration: ['p(95)<1000'],
  },
};

function parseSuccessfulResult(response, expectedId, operation) {
  if (response.status !== 200) {
    throw new Error(
      `${operation} failed with HTTP ${response.status}: ${response.body}`,
    );
  }

  let rpcResponse;
  try {
    rpcResponse = response.json();
  } catch (error) {
    throw new Error(`${operation} returned invalid JSON: ${response.body}`);
  }

  if (
    rpcResponse === null ||
    rpcResponse.jsonrpc !== '2.0' ||
    rpcResponse.id !== expectedId ||
    rpcResponse.error !== undefined ||
    rpcResponse.result === undefined ||
    rpcResponse.result === null
  ) {
    throw new Error(
      `${operation} returned an unsuccessful JSON-RPC response: ${response.body}`,
    );
  }

  return rpcResponse.result;
}

function clearOrders(runId) {
  const requestId = `${runId}-clear-orders`;
  const response = http.post(
    RPC_URL,
    JSON.stringify({ jsonrpc: '2.0', method: 'Order.Clear', id: requestId }),
    { ...JSON_HEADERS, tags: { name: 'Order.Clear (setup)' } },
  );
  const result = parseSuccessfulResult(response, requestId, 'Order.Clear');
  if (!Number.isInteger(result) || result < 0) {
    throw new Error(`Order.Clear returned an invalid removed count: ${result}`);
  }
}

// k6 runs setup once before starting any virtual users.
export function setup() {
  const runId = `k6-${Date.now()}`;
  clearOrders(runId);
  const createdOrderIds = [];

  for (let index = 1; index <= 10; index += 1) {
    const requestId = `${runId}-create-${index}`;
    const response = http.post(
      RPC_URL,
      JSON.stringify({
        jsonrpc: '2.0',
        method: 'Order.Create',
        params: {
          customerName: `${runId} Customer ${index}`,
          items: [
            {
              productName: `Load test product ${index}`,
              quantity: index,
              unitPrice: 19.95,
            },
          ],
        },
        id: requestId,
      }),
      {
        ...JSON_HEADERS,
        tags: { name: 'Order.Create (setup)' },
      },
    );

    const order = parseSuccessfulResult(response, requestId, `Order.Create #${index}`);
    if (typeof order.id !== 'string' || order.id.length === 0) {
      throw new Error(`Order.Create #${index} did not return an order ID.`);
    }

    createdOrderIds.push(order.id);
  }

  return { createdOrderIds };
}

export default function (setupData) {
  const requestId = `order-list-${__VU}-${__ITER}`;
  const response = http.post(
    RPC_URL,
    JSON.stringify({
      jsonrpc: '2.0',
      method: 'Order.List',
      id: requestId,
    }),
    {
      ...JSON_HEADERS,
      tags: { name: 'Order.List' },
    },
  );

  let rpcResponse = null;
  try {
    rpcResponse = response.json();
  } catch (error) {
    // The checks below report a failed response without aborting the VU.
  }

  const orders =
    rpcResponse !== null && Array.isArray(rpcResponse.result)
      ? rpcResponse.result
      : [];
  const listedOrderIds = new Set(orders.map((order) => order.id));
  const allSeededOrdersArePresent =
    setupData !== null &&
    Array.isArray(setupData.createdOrderIds) &&
    setupData.createdOrderIds.length === 10 &&
    setupData.createdOrderIds.every((id) => listedOrderIds.has(id));

  check(response, {
    'Order.List returns HTTP 200': (res) => res.status === 200,
    'Order.List returns a valid JSON-RPC response': () =>
      rpcResponse !== null &&
      rpcResponse.jsonrpc === '2.0' &&
      rpcResponse.id === requestId,
    'Order.List returns no JSON-RPC error': () =>
      rpcResponse !== null && rpcResponse.error === undefined,
    'Order.List includes all 10 orders created in setup': () =>
      allSeededOrdersArePresent,
  });
}
