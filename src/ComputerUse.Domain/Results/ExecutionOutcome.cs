namespace ComputerUse.Domain.Results;

public enum ExecutionOutcome
{
    Success,
    BusinessOutcome,
    RecoverableFailure,
    HardFailure,
    Escalated
}
