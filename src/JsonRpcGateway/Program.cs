var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();
app.MapGet("/{*slug}", context => context.Response.WriteAsync("test"));
app.Run();