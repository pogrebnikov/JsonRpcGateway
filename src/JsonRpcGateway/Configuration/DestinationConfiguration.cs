namespace JsonRpcGateway.Configuration;

public record DestinationConfiguration
{
    public required string Url { get; init; }
    public required IReadOnlyList<string> Methods { get; init; }
}