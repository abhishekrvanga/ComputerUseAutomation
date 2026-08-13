using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Capabilities;

namespace ComputerUse.Application.Safety;

public sealed class CapabilityPolicyEvaluator : IPolicyEvaluator
{
    public PolicyDecision Evaluate(
        CapabilityPolicy policy,
        SurfaceAction action,
        SurfaceObservation observation)
    {
        var actionType = action.Type.Trim();

        if (policy.AllowedActions.Count > 0 &&
            !policy.AllowedActions.Contains(actionType, StringComparer.OrdinalIgnoreCase))
        {
            return new PolicyDecision(
                false,
                false,
                "ACTION_NOT_ALLOWED",
                $"Action '{actionType}' is not permitted by the capability policy.");
        }

        if (policy.HumanApprovalActions.Contains(actionType, StringComparer.OrdinalIgnoreCase))
        {
            return new PolicyDecision(
                false,
                true,
                "HUMAN_APPROVAL_REQUIRED",
                $"Action '{actionType}' requires human approval.");
        }

        if (actionType.Equals("navigate", StringComparison.OrdinalIgnoreCase) &&
            policy.AllowedHosts.Count > 0)
        {
            if (!Uri.TryCreate(action.Value, UriKind.Absolute, out var uri))
            {
                return new PolicyDecision(
                    false,
                    false,
                    "INVALID_NAVIGATION_TARGET",
                    "Navigation target is not a valid absolute URI.");
            }

            if (!policy.AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
            {
                return new PolicyDecision(
                    false,
                    false,
                    "HOST_NOT_ALLOWED",
                    $"Navigation to host '{uri.Host}' is not permitted by the capability policy.");
            }
        }

        return new PolicyDecision(true, false, "ALLOWED", "Action is permitted.");
    }
}
