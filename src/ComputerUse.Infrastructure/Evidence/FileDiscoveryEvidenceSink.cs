using System.Text.Json;
using ComputerUse.Application.Discovery;
using ComputerUse.Application.Surfaces;

namespace ComputerUse.Infrastructure.Evidence;

public sealed class FileDiscoveryEvidenceSink : IDiscoveryEvidenceSink, IDisposable
{
    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web);

    public FileDiscoveryEvidenceSink(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(_directory);
    }

    public Task RunStartedAsync(DiscoveryRunStarted evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "discoveryRunStarted", evidence, cancellationToken);

    public Task DecisionAsync(DiscoveryDecisionEvidence evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "discoveryDecision", evidence, cancellationToken);

    public Task RunCompletedAsync(DiscoveryRunCompleted evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "discoveryRunCompleted", evidence, cancellationToken);

    public async Task SnapshotAsync(
        string runId,
        string label,
        SurfaceSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        var extension = snapshot.ContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".bin";
        var fileName = $"discovery-{runId}-{label}{extension}";
        await File.WriteAllBytesAsync(Path.Combine(_directory, fileName), snapshot.Content, cancellationToken);
        await AppendAsync(runId, "discoverySnapshot", new { runId, label, file = fileName, atUtc = DateTimeOffset.UtcNow }, cancellationToken);
    }

    private async Task AppendAsync(string runId, string eventType, object payload, CancellationToken cancellationToken)
    {
        var path = Path.Combine(_directory, $"discovery-{runId}.jsonl");
        var line = JsonSerializer.Serialize(new { eventType, payload }, _jsonOptions);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await File.AppendAllTextAsync(path, line + Environment.NewLine, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
