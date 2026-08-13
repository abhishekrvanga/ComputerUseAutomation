using System.Text.Json;
using ComputerUse.Domain.Capabilities;

namespace ComputerUse.Infrastructure.Storage;

public sealed class JsonCapabilityStore
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    public async Task<CapabilityArtifact> LoadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(path);
        return await JsonSerializer.DeserializeAsync<CapabilityArtifact>(stream, Options, cancellationToken)
            ?? throw new InvalidOperationException($"Capability artifact '{path}' could not be deserialized.");
    }

    public async Task SaveAsync(
        string path,
        CapabilityArtifact capability,
        CancellationToken cancellationToken = default)
    {
        var directory = Path.GetDirectoryName(path);
        if (!string.IsNullOrWhiteSpace(directory)) Directory.CreateDirectory(directory);
        await using var stream = File.Create(path);
        await JsonSerializer.SerializeAsync(stream, capability, Options, cancellationToken);
    }
}
