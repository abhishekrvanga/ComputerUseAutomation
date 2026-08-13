using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Results;

namespace ComputerUse.Application.Discovery;

public sealed class DiscoveryRequest
{
    public required string Goal { get; init; }
    public required string StartUrl { get; init; }
    public IReadOnlyDictionary<string, string?> Inputs { get; init; } =
        new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
    public int MaxSteps { get; init; } = 20;
    public TimeSpan Timeout { get; init; } = TimeSpan.FromMinutes(3);
}

public sealed record RecordedDiscoveryStep(
    int StepNumber,
    SurfaceObservation Observation,
    AgentDecision Decision,
    SurfaceAction? Action,
    SurfaceActionResult? Result);

public sealed class DiscoveryResult
{
    public required string RunId { get; init; }
    public required ExecutionOutcome Outcome { get; init; }
    public required string Code { get; init; }
    public required string Message { get; init; }
    public IReadOnlyList<RecordedDiscoveryStep> Steps { get; init; } = [];
    public IReadOnlyDictionary<string, string?> Outputs { get; init; } =
        new Dictionary<string, string?>();
    public SurfaceObservation? FinalObservation { get; init; }
    public string? SuccessCheckpoint { get; init; }
}
