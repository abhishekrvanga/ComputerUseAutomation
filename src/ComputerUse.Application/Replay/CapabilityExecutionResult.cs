using ComputerUse.Domain.Results;

namespace ComputerUse.Application.Replay;

public sealed class CapabilityExecutionResult
{
    public required ExecutionOutcome Outcome { get; init; }
    public string? Code { get; init; }
    public string? Message { get; init; }
    public string? FailedStepId { get; init; }
    public string? RunId { get; init; }
    public ReplayResumeState? ResumeState { get; init; }
    public IReadOnlyDictionary<string, string?> Outputs { get; init; } =
        new Dictionary<string, string?>();
}

public sealed record ReplayResumeState(
    string RunId,
    int NextStepIndex,
    IReadOnlyDictionary<string, string?> Outputs);
