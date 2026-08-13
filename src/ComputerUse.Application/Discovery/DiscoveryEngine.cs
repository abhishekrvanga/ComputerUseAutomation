using ComputerUse.Application.Safety;
using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Capabilities;
using ComputerUse.Domain.Results;

namespace ComputerUse.Application.Discovery;

public sealed class DiscoveryEngine
{
    private readonly IComputerSurface _surface;
    private readonly IAgentReasoner _reasoner;
    private readonly IPolicyEvaluator _policyEvaluator;
    private readonly IDiscoveryEvidenceSink _evidence;

    public DiscoveryEngine(
        IComputerSurface surface,
        IAgentReasoner reasoner,
        IPolicyEvaluator? policyEvaluator = null,
        IDiscoveryEvidenceSink? evidence = null)
    {
        _surface = surface;
        _reasoner = reasoner;
        _policyEvaluator = policyEvaluator ?? new CapabilityPolicyEvaluator();
        _evidence = evidence ?? NullDiscoveryEvidenceSink.Instance;
    }

    public async Task<DiscoveryResult> ExecuteAsync(
        DiscoveryRequest request,
        CancellationToken cancellationToken = default)
    {
        var runId = Guid.NewGuid().ToString("N");
        var records = new List<RecordedDiscoveryStep>();
        var history = new List<DiscoveryHistoryItem>();
        var outputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(request.Timeout);
        var token = timeout.Token;

        var startUri = new Uri(request.StartUrl);
        var policy = new CapabilityPolicy
        {
            AllowedHosts = [startUri.Host],
            AllowedActions = ["navigate", "type", "click", "read", "wait", "assert"],
            HumanApprovalActions = []
        };

        await _evidence.RunStartedAsync(
            new DiscoveryRunStarted(
                runId,
                request.Goal,
                request.StartUrl,
                DateTimeOffset.UtcNow,
                request.Inputs.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray()),
            token);

        var initialObservation = await _surface.ObserveAsync(token);
        var navigate = new SurfaceAction("navigate", Value: request.StartUrl);
        var navigationPolicy = _policyEvaluator.Evaluate(policy, navigate, initialObservation);
        if (!navigationPolicy.Allowed)
            return await FinishAsync(ExecutionOutcome.HardFailure, navigationPolicy.Code, navigationPolicy.Message, null, null);

        var navigationResult = await _surface.ExecuteAsync(navigate, token);
        var navigationDecision = new AgentDecision("navigate", "Open the supplied target entry point.", Value: request.StartUrl);
        records.Add(new RecordedDiscoveryStep(0, initialObservation, navigationDecision, navigate, navigationResult));
        history.Add(new DiscoveryHistoryItem(0, "navigate", request.StartUrl, navigationResult.Success, navigationResult.Message));

        await _evidence.DecisionAsync(
            new DiscoveryDecisionEvidence(
                runId, 0, initialObservation.Location, "navigate", request.StartUrl,
                navigationDecision.Reason, true, navigationResult.Success, navigationResult.Message,
                DateTimeOffset.UtcNow),
            token);

        if (!navigationResult.Success)
            return await FinishAsync(ExecutionOutcome.HardFailure, "NAVIGATION_FAILED", navigationResult.Message ?? "Navigation failed.", null, null);

        for (var stepNumber = 1; stepNumber <= request.MaxSteps; stepNumber++)
        {
            var observation = await _surface.ObserveAsync(token);
            var observationText = BuildObservation(observation);
            AgentDecision decision;
            try
            {
                decision = await _reasoner.DecideAsync(
                    new AgentContext(request.Goal, observationText, stepNumber, request.Inputs, history),
                    token);
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                await CaptureAsync($"timeout-step-{stepNumber}", cancellationToken);
                return await FinishAsync(
                    ExecutionOutcome.HardFailure,
                    "DISCOVERY_TIMEOUT",
                    $"Discovery exceeded the configured timeout of {request.Timeout}.",
                    observation,
                    null);
            }
            catch (Exception ex)
            {
                await CaptureAsync($"reasoner-error-step-{stepNumber}", cancellationToken);
                return await FinishAsync(
                    ExecutionOutcome.HardFailure,
                    "REASONER_ERROR",
                    ex.Message,
                    observation,
                    null);
            }

            var actionName = decision.Action.Trim().ToLowerInvariant();
            if (decision.GoalComplete || actionName == "complete")
            {
                records.Add(new RecordedDiscoveryStep(stepNumber, observation, decision, null, null));
                await _evidence.DecisionAsync(
                    new DiscoveryDecisionEvidence(
                        runId, stepNumber, observation.Location, "complete", null,
                        decision.Reason, false, true, "Goal completed by reasoner.", DateTimeOffset.UtcNow),
                    token);

                return await FinishAsync(
                    ExecutionOutcome.Success,
                    "DISCOVERY_SUCCESS",
                    "LLM-driven discovery completed successfully.",
                    observation,
                    decision.SuccessCheckpoint);
            }

            if (actionName == "escalate")
            {
                records.Add(new RecordedDiscoveryStep(stepNumber, observation, decision, null, null));
                await CaptureAsync($"escalation-step-{stepNumber}", token);
                return await FinishAsync(
                    ExecutionOutcome.Escalated,
                    "DISCOVERY_ESCALATED",
                    decision.Reason,
                    observation,
                    null);
            }

            var targetType = string.IsNullOrWhiteSpace(decision.TargetType) ? "auto" : decision.TargetType!;
            IReadOnlyList<SurfaceTarget> targets = string.IsNullOrWhiteSpace(decision.Target)
                ? []
                : [new SurfaceTarget(targetType, decision.Target!, decision.TargetContext)];

            var action = new SurfaceAction(
                actionName,
                decision.Target,
                decision.Value,
                targets,
                TimeoutMs: 12000);

            var policyDecision = _policyEvaluator.Evaluate(policy, action, observation);
            if (!policyDecision.Allowed)
            {
                records.Add(new RecordedDiscoveryStep(stepNumber, observation, decision, action, null));
                await _evidence.DecisionAsync(
                    new DiscoveryDecisionEvidence(
                        runId, stepNumber, observation.Location, actionName, decision.Target,
                        decision.Reason, false, false, policyDecision.Message, DateTimeOffset.UtcNow),
                    token);
                await CaptureAsync($"policy-block-step-{stepNumber}", token);
                return await FinishAsync(
                    policyDecision.RequiresHumanApproval ? ExecutionOutcome.Escalated : ExecutionOutcome.HardFailure,
                    policyDecision.Code,
                    policyDecision.Message,
                    observation,
                    null);
            }

            var result = await _surface.ExecuteAsync(action, token);
            if (result.Success && actionName == "read" && !string.IsNullOrWhiteSpace(decision.OutputName))
                outputs[decision.OutputName!] = result.Value;

            records.Add(new RecordedDiscoveryStep(stepNumber, observation, decision, action, result));
            history.Add(new DiscoveryHistoryItem(stepNumber, actionName, decision.Target, result.Success, result.Message));

            await _evidence.DecisionAsync(
                new DiscoveryDecisionEvidence(
                    runId, stepNumber, observation.Location, actionName, decision.Target,
                    decision.Reason, true, result.Success, result.Message, DateTimeOffset.UtcNow),
                token);

            if (!result.Success)
            {
                await CaptureAsync($"failed-step-{stepNumber}", token);

                // Paid discovery should not burn the entire step budget repeating the
                // same unresolved UI action. Stop after three consecutive failures for
                // the same action/target so the resolver can be corrected before retrying.
                var repeatedFailures = history
                    .TakeLast(3)
                    .Where(x => !x.Success)
                    .ToArray();

                if (repeatedFailures.Length == 3 &&
                    repeatedFailures.All(x =>
                        x.Action.Equals(actionName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(x.Target, decision.Target, StringComparison.OrdinalIgnoreCase)))
                {
                    return await FinishAsync(
                        ExecutionOutcome.HardFailure,
                        "REPEATED_ACTION_FAILURE",
                        $"Discovery stopped after three repeated failures for action '{actionName}' target '{decision.Target}'.",
                        observation,
                        null);
                }
            }
        }

        var finalObservation = await _surface.ObserveAsync(token);
        await CaptureAsync("max-steps", token);
        return await FinishAsync(
            ExecutionOutcome.HardFailure,
            "MAX_STEPS_REACHED",
            $"Discovery stopped after {request.MaxSteps} steps without completing the goal.",
            finalObservation,
            null);

        async Task<DiscoveryResult> FinishAsync(
            ExecutionOutcome outcome,
            string code,
            string message,
            SurfaceObservation? finalObservation,
            string? successCheckpoint)
        {
            var result = new DiscoveryResult
            {
                RunId = runId,
                Outcome = outcome,
                Code = code,
                Message = message,
                Steps = records.ToArray(),
                Outputs = new Dictionary<string, string?>(outputs, StringComparer.OrdinalIgnoreCase),
                FinalObservation = finalObservation,
                SuccessCheckpoint = successCheckpoint
            };

            await _evidence.RunCompletedAsync(
                new DiscoveryRunCompleted(
                    runId, outcome, code, message, DateTimeOffset.UtcNow,
                    outputs.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray()),
                cancellationToken);

            return result;
        }

        async Task CaptureAsync(string label, CancellationToken ct)
        {
            try
            {
                var snapshot = await _surface.CaptureSnapshotAsync(ct);
                await _evidence.SnapshotAsync(runId, label, snapshot, ct);
            }
            catch
            {
                // Evidence capture must not replace the primary discovery outcome.
            }
        }
    }

    private static string BuildObservation(SurfaceObservation observation)
    {
        var tree = observation.AccessibilityTree ?? observation.Summary;
        if (tree.Length > 12000) tree = tree[..12000];
        return $"Location: {observation.Location}\nTitle: {observation.Summary}\nVisible UI:\n{tree}";
    }
}
