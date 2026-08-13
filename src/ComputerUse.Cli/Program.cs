using ComputerUse.Application.Replay;
using ComputerUse.Application.Safety;
using ComputerUse.Domain.Results;
using ComputerUse.Infrastructure.Browser;
using ComputerUse.Infrastructure.Evidence;
using ComputerUse.Infrastructure.Storage;

var memberId = args.Length > 0 ? args[0] : "10001";
var baseUrl = args.Length > 1 ? args[1].TrimEnd('/') : "http://localhost:5000";
var employeeId = args.Length > 2 ? args[2] : "EMP001";
var solutionRoot = FindSolutionRoot();
var artifactPath = args.Length > 3
    ? Path.GetFullPath(args[3], Directory.GetCurrentDirectory())
    : Path.Combine(solutionRoot, "artifacts", "get-savings-balance.v1.json");
var evidenceDirectory = Path.Combine(solutionRoot, "evidence");

Console.WriteLine("ComputerUse deterministic replay");
Console.WriteLine($"Capability: {artifactPath}");
Console.WriteLine($"Member ID:  {memberId}");
Console.WriteLine();

var store = new JsonCapabilityStore();
var capability = await store.LoadAsync(artifactPath);

await using var surface = new PlaywrightComputerSurface();
await surface.StartAsync(headless: false);

using var evidence = new FileExecutionEvidenceSink(evidenceDirectory);
var engine = new ReplayEngine(surface, new CapabilityPolicyEvaluator(), evidence);
var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
{
    ["baseUrl"] = baseUrl,
    ["employeeId"] = employeeId,
    ["memberId"] = memberId
};

var result = await engine.ExecuteAsync(capability, inputs);
PrintResult(result);

if (result.Outcome == ExecutionOutcome.Escalated && result.ResumeState is not null)
{
    Console.WriteLine();
    Console.WriteLine("HUMAN INTERVENTION REQUIRED");
    Console.WriteLine("The same browser session is still open.");
    Console.WriteLine("Complete the requested verification in the browser, then return here.");
    Console.WriteLine("Press Enter to resume automation in the SAME session...");
    Console.ReadLine();

    await engine.RecordHumanInterventionAsync(
        result.ResumeState.RunId,
        result.Code ?? "HUMAN_INTERVENTION",
        result.Message ?? "Human intervention completed.",
        "HumanCompleted");

    result = await engine.ExecuteAsync(capability, inputs, result.ResumeState);
    Console.WriteLine();
    Console.WriteLine("----- RESUMED RESULT -----");
    PrintResult(result);
}

Console.WriteLine();
Console.WriteLine($"Evidence directory: {evidenceDirectory}");
Console.WriteLine("Press Enter to close the browser...");
Console.ReadLine();

static void PrintResult(CapabilityExecutionResult result)
{
    Console.WriteLine($"Outcome: {result.Outcome}");
    Console.WriteLine($"Code:    {result.Code}");
    Console.WriteLine($"Message: {result.Message}");
    Console.WriteLine($"Run ID:  {result.RunId}");

    if (!string.IsNullOrWhiteSpace(result.FailedStepId))
        Console.WriteLine($"Step:    {result.FailedStepId}");

    if (result.Outputs.Count > 0)
    {
        Console.WriteLine();
        Console.WriteLine("Outputs:");
        foreach (var output in result.Outputs)
            Console.WriteLine($"  {output.Key}: {output.Value}");
    }
}

static string FindSolutionRoot()
{
    var directory = new DirectoryInfo(Directory.GetCurrentDirectory());

    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "ComputerUseAutomation.sln")))
            return directory.FullName;

        directory = directory.Parent;
    }

    throw new InvalidOperationException("Could not locate ComputerUseAutomation.sln from the current directory.");
}
