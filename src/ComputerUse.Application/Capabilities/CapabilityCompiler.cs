using System.Text.RegularExpressions;
using ComputerUse.Application.Discovery;
using ComputerUse.Domain.Capabilities;

namespace ComputerUse.Application.Capabilities;

public sealed class CapabilityCompiler
{
    public CapabilityArtifact Compile(
        DiscoveryRequest request,
        DiscoveryResult discovery,
        string capabilityId,
        string capabilityName,
        string version = "1.0",
        IReadOnlyList<OutcomeDefinition>? businessOutcomes = null,
        IReadOnlyList<OutcomeDefinition>? hardFailures = null,
        IReadOnlyList<OutcomeDefinition>? escalationConditions = null)
    {
        if (discovery.Outcome != ComputerUse.Domain.Results.ExecutionOutcome.Success)
            throw new InvalidOperationException("Only a successful discovery run can be compiled into a capability.");

        var inputs = request.Inputs
            .Select(x => new CapabilityInput(x.Key, "string", Required: true))
            .ToArray();

        var steps = new List<AutomationStep>();
        foreach (var record in discovery.Steps.Where(x => x.Action is not null && x.Result?.Success == true))
        {
            var action = record.Action!;
            var targets = (action.Targets ?? [])
                .Select(x => new TargetStrategy(
                    x.Type,
                    Parameterize(x.Value, request.Inputs),
                    x.Context is null ? null : Parameterize(x.Context, request.Inputs)))
                .ToArray();

            steps.Add(new AutomationStep
            {
                Id = BuildStepId(record.StepNumber, action.Type, record.Decision.OutputName),
                Action = action.Type,
                ValueExpression = action.Value is null ? null : Parameterize(action.Value, request.Inputs),
                OutputName = record.Decision.OutputName,
                TimeoutMs = action.TimeoutMs,
                Optional = false,
                Targets = targets
            });
        }

        var outputNames = steps
            .Where(x => !string.IsNullOrWhiteSpace(x.OutputName))
            .Select(x => x.OutputName!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var startHost = new Uri(request.StartUrl).Host;
        var checkpoint = discovery.SuccessCheckpoint;
        if (string.IsNullOrWhiteSpace(checkpoint))
            throw new InvalidOperationException("The successful discovery decision must provide a stable success checkpoint.");

        return new CapabilityArtifact
        {
            Id = capabilityId,
            Name = capabilityName,
            Version = version,
            SurfaceType = "browser",
            Inputs = inputs,
            Outputs = outputNames.Select(x => new CapabilityOutput(x, "string")).ToArray(),
            Steps = steps,
            BusinessOutcomes = businessOutcomes ?? [],
            HardFailures = hardFailures ?? [],
            EscalationConditions = escalationConditions ?? [],
            Policy = new CapabilityPolicy
            {
                AllowedHosts = [startHost],
                AllowedActions = ["navigate", "type", "click", "read", "wait", "assert"],
                HumanApprovalActions = []
            },
            SuccessCheckpoint = new CheckpointDefinition("textContains", checkpoint)
        };
    }

    private static string Parameterize(
        string text,
        IReadOnlyDictionary<string, string?> inputs)
    {
        var result = text;
        foreach (var pair in inputs
                     .Where(x => !string.IsNullOrWhiteSpace(x.Value))
                     .OrderByDescending(x => x.Value!.Length))
        {
            result = result.Replace(pair.Value!, $"{{{{{pair.Key}}}}}", StringComparison.Ordinal);
        }

        return result;
    }

    private static string BuildStepId(int stepNumber, string action, string? outputName)
    {
        var suffix = !string.IsNullOrWhiteSpace(outputName) ? outputName : action;
        var slug = Regex.Replace(suffix.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        return $"discovery-{stepNumber:00}-{slug}";
    }
}
