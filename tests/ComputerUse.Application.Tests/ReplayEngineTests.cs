using ComputerUse.Application.Replay;
using ComputerUse.Application.Safety;
using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Capabilities;
using ComputerUse.Domain.Results;
using Xunit;

namespace ComputerUse.Application.Tests;

public sealed class ReplayEngineTests
{
    [Fact]
    public async Task ExecuteAsync_ReturnsSuccess_AndCapturesOutput()
    {
        var surface = new FakeSurface();
        var engine = new ReplayEngine(surface);
        var capability = CreateCapability();

        var result = await engine.ExecuteAsync(
            capability,
            new Dictionary<string, string?> { ["memberId"] = "10001" });

        Assert.Equal(ExecutionOutcome.Success, result.Outcome);
        Assert.Equal("$4,385.72", result.Outputs["currentBalance"]);
        Assert.NotNull(result.RunId);
    }


    [Fact]
    public async Task ExecuteAsync_TextCheckpoint_AllowsWhitespaceDifferences()
    {
        var surface = new FakeSurface("Account Type\nSavings");
        var capability = WithPolicy(
            CreateCapability(),
            CreateCapability().Policy,
            CreateCapability().Steps,
            new CheckpointDefinition("textContains", "Account Type Savings"));

        var engine = new ReplayEngine(surface);
        var result = await engine.ExecuteAsync(
            capability,
            new Dictionary<string, string?> { ["memberId"] = "10001" });

        Assert.Equal(ExecutionOutcome.Success, result.Outcome);
    }


    [Fact]
    public async Task ExecuteAsync_ReturnsBusinessOutcome_WhenConfiguredOutcomeTextAppears()
    {
        var capability = WithPolicy(
            CreateCapability(),
            CreateCapability().Policy,
            [
                new AutomationStep
                {
                    Id = "search-member",
                    Action = "click",
                    Targets = [new TargetStrategy("role", "Search")]
                }
            ],
            new CheckpointDefinition("textContains", "loaded successfully"));

        capability = WithOutcomes(
            capability,
            businessOutcomes: [new OutcomeDefinition("MEMBER_NOT_FOUND", "No member was found for Member ID", "The requested member does not exist.")]);

        var engine = new ReplayEngine(new FakeSurface("No member was found for Member ID 99999."));
        var result = await engine.ExecuteAsync(
            capability,
            new Dictionary<string, string?> { ["memberId"] = "99999" });

        Assert.Equal(ExecutionOutcome.BusinessOutcome, result.Outcome);
        Assert.Equal("MEMBER_NOT_FOUND", result.Code);
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsEscalation_WithResumeState_WhenConfiguredEscalationTextAppears()
    {
        var capability = WithPolicy(
            CreateCapability(),
            CreateCapability().Policy,
            [
                new AutomationStep
                {
                    Id = "open-accounts",
                    Action = "click",
                    Targets = [new TargetStrategy("role", "Accounts")]
                },
                new AutomationStep
                {
                    Id = "open-savings",
                    Action = "click",
                    Targets = [new TargetStrategy("row", "View", "Savings")]
                }
            ],
            new CheckpointDefinition("textContains", "loaded successfully"));

        capability = WithOutcomes(
            capability,
            escalationConditions: [new OutcomeDefinition("HUMAN_VERIFICATION_REQUIRED", "This confirmation represents a human attestation", "Human verification is required.")]);

        var engine = new ReplayEngine(new FakeSurface("This confirmation represents a human attestation and should not be performed automatically."));
        var result = await engine.ExecuteAsync(
            capability,
            new Dictionary<string, string?> { ["memberId"] = "50001" });

        Assert.Equal(ExecutionOutcome.Escalated, result.Outcome);
        Assert.Equal("HUMAN_VERIFICATION_REQUIRED", result.Code);
        Assert.NotNull(result.ResumeState);
        Assert.Equal(1, result.ResumeState!.NextStepIndex);
    }

    [Fact]
    public async Task ExecuteAsync_ReturnsHardFailure_WhenRequiredInputMissing()
    {
        var engine = new ReplayEngine(new FakeSurface());
        var result = await engine.ExecuteAsync(CreateCapability(), new Dictionary<string, string?>());

        Assert.Equal(ExecutionOutcome.HardFailure, result.Outcome);
        Assert.Equal("INVALID_INPUT", result.Code);
    }

    [Fact]
    public async Task ExecuteAsync_BlocksNavigationOutsideAllowedHost()
    {
        var capability = WithPolicy(
            CreateCapability(),
            new CapabilityPolicy
            {
                AllowedHosts = ["localhost"],
                AllowedActions = ["navigate"]
            },
            [
                new AutomationStep
                {
                    Id = "navigate",
                    Action = "navigate",
                    ValueExpression = "https://example.com"
                }
            ],
            new CheckpointDefinition("textContains", "loaded successfully"));

        var engine = new ReplayEngine(new FakeSurface(), new CapabilityPolicyEvaluator());
        var result = await engine.ExecuteAsync(
            capability,
            new Dictionary<string, string?> { ["memberId"] = "10001" });

        Assert.Equal(ExecutionOutcome.HardFailure, result.Outcome);
        Assert.Equal("HOST_NOT_ALLOWED", result.Code);
    }

    private static CapabilityArtifact CreateCapability() => new()
    {
        Id = "test",
        Name = "Test",
        Version = "1.0",
        SurfaceType = "browser",
        Inputs = [new CapabilityInput("memberId", "string", true)],
        Outputs = [new CapabilityOutput("currentBalance", "string")],
        Steps =
        [
            new AutomationStep
            {
                Id = "read-balance",
                Action = "read",
                OutputName = "currentBalance",
                Targets = [new TargetStrategy("auto", "Current Balance")]
            }
        ],
        SuccessCheckpoint = new CheckpointDefinition("textContains", "loaded successfully")
    };

    private static CapabilityArtifact WithPolicy(
        CapabilityArtifact source,
        CapabilityPolicy policy,
        IReadOnlyList<AutomationStep> steps,
        CheckpointDefinition checkpoint) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Version = source.Version,
        SurfaceType = source.SurfaceType,
        Inputs = source.Inputs,
        Outputs = source.Outputs,
        Steps = steps,
        Policy = policy,
        SuccessCheckpoint = checkpoint
    };


    private static CapabilityArtifact WithOutcomes(
        CapabilityArtifact source,
        IReadOnlyList<OutcomeDefinition>? businessOutcomes = null,
        IReadOnlyList<OutcomeDefinition>? hardFailures = null,
        IReadOnlyList<OutcomeDefinition>? escalationConditions = null) => new()
    {
        Id = source.Id,
        Name = source.Name,
        Version = source.Version,
        SurfaceType = source.SurfaceType,
        Inputs = source.Inputs,
        Outputs = source.Outputs,
        Steps = source.Steps,
        BusinessOutcomes = businessOutcomes ?? source.BusinessOutcomes,
        HardFailures = hardFailures ?? source.HardFailures,
        EscalationConditions = escalationConditions ?? source.EscalationConditions,
        Policy = source.Policy,
        SuccessCheckpoint = source.SuccessCheckpoint
    };

    private sealed class FakeSurface : IComputerSurface
    {
        private readonly string _accessibilityTree;

        public FakeSurface(string accessibilityTree = "loaded successfully")
        {
            _accessibilityTree = accessibilityTree;
        }

        public Task<SurfaceObservation> ObserveAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new SurfaceObservation("test://page", "Test", _accessibilityTree));

        public Task<SurfaceActionResult> ExecuteAsync(SurfaceAction action, CancellationToken cancellationToken = default) =>
            Task.FromResult(new SurfaceActionResult(true, Value: "$4,385.72"));

        public Task<SurfaceSnapshot> CaptureSnapshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new SurfaceSnapshot("image/png", []));
    }
}
