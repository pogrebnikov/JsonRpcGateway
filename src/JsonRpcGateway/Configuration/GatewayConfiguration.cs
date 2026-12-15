namespace JsonRpcGateway.Configuration;

public record GatewayConfiguration
{
    public required IReadOnlyList<DestinationConfiguration> Destinations { get; init; }
}