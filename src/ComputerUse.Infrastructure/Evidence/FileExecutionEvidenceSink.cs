using System.Text.Json;
using ComputerUse.Application.Evidence;
using ComputerUse.Application.Surfaces;

namespace ComputerUse.Infrastructure.Evidence;

public sealed class FileExecutionEvidenceSink : IExecutionEvidenceSink, IDisposable
{
    private readonly string _directory;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly JsonSerializerOptions _jsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false
    };

    public FileExecutionEvidenceSink(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(_directory);
    }

    public Task RunStartedAsync(RunStartedEvidence evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "runStarted", evidence, cancellationToken);

    public Task StepCompletedAsync(StepEvidence evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "stepCompleted", evidence, cancellationToken);

    public Task InterventionAsync(InterventionEvidence evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "intervention", evidence, cancellationToken);

    public Task RunCompletedAsync(RunCompletedEvidence evidence, CancellationToken cancellationToken = default) =>
        AppendAsync(evidence.RunId, "runCompleted", evidence, cancellationToken);

    public async Task SnapshotAsync(
        string runId,
        string label,
        SurfaceSnapshot snapshot,
        CancellationToken cancellationToken = default)
    {
        var extension = snapshot.ContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase) ? ".png" : ".bin";
        var fileName = $"run-{runId}-{label}{extension}";
        var path = Path.Combine(_directory, fileName);
        await File.WriteAllBytesAsync(path, snapshot.Content, cancellationToken);

        await AppendAsync(
            runId,
            "snapshot",
            new { runId, label, contentType = snapshot.ContentType, file = fileName, atUtc = DateTimeOffset.UtcNow },
            cancellationToken);
    }

    private async Task AppendAsync(
        string runId,
        string eventType,
        object payload,
        CancellationToken cancellationToken)
    {
        var path = Path.Combine(_directory, $"run-{runId}.jsonl");
        var envelope = JsonSerializer.Serialize(new { eventType, payload }, _jsonOptions);

        await _gate.WaitAsync(cancellationToken);
        try
        {
            await File.AppendAllTextAsync(path, envelope + Environment.NewLine, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();
}
