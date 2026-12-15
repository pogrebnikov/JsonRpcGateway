using JsonRpcGateway.Configuration;
using JsonRpcGateway.Handlers;

namespace JsonRpcGateway;

public class Startup
{
    private readonly IConfigurationRoot _configuration;

    public Startup(IHostEnvironment env)
    {
        var builder = new ConfigurationBuilder()
            .SetBasePath(env.ContentRootPath)
            .AddJsonFile("appsettings.json", true, true);

        _configuration = builder.Build();
    }

    public void ConfigureServices(IServiceCollection services)
    {
        services.AddOptions();
        services.Configure<GatewayConfiguration>(_configuration.GetSection("Gateway"));
        services.AddHttpClient(nameof(JsonRpcRequestHandler), client => { client.Timeout = TimeSpan.FromSeconds(30); });
    }
}