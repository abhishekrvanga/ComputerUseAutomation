using ComputerUse.Application.Capabilities;
using ComputerUse.Application.Discovery;
using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Results;
using Xunit;

namespace ComputerUse.Application.Tests;

public sealed class CapabilityCompilerTests
{
    [Fact]
    public void Compile_ParameterizesInvocationValues_AndPreservesOutputContract()
    {
        var request = new DiscoveryRequest
        {
            Goal = "Read the savings balance for member 10001",
            StartUrl = "http://localhost:5000/login",
            Inputs = new Dictionary<string, string?>
            {
                ["baseUrl"] = "http://localhost:5000",
                ["memberId"] = "10001"
            }
        };

        var navigation = new SurfaceAction("navigate", Value: "http://localhost:5000/login");
        var type = new SurfaceAction(
            "type",
            "Member ID",
            "10001",
            [new SurfaceTarget("auto", "Member ID")]);
        var read = new SurfaceAction(
            "read",
            "Current Balance",
            Targets: [new SurfaceTarget("auto", "Current Balance")]);

        var result = new DiscoveryResult
        {
            RunId = "run1",
            Outcome = ExecutionOutcome.Success,
            Code = "DISCOVERY_SUCCESS",
            Message = "ok",
            SuccessCheckpoint = "Account information loaded successfully.",
            Steps =
            [
                new RecordedDiscoveryStep(0, new SurfaceObservation("about:blank", "", ""),
                    new AgentDecision("navigate", "entry", Value: navigation.Value), navigation,
                    new SurfaceActionResult(true)),
                new RecordedDiscoveryStep(1, new SurfaceObservation("/search", "", ""),
                    new AgentDecision("type", "enter member", "Member ID", "10001"), type,
                    new SurfaceActionResult(true)),
                new RecordedDiscoveryStep(2, new SurfaceObservation("/details", "", ""),
                    new AgentDecision("read", "read balance", "Current Balance", OutputName: "currentBalance"), read,
                    new SurfaceActionResult(true, Value: "$4,385.72"))
            ]
        };

        var artifact = new CapabilityCompiler().Compile(request, result, "test", "Test");

        Assert.Equal("{{baseUrl}}/login", artifact.Steps[0].ValueExpression);
        Assert.Equal("{{memberId}}", artifact.Steps[1].ValueExpression);
        Assert.Contains(artifact.Outputs, x => x.Name == "currentBalance");
        Assert.Equal("Account information loaded successfully.", artifact.SuccessCheckpoint.Value);
    }
    [Fact]
    public void Compile_PreservesConfiguredRuntimeOutcomeDefinitions()
    {
        var request = new DiscoveryRequest
        {
            Goal = "Read balance",
            StartUrl = "http://localhost:5000/login",
            Inputs = new Dictionary<string, string?> { ["memberId"] = "10001" }
        };

        var result = new DiscoveryResult
        {
            RunId = "run2",
            Outcome = ExecutionOutcome.Success,
            Code = "DISCOVERY_SUCCESS",
            Message = "ok",
            SuccessCheckpoint = "Account information loaded successfully.",
            Steps = []
        };

        var artifact = new CapabilityCompiler().Compile(
            request, result, "test", "Test",
            businessOutcomes: [new("MEMBER_NOT_FOUND", "No member was found for Member ID", "The requested member does not exist.")]);

        Assert.Single(artifact.BusinessOutcomes);
        Assert.Equal("MEMBER_NOT_FOUND", artifact.BusinessOutcomes[0].Code);
    }

}
