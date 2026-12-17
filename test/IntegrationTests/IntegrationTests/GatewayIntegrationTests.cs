using System.Net;
using System.Text.Json;
using NUnit.Framework;

namespace IntegrationTests;

[TestFixture]
public sealed class GatewayIntegrationTests
{
    private static readonly Uri GatewayBaseAddress = new("http://localhost:5000/");

    [Test]
    public async Task Post_CreateOrder_ThenListOrders_ReturnsCreatedOrder()
    {
        using var client = new HttpClient();
        client.BaseAddress = GatewayBaseAddress;

        var customerName = $"Integration Test {Guid.NewGuid():N}";
        var createRequestId = $"create-{Guid.NewGuid():N}";
        var createRequest = new Dictionary<string, object?>
        {
            ["jsonrpc"] = "2.0",
            ["method"] = "Order.Create",
            ["params"] = new
            {
                customerName,
                items = new[]
                {
                    new { productName = "Keyboard", quantity = 2, unitPrice = 49.90m }
                }
            },
            ["id"] = createRequestId
        };

        using var createResponse = await client.PostAsJsonAsync("rpc", createRequest);
        var createResponseBody = await createResponse.Content.ReadAsStringAsync();
        Assert.That(createResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), createResponseBody);

        using var createDocument = JsonDocument.Parse(createResponseBody);
        var createResult = createDocument.RootElement;
        Assert.That(createResult.GetProperty("jsonrpc").GetString(), Is.EqualTo("2.0"));
        Assert.That(createResult.GetProperty("id").GetString(), Is.EqualTo(createRequestId));
        Assert.That(createResult.TryGetProperty("error", out _), Is.False, createResponseBody);

        var createdOrder = createResult.GetProperty("result");
        var createdOrderId = createdOrder.GetProperty("id").GetGuid();
        Assert.That(createdOrder.GetProperty("customerName").GetString(), Is.EqualTo(customerName));
        Assert.That(createdOrder.GetProperty("items")[0].GetProperty("productName").GetString(),
            Is.EqualTo("Keyboard"));
        Assert.That(createdOrder.GetProperty("items")[0].GetProperty("quantity").GetInt32(), Is.EqualTo(2));
        Assert.That(createdOrder.GetProperty("items")[0].GetProperty("unitPrice").GetDecimal(),
            Is.EqualTo(49.90m));

        const string listRequestId = "list-orders";
        using var listResponse = await client.PostAsJsonAsync("rpc", new
        {
            jsonrpc = "2.0",
            method = "Order.List",
            id = listRequestId
        });
        var listResponseBody = await listResponse.Content.ReadAsStringAsync();
        Assert.That(listResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK), listResponseBody);

        using var listDocument = JsonDocument.Parse(listResponseBody);
        var listResult = listDocument.RootElement;
        Assert.That(listResult.GetProperty("jsonrpc").GetString(), Is.EqualTo("2.0"));
        Assert.That(listResult.GetProperty("id").GetString(), Is.EqualTo(listRequestId));
        Assert.That(listResult.TryGetProperty("error", out _), Is.False, listResponseBody);

        var listedOrder = listResult.GetProperty("result")
            .EnumerateArray()
            .Single(order => order.GetProperty("id").GetGuid() == createdOrderId);

        Assert.That(listedOrder.GetProperty("customerName").GetString(), Is.EqualTo(customerName));
    }
}