using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Results;

namespace ComputerUse.Application.Discovery;

public interface IDiscoveryEvidenceSink
{
    Task RunStartedAsync(DiscoveryRunStarted evidence, CancellationToken cancellationToken = default);
    Task DecisionAsync(DiscoveryDecisionEvidence evidence, CancellationToken cancellationToken = default);
    Task RunCompletedAsync(DiscoveryRunCompleted evidence, CancellationToken cancellationToken = default);
    Task SnapshotAsync(string runId, string label, SurfaceSnapshot snapshot, CancellationToken cancellationToken = default);
}

public sealed record DiscoveryRunStarted(
    string RunId,
    string Goal,
    string StartUrl,
    DateTimeOffset StartedAtUtc,
    IReadOnlyList<string> InputNames);

public sealed record DiscoveryDecisionEvidence(
    string RunId,
    int StepNumber,
    string Location,
    string Action,
    string? Target,
    string Reason,
    bool Executed,
    bool Success,
    string? Message,
    DateTimeOffset AtUtc);

public sealed record DiscoveryRunCompleted(
    string RunId,
    ExecutionOutcome Outcome,
    string Code,
    string Message,
    DateTimeOffset CompletedAtUtc,
    IReadOnlyList<string> OutputNames);

public sealed class NullDiscoveryEvidenceSink : IDiscoveryEvidenceSink
{
    public static readonly NullDiscoveryEvidenceSink Instance = new();
    private NullDiscoveryEvidenceSink() { }

    public Task RunStartedAsync(DiscoveryRunStarted evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task DecisionAsync(DiscoveryDecisionEvidence evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RunCompletedAsync(DiscoveryRunCompleted evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SnapshotAsync(string runId, string label, SurfaceSnapshot snapshot, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
