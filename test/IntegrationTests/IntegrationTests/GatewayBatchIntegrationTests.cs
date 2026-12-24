using System.Net;
using System.Text.Json;
using NUnit.Framework;

namespace IntegrationTests;

[TestFixture]
public sealed class GatewayBatchIntegrationTests
{
    private static readonly Uri GatewayBaseAddress = new("http://localhost:5000/");

    [Test]
    public async Task Post_BatchWithTwoValidRequests_ReturnsBothResponses()
    {
        using var client = CreateClient();
        var orderId = NewId("order");
        var paymentId = NewId("payment");
        var requests = new object[]
        {
            new { jsonrpc = "2.0", method = "Order.List", id = orderId },
            new { jsonrpc = "2.0", method = "Payment.List", id = paymentId }
        };

        using var response = await PostBatchAsync(client, requests);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var document = JsonDocument.Parse(body);
        var responses = GetResponsesById(document.RootElement, orderId, paymentId);
        AssertSuccess(responses[orderId], orderId);
        AssertSuccess(responses[paymentId], paymentId);
    }

    [Test]
    public async Task Post_BatchWithDifferentServices_RoutesRequestsToCorrectServices()
    {
        using var client = CreateClient();
        var orderId = NewId("order");
        var paymentId = NewId("payment");
        var requests = new object[]
        {
            new
            {
                jsonrpc = "2.0",
                method = "Order.Create",
                @params = new
                {
                    customerName = $"Routing test {Guid.NewGuid():N}",
                    items = new[] { new { productName = "Mouse", quantity = 1, unitPrice = 19.99m } }
                },
                id = orderId
            },
            new
            {
                jsonrpc = "2.0",
                method = "Payment.Create",
                @params = new { orderId = Guid.NewGuid(), amount = 19.99m, currency = "USD" },
                id = paymentId
            }
        };

        using var response = await PostBatchAsync(client, requests);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var document = JsonDocument.Parse(body);
        var responses = GetResponsesById(document.RootElement, orderId, paymentId);
        AssertSuccess(responses[orderId], orderId);
        AssertSuccess(responses[paymentId], paymentId);

        // The create methods return different domain models. These properties
        // verify that each request reached its intended downstream service.
        var order = responses[orderId].GetProperty("result");
        var payment = responses[paymentId].GetProperty("result");
        Assert.That(order.GetProperty("customerName").GetString(), Does.StartWith("Routing test "));
        Assert.That(order.TryGetProperty("items", out _), Is.True);
        Assert.That(payment.GetProperty("orderId").GetGuid(), Is.Not.EqualTo(Guid.Empty));
        Assert.That(payment.GetProperty("currency").GetString(), Is.EqualTo("USD"));
    }

    [Test]
    public async Task Post_BatchWithDifferentMethodsOfSameService_ExecutesBothMethods()
    {
        using var client = CreateClient();
        var createId = NewId("create-order");
        var listId = NewId("list-orders");
        var customerName = $"Batch integration test {Guid.NewGuid():N}";
        var requests = new object[]
        {
            new
            {
                jsonrpc = "2.0",
                method = "Order.Create",
                @params = new
                {
                    customerName,
                    items = new[] { new { productName = "Keyboard", quantity = 1, unitPrice = 49.90m } }
                },
                id = createId
            },
            new { jsonrpc = "2.0", method = "Order.List", id = listId }
        };

        using var response = await PostBatchAsync(client, requests);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var document = JsonDocument.Parse(body);
        var responses = GetResponsesById(document.RootElement, createId, listId);
        AssertSuccess(responses[createId], createId);
        AssertSuccess(responses[listId], listId);

        var createdOrder = responses[createId].GetProperty("result");
        Assert.That(createdOrder.GetProperty("customerName").GetString(), Is.EqualTo(customerName));
        Assert.That(createdOrder.GetProperty("items")[0].GetProperty("productName").GetString(),
            Is.EqualTo("Keyboard"));
        Assert.That(responses[listId].GetProperty("result").ValueKind, Is.EqualTo(JsonValueKind.Array));
    }

    [Test]
    public async Task Post_BatchContainingUnknownMethod_ReturnsMethodNotFoundAndOtherRequestSucceeds()
    {
        using var client = CreateClient();
        var validId = NewId("valid");
        var unknownId = NewId("unknown");
        var requests = new object[]
        {
            new { jsonrpc = "2.0", method = "Order.List", id = validId },
            new { jsonrpc = "2.0", method = "Unknown.Method", id = unknownId }
        };

        using var response = await PostBatchAsync(client, requests);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var document = JsonDocument.Parse(body);
        var responses = GetResponsesById(document.RootElement, validId, unknownId);
        AssertSuccess(responses[validId], validId);
        AssertError(responses[unknownId], unknownId, -32601);
    }

    [Test]
    public async Task Post_BatchInSameEndpoint_TracksHistory()
    {
        using var client = CreateClient();

        // Reset the service state so the order count is deterministic.
        await PostSingleAsync(client, new { jsonrpc = "2.0", method = "Order.Clear", id = NewId("clear-orders") });
        await PostSingleAsync(client, new { jsonrpc = "2.0", method = "RpcHistory.Clear", id = NewId("clear-history") });

        var createId = NewId("create-order");
        var listId = NewId("list-order");
        var customerName = $"History integration test {Guid.NewGuid():N}";
        var requests = new object[]
        {
            new
            {
                jsonrpc = "2.0",
                method = "Order.Create",
                @params = new
                {
                    customerName,
                    items = new[] { new { productName = "Keyboard", quantity = 1, unitPrice = 49.90m } }
                },
                id = createId
            },
            new { jsonrpc = "2.0", method = "Order.List", id = listId }
        };

        using var batchRequest = new HttpRequestMessage(HttpMethod.Post, "rpc")
        {
            Content = JsonContent.Create(requests)
        };
        batchRequest.Headers.TryAddWithoutValidation("history", "true");

        using var batchResponse = await client.SendAsync(batchRequest);
        var batchBody = await batchResponse.Content.ReadAsStringAsync();
        Assert.That(batchResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), batchBody);

        using (var batchDocument = JsonDocument.Parse(batchBody))
        {
            var responses = GetResponsesById(batchDocument.RootElement, createId, listId);
            AssertSuccess(responses[createId], createId);
            AssertSuccess(responses[listId], listId);
        }

        using var listResponse = await PostSingleAsync(client,
            new { jsonrpc = "2.0", method = "Order.List", id = NewId("list-orders") });
        var listBody = await listResponse.Content.ReadAsStringAsync();
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), listBody);
        using (var listDocument = JsonDocument.Parse(listBody))
        {
            var orders = listDocument.RootElement.GetProperty("result");
            Assert.That(orders.ValueKind, Is.EqualTo(JsonValueKind.Array), listBody);
            Assert.That(orders.GetArrayLength(), Is.EqualTo(1), listBody);
            Assert.That(orders[0].GetProperty("customerName").GetString(), Is.EqualTo(customerName));
        }

        using var historyResponse = await PostSingleAsync(client,
            new { jsonrpc = "2.0", method = "RpcHistory.Get", id = NewId("get-history") });
        var historyBody = await historyResponse.Content.ReadAsStringAsync();
        Assert.That(historyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), historyBody);
        using var historyDocument = JsonDocument.Parse(historyBody);
        var history = historyDocument.RootElement.GetProperty("result");
        Assert.That(history.ValueKind, Is.EqualTo(JsonValueKind.Array), historyBody);
        Assert.That(history.GetArrayLength(), Is.EqualTo(1), historyBody);
        Assert.That(history[0].GetString(), Is.EqualTo("Order.Create,Order.List"));
    }

    [Test]
    public async Task Post_BatchWithMixedDestinations_SendsOneBatchPerDestination()
    {
        using var client = CreateClient();

        await PostSingleAsync(client, new { jsonrpc = "2.0", method = "Order.Clear", id = NewId("clear-orders") });
        await PostSingleAsync(client, new { jsonrpc = "2.0", method = "RpcHistory.Clear", id = NewId("clear-history") });

        var createId = NewId("create-order");
        var paymentId = NewId("list-payments");
        var listId = NewId("list-orders");
        var requests = new object[]
        {
            new
            {
                jsonrpc = "2.0",
                method = "Order.Create",
                @params = new
                {
                    customerName = $"Mixed destination test {Guid.NewGuid():N}",
                    items = new[] { new { productName = "Mouse", quantity = 1, unitPrice = 19.99m } }
                },
                id = createId
            },
            new { jsonrpc = "2.0", method = "Payment.List", id = paymentId },
            new { jsonrpc = "2.0", method = "Order.List", id = listId }
        };

        using var batchRequest = new HttpRequestMessage(HttpMethod.Post, "rpc")
        {
            Content = JsonContent.Create(requests)
        };
        batchRequest.Headers.TryAddWithoutValidation("history", "true");

        using var batchResponse = await client.SendAsync(batchRequest);
        var batchBody = await batchResponse.Content.ReadAsStringAsync();
        Assert.That(batchResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), batchBody);

        using (var batchDocument = JsonDocument.Parse(batchBody))
        {
            var responses = GetResponsesById(batchDocument.RootElement, createId, paymentId, listId);
            AssertSuccess(responses[createId], createId);
            AssertSuccess(responses[paymentId], paymentId);
            AssertSuccess(responses[listId], listId);
        }

        // OrderService sees both Order methods in a single batch request, while
        // the Payment request is sent separately to its own destination.
        using var historyResponse = await PostSingleAsync(client,
            new { jsonrpc = "2.0", method = "RpcHistory.Get", id = NewId("get-history") });
        var historyBody = await historyResponse.Content.ReadAsStringAsync();
        Assert.That(historyResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), historyBody);
        using var historyDocument = JsonDocument.Parse(historyBody);
        var history = historyDocument.RootElement.GetProperty("result");
        Assert.That(history.ValueKind, Is.EqualTo(JsonValueKind.Array), historyBody);
        Assert.That(history.GetArrayLength(), Is.EqualTo(1), historyBody);
        Assert.That(history[0].GetString(), Is.EqualTo("Order.Create,Order.List"));
    }

    [Test]
    public async Task Post_BatchContainingInvalidRequest_ReturnsInvalidRequestAndOtherRequestSucceeds()
    {
        using var client = CreateClient();
        var validId = NewId("valid");
        var invalidId = NewId("invalid");
        var requests = new object[]
        {
            new { jsonrpc = "2.0", method = "Order.List", id = validId },
            // A JSON-RPC request must contain a string method.
            new { jsonrpc = "2.0", method = 42, id = invalidId }
        };

        using var response = await PostBatchAsync(client, requests);
        var body = await response.Content.ReadAsStringAsync();
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK), body);

        using var document = JsonDocument.Parse(body);
        var responses = GetResponsesById(document.RootElement, validId, invalidId);
        AssertSuccess(responses[validId], validId);
        AssertError(responses[invalidId], invalidId, -32600);
    }

    private static HttpClient CreateClient()
    {
        return new HttpClient { BaseAddress = GatewayBaseAddress };
    }

    private static Task<HttpResponseMessage> PostSingleAsync(HttpClient client, object request)
    {
        return client.PostAsJsonAsync("rpc", request);
    }

    private static Task<HttpResponseMessage> PostBatchAsync(HttpClient client, object[] requests)
    {
        return client.PostAsJsonAsync("rpc", requests);
    }

    private static string NewId(string prefix)
    {
        return $"{prefix}-{Guid.NewGuid():N}";
    }

    private static Dictionary<string, JsonElement> GetResponsesById(JsonElement root, params string[] expectedIds)
    {
        Assert.That(root.ValueKind, Is.EqualTo(JsonValueKind.Array), root.GetRawText());
        var responses = root.EnumerateArray().ToArray();
        Assert.That(responses, Has.Length.EqualTo(expectedIds.Length), root.GetRawText());

        var result = new Dictionary<string, JsonElement>();
        foreach (var item in responses)
        {
            Assert.That(item.GetProperty("jsonrpc").GetString(), Is.EqualTo("2.0"));
            var id = item.GetProperty("id").GetString();
            Assert.That(id, Is.Not.Null);
            Assert.That(result.TryAdd(id!, item), Is.True, $"Duplicate response ID: {id}");
        }

        Assert.That(result.Keys, Is.EquivalentTo(expectedIds));
        return result;
    }

    private static void AssertSuccess(JsonElement response, string expectedId)
    {
        Assert.That(response.GetProperty("id").GetString(), Is.EqualTo(expectedId));
        Assert.That(response.TryGetProperty("error", out _), Is.False, response.GetRawText());
        Assert.That(response.TryGetProperty("result", out _), Is.True, response.GetRawText());
    }

    private static void AssertError(JsonElement response, string expectedId, int expectedCode)
    {
        Assert.That(response.GetProperty("id").GetString(), Is.EqualTo(expectedId));
        Assert.That(response.TryGetProperty("result", out _), Is.False, response.GetRawText());
        Assert.That(response.GetProperty("error").GetProperty("code").GetInt32(),
            Is.EqualTo(expectedCode), response.GetRawText());
    }
}
