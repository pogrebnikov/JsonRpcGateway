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

function postRpc(request, metricName) {
  return http.post(RPC_URL, JSON.stringify(request), {
    ...JSON_HEADERS,
    tags: { name: metricName },
  });
}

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

function findBatchResponse(batch, expectedId) {
  if (!Array.isArray(batch)) {
    return undefined;
  }

  return batch.find((item) => item !== null && item.id === expectedId);
}

function isSuccessfulListResponse(rpcResponse, expectedId) {
  return (
    rpcResponse !== undefined &&
    rpcResponse.jsonrpc === '2.0' &&
    rpcResponse.id === expectedId &&
    rpcResponse.error === undefined &&
    Array.isArray(rpcResponse.result)
  );
}

function clearRepository(method, requestId) {
  const result = parseSuccessfulResult(
    postRpc({ jsonrpc: '2.0', method, id: requestId }, `${method} (setup)`),
    requestId,
    method,
  );
  if (!Number.isInteger(result) || result < 0) {
    throw new Error(`${method} returned an invalid removed count: ${result}`);
  }
}

// k6 completes setup() before starting virtual users. Clear both in-memory
// repositories first, then seed orders so payments can reference their IDs.
export function setup() {
  const runId = `k6-batch-${Date.now()}`;
  clearRepository('Order.Clear', `${runId}-order-clear`);
  clearRepository('Payment.Clear', `${runId}-payment-clear`);
  const createdOrderIds = [];
  const createdPaymentIds = [];

  for (let index = 1; index <= 5; index += 1) {
    const requestId = `${runId}-order-create-${index}`;
    const result = parseSuccessfulResult(
      postRpc(
        {
          jsonrpc: '2.0',
          method: 'Order.Create',
          params: {
            customerName: `${runId} Customer ${index}`,
            items: [
              {
                productName: `Batch load test product ${index}`,
                quantity: index,
                unitPrice: 19.95,
              },
            ],
          },
          id: requestId,
        },
        'Order.Create (setup)',
      ),
      requestId,
      `Order.Create #${index}`,
    );

    if (typeof result.id !== 'string' || result.id.length === 0) {
      throw new Error(`Order.Create #${index} did not return an order ID.`);
    }

    createdOrderIds.push(result.id);
  }

  for (let index = 0; index < 5; index += 1) {
    const requestId = `${runId}-payment-create-${index + 1}`;
    const result = parseSuccessfulResult(
      postRpc(
        {
          jsonrpc: '2.0',
          method: 'Payment.Create',
          params: {
            orderId: createdOrderIds[index],
            amount: 19.95 * (index + 1),
            currency: 'USD',
          },
          id: requestId,
        },
        'Payment.Create (setup)',
      ),
      requestId,
      `Payment.Create #${index + 1}`,
    );

    if (typeof result.id !== 'string' || result.id.length === 0) {
      throw new Error(`Payment.Create #${index + 1} did not return a payment ID.`);
    }

    createdPaymentIds.push(result.id);
  }

  return { createdOrderIds, createdPaymentIds };
}

export default function (setupData) {
  const orderListId = `batch-order-list-${__VU}-${__ITER}`;
  const paymentListId = `batch-payment-list-${__VU}-${__ITER}`;

  // Both methods are sent in one HTTP POST as a JSON-RPC batch request.
  const response = http.post(
    RPC_URL,
    JSON.stringify([
      { jsonrpc: '2.0', method: 'Order.List', id: orderListId },
      { jsonrpc: '2.0', method: 'Payment.List', id: paymentListId },
    ]),
    {
      ...JSON_HEADERS,
      tags: { name: 'Batch: Order.List + Payment.List' },
    },
  );

  let batch = null;
  try {
    batch = response.json();
  } catch (error) {
    // The checks below report an unsuccessful response without aborting the VU.
  }

  const orderResponse = findBatchResponse(batch, orderListId);
  const paymentResponse = findBatchResponse(batch, paymentListId);
  const orders = isSuccessfulListResponse(orderResponse, orderListId)
    ? orderResponse.result
    : [];
  const payments = isSuccessfulListResponse(paymentResponse, paymentListId)
    ? paymentResponse.result
    : [];

  const listedOrderIds = new Set(orders.map((order) => order.id));
  const listedPaymentIds = new Set(payments.map((payment) => payment.id));
  const allSeededOrdersArePresent =
    setupData !== null &&
    Array.isArray(setupData.createdOrderIds) &&
    setupData.createdOrderIds.length === 5 &&
    setupData.createdOrderIds.every((id) => listedOrderIds.has(id));
  const allSeededPaymentsArePresent =
    setupData !== null &&
    Array.isArray(setupData.createdPaymentIds) &&
    setupData.createdPaymentIds.length === 5 &&
    setupData.createdPaymentIds.every((id) => listedPaymentIds.has(id));

  check(response, {
    'Batch request returns HTTP 200': (res) => res.status === 200,
    'Batch response contains exactly two responses': () =>
      Array.isArray(batch) && batch.length === 2,
    'Order.List returns a successful JSON-RPC result': () =>
      isSuccessfulListResponse(orderResponse, orderListId),
    'Payment.List returns a successful JSON-RPC result': () =>
      isSuccessfulListResponse(paymentResponse, paymentListId),
    'Order.List includes all 5 orders created in setup': () =>
      allSeededOrdersArePresent,
    'Payment.List includes all 5 payments created in setup': () =>
      allSeededPaymentsArePresent,
  });
}
