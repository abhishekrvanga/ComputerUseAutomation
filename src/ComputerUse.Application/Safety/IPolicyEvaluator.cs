using ComputerUse.Application.Surfaces;
using ComputerUse.Domain.Capabilities;

namespace ComputerUse.Application.Safety;

public interface IPolicyEvaluator
{
    PolicyDecision Evaluate(
        CapabilityPolicy policy,
        SurfaceAction action,
        SurfaceObservation observation);
}

public sealed record PolicyDecision(
    bool Allowed,
    bool RequiresHumanApproval,
    string Code,
    string Message);
