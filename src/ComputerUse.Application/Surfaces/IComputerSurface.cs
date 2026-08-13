namespace ComputerUse.Application.Surfaces;

public interface IComputerSurface
{
    Task<SurfaceObservation> ObserveAsync(CancellationToken cancellationToken = default);
    Task<SurfaceActionResult> ExecuteAsync(SurfaceAction action, CancellationToken cancellationToken = default);
    Task<SurfaceSnapshot> CaptureSnapshotAsync(CancellationToken cancellationToken = default);
}

public sealed record SurfaceObservation(string Location, string Summary, string? AccessibilityTree = null);

public sealed record SurfaceTarget(string Type, string Value, string? Context = null);

public sealed record SurfaceAction(
    string Type,
    string? Target = null,
    string? Value = null,
    IReadOnlyList<SurfaceTarget>? Targets = null,
    int TimeoutMs = 10000);

public sealed record SurfaceActionResult(bool Success, string? Message = null, string? Value = null);
public sealed record SurfaceSnapshot(string ContentType, byte[] Content);
