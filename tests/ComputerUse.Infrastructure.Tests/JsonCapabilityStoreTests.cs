using ComputerUse.Domain.Capabilities;
using ComputerUse.Infrastructure.Storage;
using Xunit;

namespace ComputerUse.Infrastructure.Tests;

public sealed class JsonCapabilityStoreTests
{
    [Fact]
    public async Task SaveAsync_AndLoadAsync_RoundTripCapabilityArtifact()
    {
        var path = Path.Combine(Path.GetTempPath(), $"capability-{Guid.NewGuid():N}.json");
        var store = new JsonCapabilityStore();

        try
        {
            var artifact = new CapabilityArtifact
            {
                Id = "test-capability",
                Name = "Test Capability",
                Version = "1.0",
                SurfaceType = "browser",
                Inputs = [new CapabilityInput("memberId", "string", true)],
                Outputs = [new CapabilityOutput("savingsBalance", "string")],
                Steps =
                [
                    new AutomationStep
                    {
                        Id = "read-balance",
                        Action = "read",
                        OutputName = "savingsBalance",
                        Targets = [new TargetStrategy("label", "Current Balance")]
                    }
                ],
                BusinessOutcomes = [new OutcomeDefinition("MEMBER_NOT_FOUND", "No member was found", "The requested member does not exist.")],
                HardFailures = [new OutcomeDefinition("APPLICATION_ERROR", "Account servicing is currently unavailable", "Account servicing is unavailable.")],
                EscalationConditions = [new OutcomeDefinition("HUMAN_VERIFICATION_REQUIRED", "human attestation", "Human verification is required.")],
                Policy = new CapabilityPolicy
                {
                    AllowedHosts = ["localhost"],
                    AllowedActions = ["read"]
                },
                SuccessCheckpoint = new CheckpointDefinition("textContains", "Account information loaded successfully.")
            };

            await store.SaveAsync(path, artifact);
            var loaded = await store.LoadAsync(path);

            Assert.Equal(artifact.Id, loaded.Id);
            Assert.Equal("savingsBalance", loaded.Outputs.Single().Name);
            Assert.Equal("MEMBER_NOT_FOUND", loaded.BusinessOutcomes.Single().Code);
            Assert.Equal("APPLICATION_ERROR", loaded.HardFailures.Single().Code);
            Assert.Equal("HUMAN_VERIFICATION_REQUIRED", loaded.EscalationConditions.Single().Code);
            Assert.Equal("localhost", loaded.Policy.AllowedHosts.Single());
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
