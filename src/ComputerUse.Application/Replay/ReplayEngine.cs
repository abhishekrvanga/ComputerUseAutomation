using System.Diagnostics;
using System.Text.RegularExpressions;
using ComputerUse.Application.Evidence;
using ComputerUse.Application.Safety;
using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Capabilities;
using ComputerUse.Domain.Results;

namespace ComputerUse.Application.Replay;

public sealed class ReplayEngine
{
    private readonly IComputerSurface _surface;
    private readonly IPolicyEvaluator _policyEvaluator;
    private readonly IExecutionEvidenceSink _evidence;

    public ReplayEngine(
        IComputerSurface surface,
        IPolicyEvaluator? policyEvaluator = null,
        IExecutionEvidenceSink? evidence = null)
    {
        _surface = surface;
        _policyEvaluator = policyEvaluator ?? new CapabilityPolicyEvaluator();
        _evidence = evidence ?? NullExecutionEvidenceSink.Instance;
    }

    public Task<CapabilityExecutionResult> ExecuteAsync(
        CapabilityArtifact capability,
        IReadOnlyDictionary<string, string?> inputs,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(capability, inputs, resumeState: null, cancellationToken);

    public async Task<CapabilityExecutionResult> ExecuteAsync(
        CapabilityArtifact capability,
        IReadOnlyDictionary<string, string?> inputs,
        ReplayResumeState? resumeState,
        CancellationToken cancellationToken = default)
    {
        var validationError = ValidateInputs(capability, inputs);
        if (validationError is not null)
        {
            return Failure("INVALID_INPUT", validationError);
        }

        var runId = resumeState?.RunId ?? Guid.NewGuid().ToString("N");
        var outputs = resumeState is null
            ? new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
            : resumeState.Outputs.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase);
        var startStepIndex = resumeState?.NextStepIndex ?? 0;

        if (resumeState is null)
        {
            await _evidence.RunStartedAsync(
                new RunStartedEvidence(
                    runId,
                    capability.Id,
                    capability.Version,
                    DateTimeOffset.UtcNow,
                    inputs.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray()),
                cancellationToken);
        }

        for (var stepIndex = startStepIndex; stepIndex < capability.Steps.Count; stepIndex++)
        {
            var step = capability.Steps[stepIndex];
            var value = ResolveExpression(step.ValueExpression, inputs);
            var targets = step.Targets
                .Select(x => new SurfaceTarget(
                    x.Type,
                    ResolveExpression(x.Value, inputs) ?? x.Value,
                    x.Context is null ? null : ResolveExpression(x.Context, inputs)))
                .ToArray();

            var action = new SurfaceAction(
                step.Action,
                targets.FirstOrDefault()?.Value,
                value,
                targets,
                step.TimeoutMs);

            var preActionObservation = await _surface.ObserveAsync(cancellationToken);
            var policyDecision = _policyEvaluator.Evaluate(capability.Policy, action, preActionObservation);

            if (!policyDecision.Allowed)
            {
                if (policyDecision.RequiresHumanApproval)
                {
                    await _evidence.InterventionAsync(
                        new InterventionEvidence(
                            runId,
                            policyDecision.Code,
                            policyDecision.Message,
                            "Requested",
                            DateTimeOffset.UtcNow),
                        cancellationToken);

                    await CaptureSnapshotAsync(runId, $"policy-{step.Id}", cancellationToken);

                    return new CapabilityExecutionResult
                    {
                        Outcome = ExecutionOutcome.Escalated,
                        Code = policyDecision.Code,
                        Message = policyDecision.Message,
                        FailedStepId = step.Id,
                        RunId = runId,
                        ResumeState = new ReplayResumeState(runId, stepIndex, outputs),
                        Outputs = outputs
                    };
                }

                return await CompleteFailureAsync(
                    runId,
                    policyDecision.Code,
                    policyDecision.Message,
                    step.Id,
                    outputs,
                    cancellationToken);
            }

            var startedAt = DateTimeOffset.UtcNow;
            var stopwatch = Stopwatch.StartNew();
            var actionResult = await _surface.ExecuteAsync(action, cancellationToken);
            stopwatch.Stop();

            await _evidence.StepCompletedAsync(
                new StepEvidence(
                    runId,
                    step.Id,
                    step.Action,
                    DisplayTarget(action),
                    startedAt,
                    stopwatch.ElapsedMilliseconds,
                    actionResult.Success,
                    step.Optional,
                    actionResult.Message,
                    step.OutputName),
                cancellationToken);

            if (!actionResult.Success)
            {
                if (step.Optional)
                {
                    continue;
                }

                return await CompleteFailureAsync(
                    runId,
                    "STEP_FAILED",
                    actionResult.Message ?? "Step failed.",
                    step.Id,
                    outputs,
                    cancellationToken);
            }

            if (!string.IsNullOrWhiteSpace(step.OutputName))
            {
                outputs[step.OutputName] = actionResult.Value;
            }

            var observation = await _surface.ObserveAsync(cancellationToken);
            var classified = Classify(capability, observation, outputs, runId);
            if (classified is not null)
            {
                if (classified.Outcome == ExecutionOutcome.Escalated)
                {
                    var escalated = new CapabilityExecutionResult
                    {
                        Outcome = classified.Outcome,
                        Code = classified.Code,
                        Message = classified.Message,
                        FailedStepId = step.Id,
                        RunId = runId,
                        ResumeState = new ReplayResumeState(runId, stepIndex + 1, outputs),
                        Outputs = outputs
                    };

                    await _evidence.InterventionAsync(
                        new InterventionEvidence(
                            runId,
                            escalated.Code ?? "ESCALATED",
                            escalated.Message ?? "Human intervention is required.",
                            "Requested",
                            DateTimeOffset.UtcNow),
                        cancellationToken);

                    await CaptureSnapshotAsync(runId, $"escalation-{step.Id}", cancellationToken);
                    return escalated;
                }

                await CaptureSnapshotAsync(runId, $"outcome-{step.Id}", cancellationToken);
                await CompleteEvidenceAsync(runId, classified, cancellationToken);
                return classified;
            }
        }

        var finalObservation = await _surface.ObserveAsync(cancellationToken);
        if (!CheckpointSatisfied(capability.SuccessCheckpoint, finalObservation))
        {
            return await CompleteFailureAsync(
                runId,
                "CHECKPOINT_FAILED",
                $"Success checkpoint '{capability.SuccessCheckpoint.Value}' was not satisfied.",
                null,
                outputs,
                cancellationToken);
        }

        var success = new CapabilityExecutionResult
        {
            Outcome = ExecutionOutcome.Success,
            Code = "SUCCESS",
            Message = "Capability replay completed successfully.",
            RunId = runId,
            Outputs = outputs
        };

        await CompleteEvidenceAsync(runId, success, cancellationToken);
        return success;
    }

    public Task RecordHumanInterventionAsync(
        string runId,
        string code,
        string message,
        string status,
        CancellationToken cancellationToken = default) =>
        _evidence.InterventionAsync(
            new InterventionEvidence(runId, code, message, status, DateTimeOffset.UtcNow),
            cancellationToken);

    private static string? ValidateInputs(
        CapabilityArtifact capability,
        IReadOnlyDictionary<string, string?> inputs)
    {
        foreach (var input in capability.Inputs.Where(x => x.Required))
        {
            if (!inputs.TryGetValue(input.Name, out var value) || string.IsNullOrWhiteSpace(value))
            {
                return $"Required input '{input.Name}' was not supplied.";
            }
        }

        return null;
    }

    private static string? ResolveExpression(
        string? expression,
        IReadOnlyDictionary<string, string?> inputs)
    {
        if (expression is null) return null;

        return Regex.Replace(expression, "\\{\\{(?<name>[A-Za-z0-9_]+)\\}\\}", match =>
        {
            var name = match.Groups["name"].Value;
            return inputs.TryGetValue(name, out var value) ? value ?? string.Empty : match.Value;
        });
    }

    private static CapabilityExecutionResult? Classify(
        CapabilityArtifact capability,
        SurfaceObservation observation,
        IReadOnlyDictionary<string, string?> outputs,
        string runId)
    {
        var content = $"{observation.Summary}\n{observation.AccessibilityTree}";

        foreach (var outcome in capability.BusinessOutcomes)
        {
            if (content.Contains(outcome.ContainsText, StringComparison.OrdinalIgnoreCase))
            {
                return new CapabilityExecutionResult
                {
                    Outcome = ExecutionOutcome.BusinessOutcome,
                    Code = outcome.Code,
                    Message = outcome.Message,
                    RunId = runId,
                    Outputs = outputs.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase)
                };
            }
        }

        foreach (var failure in capability.HardFailures)
        {
            if (content.Contains(failure.ContainsText, StringComparison.OrdinalIgnoreCase))
            {
                return new CapabilityExecutionResult
                {
                    Outcome = ExecutionOutcome.HardFailure,
                    Code = failure.Code,
                    Message = failure.Message,
                    RunId = runId,
                    Outputs = outputs.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase)
                };
            }
        }

        foreach (var escalation in capability.EscalationConditions)
        {
            if (content.Contains(escalation.ContainsText, StringComparison.OrdinalIgnoreCase))
            {
                return new CapabilityExecutionResult
                {
                    Outcome = ExecutionOutcome.Escalated,
                    Code = escalation.Code,
                    Message = escalation.Message,
                    RunId = runId,
                    Outputs = outputs.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase)
                };
            }
        }

        return null;
    }

    private static bool CheckpointSatisfied(
        CheckpointDefinition checkpoint,
        SurfaceObservation observation)
    {
        var content = $"{observation.Location}\n{observation.Summary}\n{observation.AccessibilityTree}";

        return checkpoint.Type.Trim().ToLowerInvariant() switch
        {
            "textcontains" => ContainsNormalizedText(content, checkpoint.Value),
            "urlcontains" => observation.Location.Contains(checkpoint.Value, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static bool ContainsNormalizedText(string content, string expected)
    {
        if (string.IsNullOrWhiteSpace(expected))
            return false;

        static string Normalize(string value) =>
            Regex.Replace(value, @"\s+", " ").Trim();

        return Normalize(content).Contains(
            Normalize(expected),
            StringComparison.OrdinalIgnoreCase);
    }

    private async Task<CapabilityExecutionResult> CompleteFailureAsync(
        string runId,
        string code,
        string message,
        string? failedStepId,
        IReadOnlyDictionary<string, string?> outputs,
        CancellationToken cancellationToken)
    {
        var result = Failure(code, message, failedStepId, outputs, runId);
        await CaptureSnapshotAsync(runId, failedStepId is null ? "failure" : $"failure-{failedStepId}", cancellationToken);
        await CompleteEvidenceAsync(runId, result, cancellationToken);
        return result;
    }

    private async Task CompleteEvidenceAsync(
        string runId,
        CapabilityExecutionResult result,
        CancellationToken cancellationToken)
    {
        await _evidence.RunCompletedAsync(
            new RunCompletedEvidence(
                runId,
                result.Outcome,
                result.Code,
                result.Message,
                DateTimeOffset.UtcNow,
                result.Outputs.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToArray()),
            cancellationToken);
    }

    private async Task CaptureSnapshotAsync(
        string runId,
        string label,
        CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = await _surface.CaptureSnapshotAsync(cancellationToken);
            await _evidence.SnapshotAsync(runId, SanitizeFilePart(label), snapshot, cancellationToken);
        }
        catch
        {
            // Evidence capture must never hide the primary execution outcome.
        }
    }

    private static string DisplayTarget(SurfaceAction action) =>
        action.Targets?.FirstOrDefault() is { } target
            ? string.IsNullOrWhiteSpace(target.Context)
                ? $"{target.Type}:{target.Value}"
                : $"{target.Type}:{target.Value} within {target.Context}"
            : action.Target ?? "(none)";

    private static string SanitizeFilePart(string value) =>
        string.Concat(value.Select(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_' ? ch : '-'));

    private static CapabilityExecutionResult Failure(
        string code,
        string message,
        string? failedStepId = null,
        IReadOnlyDictionary<string, string?>? outputs = null,
        string? runId = null) =>
        new()
        {
            Outcome = ExecutionOutcome.HardFailure,
            Code = code,
            Message = message,
            FailedStepId = failedStepId,
            RunId = runId,
            Outputs = outputs is null
                ? new Dictionary<string, string?>()
                : outputs.ToDictionary(x => x.Key, x => x.Value, StringComparer.OrdinalIgnoreCase)
        };
}
