using System.Text.Json;
using System.Text.Json.Serialization;
using PaymentService.JsonRpc;
using PaymentService.Payments;

var builder = WebApplication.CreateBuilder(args);
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddSingleton<IPaymentRepository, InMemoryPaymentRepository>();
builder.Services.AddSingleton<PaymentMethods>();
builder.Services.AddSingleton<JsonRpcDispatcher>();

var app = builder.Build();
var dispatcher = app.Services.GetRequiredService<JsonRpcDispatcher>();

app.MapPost("/", async (HttpContext context, CancellationToken ct) =>
{
    try
    {
        using var document = await JsonDocument.ParseAsync(context.Request.Body, cancellationToken: ct);
        var response = await dispatcher.DispatchAsync(document.RootElement, ct);
        return response is null
            ? Results.NoContent()
            : Results.Json(response, statusCode: StatusCodes.Status200OK);
    }
    catch (JsonException)
    {
        return Results.Json(JsonRpcResponse.Fail(null, JsonRpcError.ParseError), statusCode: StatusCodes.Status200OK);
    }
});

app.Run();