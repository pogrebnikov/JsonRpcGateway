using JsonRpcGateway;

var builder = WebApplication.CreateBuilder(args);

var startup = new Startup(builder.Environment);
startup.ConfigureServices(builder.Services);

var app = builder.Build();

app.MapGet("/{*slug}", context => context.Response.WriteAsync("It works!"));
app.Run();