using System.Text.Json;
using System.Text.Json.Serialization;
using OrderService.JsonRpc;
using OrderService.Orders;
using OrderService.RpcHistory;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddSingleton<IOrderRepository, InMemoryOrderRepository>();
builder.Services.AddSingleton<OrderMethods>();
builder.Services.AddSingleton<IRpcHistoryRepository, InMemoryRpcHistoryRepository>();
builder.Services.AddSingleton<RpcHistoryMethods>();
builder.Services.AddSingleton<JsonRpcDispatcher>();

var app = builder.Build();
app.UseMiddleware<RpcHistoryMiddleware>();

var dispatcher = app.Services.GetRequiredService<JsonRpcDispatcher>();
app.MapPost("/", async (HttpContext context, CancellationToken ct) =>
{
    try
    {
        using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
        var response = await dispatcher.DispatchAsync(document.RootElement, ct);
        if (response is null)
            return Results.NoContent();

        return Results.Json(response, statusCode: StatusCodes.Status200OK);
    }
    catch (JsonException)
    {
        return Results.Json(JsonRpcResponse.Fail(null, JsonRpcError.ParseError), statusCode: 200);
    }
});

app.Run();