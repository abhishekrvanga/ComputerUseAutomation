namespace ComputerUse.Domain.Capabilities;

public sealed class CapabilityArtifact
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public required string Version { get; init; }
    public required string SurfaceType { get; init; }
    public IReadOnlyList<CapabilityInput> Inputs { get; init; } = [];
    public IReadOnlyList<CapabilityOutput> Outputs { get; init; } = [];
    public IReadOnlyList<AutomationStep> Steps { get; init; } = [];
    public IReadOnlyList<OutcomeDefinition> BusinessOutcomes { get; init; } = [];
    public IReadOnlyList<OutcomeDefinition> HardFailures { get; init; } = [];
    public IReadOnlyList<OutcomeDefinition> EscalationConditions { get; init; } = [];
    public CapabilityPolicy Policy { get; init; } = new();
    public required CheckpointDefinition SuccessCheckpoint { get; init; }
}

public sealed record CapabilityInput(string Name, string Type, bool Required);
public sealed record CapabilityOutput(string Name, string Type);
public sealed record CheckpointDefinition(string Type, string Value);
public sealed record OutcomeDefinition(string Code, string ContainsText, string Message);

public sealed class CapabilityPolicy
{
    public IReadOnlyList<string> AllowedHosts { get; init; } = [];
    public IReadOnlyList<string> AllowedActions { get; init; } = [];
    public IReadOnlyList<string> HumanApprovalActions { get; init; } = [];
}

public sealed class AutomationStep
{
    public required string Id { get; init; }
    public required string Action { get; init; }
    public string? ValueExpression { get; init; }
    public string? OutputName { get; init; }
    public int TimeoutMs { get; init; } = 10000;
    public bool Optional { get; init; }
    public IReadOnlyList<TargetStrategy> Targets { get; init; } = [];
}

public sealed record TargetStrategy(string Type, string Value, string? Context = null);
