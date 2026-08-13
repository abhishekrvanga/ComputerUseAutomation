namespace ComputerUse.Infrastructure.AI;

public sealed class OpenAiDiscoveryOptions
{
    public string ApiKey { get; init; } = string.Empty;
    public string Model { get; init; } = "gpt-5";
    public Uri Endpoint { get; init; } = new("https://api.openai.com/v1/responses");
}
