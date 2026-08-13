namespace ComputerUse.Application.Discovery;

public interface IAgentReasoner
{
    Task<AgentDecision> DecideAsync(AgentContext context, CancellationToken cancellationToken = default);
}

public sealed record AgentContext(
    string Goal,
    string Observation,
    int StepNumber,
    IReadOnlyDictionary<string, string?> Inputs,
    IReadOnlyList<DiscoveryHistoryItem> History);

public sealed record DiscoveryHistoryItem(
    int StepNumber,
    string Action,
    string? Target,
    bool Success,
    string? Message);

public sealed record AgentDecision(
    string Action,
    string Reason,
    string? Target = null,
    string? Value = null,
    string? TargetType = null,
    string? TargetContext = null,
    string? OutputName = null,
    bool GoalComplete = false,
    IReadOnlyDictionary<string, string?>? Outputs = null,
    string? SuccessCheckpoint = null);
