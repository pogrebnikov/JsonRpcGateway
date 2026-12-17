using JsonRpcGateway;
using JsonRpcGateway.Handlers;

var builder = WebApplication.CreateBuilder(args);

var startup = new Startup(builder.Environment);
startup.ConfigureServices(builder.Services);

var app = builder.Build();

app.MapGet("/{*slug}", context => context.Response.WriteAsync("It works!"));
app.MapPost("/{*slug}", JsonRpcRequestHandler.HandleAsync);

app.Run();