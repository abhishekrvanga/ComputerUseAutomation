using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Results;

namespace ComputerUse.Application.Evidence;

public interface IExecutionEvidenceSink
{
    Task RunStartedAsync(RunStartedEvidence evidence, CancellationToken cancellationToken = default);
    Task StepCompletedAsync(StepEvidence evidence, CancellationToken cancellationToken = default);
    Task InterventionAsync(InterventionEvidence evidence, CancellationToken cancellationToken = default);
    Task RunCompletedAsync(RunCompletedEvidence evidence, CancellationToken cancellationToken = default);
    Task SnapshotAsync(string runId, string label, SurfaceSnapshot snapshot, CancellationToken cancellationToken = default);
}

public sealed record RunStartedEvidence(
    string RunId,
    string CapabilityId,
    string CapabilityVersion,
    DateTimeOffset StartedAtUtc,
    IReadOnlyList<string> InputNames);

public sealed record StepEvidence(
    string RunId,
    string StepId,
    string Action,
    string Target,
    DateTimeOffset StartedAtUtc,
    long DurationMs,
    bool Success,
    bool Optional,
    string? Message,
    string? OutputName);

public sealed record InterventionEvidence(
    string RunId,
    string Code,
    string Message,
    string Status,
    DateTimeOffset AtUtc);

public sealed record RunCompletedEvidence(
    string RunId,
    ExecutionOutcome Outcome,
    string? Code,
    string? Message,
    DateTimeOffset CompletedAtUtc,
    IReadOnlyList<string> OutputNames);

public sealed class NullExecutionEvidenceSink : IExecutionEvidenceSink
{
    public static readonly NullExecutionEvidenceSink Instance = new();

    private NullExecutionEvidenceSink() { }

    public Task RunStartedAsync(RunStartedEvidence evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task StepCompletedAsync(StepEvidence evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task InterventionAsync(InterventionEvidence evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RunCompletedAsync(RunCompletedEvidence evidence, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SnapshotAsync(string runId, string label, SurfaceSnapshot snapshot, CancellationToken cancellationToken = default) => Task.CompletedTask;
}
