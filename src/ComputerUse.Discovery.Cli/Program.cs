using ComputerUse.Application.Capabilities;
using ComputerUse.Application.Discovery;
using ComputerUse.Application.Safety;
using ComputerUse.Domain.Results;
using ComputerUse.Infrastructure.AI;
using ComputerUse.Infrastructure.Browser;
using ComputerUse.Infrastructure.Evidence;
using ComputerUse.Infrastructure.Storage;

var goal = args.Length > 0
    ? args[0]
    : "Look up member 10001 and return the current savings balance.";
var memberId = args.Length > 1 ? args[1] : "10001";
var baseUrl = args.Length > 2 ? args[2].TrimEnd('/') : "http://localhost:5000";
var employeeId = args.Length > 3 ? args[3] : "EMP001";

var apiKey = Environment.GetEnvironmentVariable("OPENAI_API_KEY");
if (string.IsNullOrWhiteSpace(apiKey))
{
    Console.Error.WriteLine("OPENAI_API_KEY is not set.");
    Console.Error.WriteLine("The discovery integration is installed and can build without a key.");
    Console.Error.WriteLine("Set the environment variable before running a live discovery.");
    return 2;
}

var model = Environment.GetEnvironmentVariable("OPENAI_MODEL") ?? "gpt-5";
var solutionRoot = FindSolutionRoot();
var evidenceDirectory = Path.Combine(solutionRoot, "evidence");
var artifactPath = Path.Combine(solutionRoot, "artifacts", "discovered-get-savings-balance.v1.json");

var inputs = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
{
    ["baseUrl"] = baseUrl,
    ["employeeId"] = employeeId,
    ["memberId"] = memberId
};

var request = new DiscoveryRequest
{
    Goal = goal,
    StartUrl = $"{baseUrl}/login",
    Inputs = inputs,
    MaxSteps = 20,
    Timeout = TimeSpan.FromMinutes(3)
};

Console.WriteLine("ComputerUse LLM discovery");
Console.WriteLine($"Model:     {model}");
Console.WriteLine($"Goal:      {goal}");
Console.WriteLine($"Start URL: {request.StartUrl}");
Console.WriteLine();

await using var surface = new PlaywrightComputerSurface();
await surface.StartAsync(headless: false);
using var reasoner = new OpenAiResponsesReasoner(new OpenAiDiscoveryOptions
{
    ApiKey = apiKey,
    Model = model
});
using var evidence = new FileDiscoveryEvidenceSink(evidenceDirectory);

var engine = new DiscoveryEngine(surface, reasoner, new CapabilityPolicyEvaluator(), evidence);
var result = await engine.ExecuteAsync(request);

Console.WriteLine();
Console.WriteLine($"Outcome: {result.Outcome}");
Console.WriteLine($"Code:    {result.Code}");
Console.WriteLine($"Message: {result.Message}");
Console.WriteLine($"Run ID:  {result.RunId}");

foreach (var step in result.Steps)
{
    var status = step.Result is null ? "decision" : step.Result.Success ? "ok" : "failed";
    Console.WriteLine($"  [{step.StepNumber:00}] {step.Decision.Action} {step.Decision.Target ?? string.Empty} ({status}) - {step.Decision.Reason}");
}

if (result.Outputs.Count > 0)
{
    Console.WriteLine("Outputs:");
    foreach (var output in result.Outputs)
        Console.WriteLine($"  {output.Key}: {output.Value}");
}

if (result.Outcome == ExecutionOutcome.Success)
{
    var compiler = new CapabilityCompiler();
    var artifact = compiler.Compile(
        request,
        result,
        "discovered-get-savings-balance",
        "Discovered Get Savings Balance",
        "1.0",
        businessOutcomes:
        [
            new("MEMBER_NOT_FOUND", "No member was found for Member ID", "The requested member does not exist.")
        ],
        hardFailures:
        [
            new("APPLICATION_ERROR", "Account servicing is currently unavailable", "The banking application reported that account servicing is unavailable.")
        ],
        escalationConditions:
        [
            new("HUMAN_VERIFICATION_REQUIRED", "This confirmation represents a human attestation", "The workflow requires a human verification attestation before automation may continue.")
        ]);

    var store = new JsonCapabilityStore();
    await store.SaveAsync(artifactPath, artifact);
    Console.WriteLine();
    Console.WriteLine($"Generated artifact: {artifactPath}");
}

Console.WriteLine($"Evidence directory: {evidenceDirectory}");
Console.WriteLine("Press Enter to close the discovery browser...");
Console.ReadLine();
return result.Outcome == ExecutionOutcome.Success ? 0 : 1;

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
