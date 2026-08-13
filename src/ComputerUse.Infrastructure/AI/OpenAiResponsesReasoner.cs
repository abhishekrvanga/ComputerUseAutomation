using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using ComputerUse.Application.Discovery;

namespace ComputerUse.Infrastructure.AI;

public sealed class OpenAiResponsesReasoner : IAgentReasoner, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly OpenAiDiscoveryOptions _options;
    private readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private readonly bool _ownsClient;

    public OpenAiResponsesReasoner(OpenAiDiscoveryOptions options, HttpClient? httpClient = null)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            throw new ArgumentException("OpenAI API key is required.", nameof(options));

        _options = options;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(90) };
        _ownsClient = httpClient is null;
    }

    public async Task<AgentDecision> DecideAsync(
        AgentContext context,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, _options.Endpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);

        var payload = new
        {
            model = _options.Model,
            store = false,
            instructions = BuildInstructions(),
            input = BuildInput(context),
            text = new
            {
                format = new
                {
                    type = "json_schema",
                    name = "computer_use_decision",
                    strict = true,
                    schema = DecisionSchema
                }
            }
        };

        request.Content = new StringContent(
            JsonSerializer.Serialize(payload, _json),
            Encoding.UTF8,
            "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException($"OpenAI Responses API returned {(int)response.StatusCode}: {SanitizeError(body)}");

        var outputText = ExtractOutputText(body);
        var dto = JsonSerializer.Deserialize<DecisionDto>(outputText, _json)
                  ?? throw new InvalidOperationException("OpenAI returned an empty discovery decision.");

        return new AgentDecision(
            dto.Action,
            dto.Reason,
            dto.Target,
            dto.Value,
            dto.TargetType,
            dto.TargetContext,
            dto.OutputName,
            dto.GoalComplete,
            dto.Outputs?.ToDictionary(x => x.Name, x => x.Value, StringComparer.OrdinalIgnoreCase),
            dto.SuccessCheckpoint);
    }

    private static string BuildInstructions() => """
You are the discovery reasoner for a constrained computer-use automation system.
You receive a natural-language goal and a text observation of the current live UI.
Choose exactly one next action. The host application is legacy software; prefer visible labels,
button/link text, accessible names, and structural row context rather than brittle CSS selectors.

Allowed actions: type, click, read, wait, assert, complete, escalate.
Allowed targetType values: auto, role, text, name, label, row, css.
The observation includes an ACTIONABLE CONTROLS inventory. Prefer stable identifiers from that
inventory when available: use targetType=name with the exact name value, label for a real semantic
label, role only when the control has a usable accessible name, and auto when visible nearby text
identifies a legacy control but semantic labeling is absent. Do not use the generic word "textbox"
as a role name when a stable name attribute is available.
When the ACTIONABLE CONTROLS inventory contains recommendedTarget, copy that targetType, target,
and targetContext exactly. This is mandatory for duplicate controls. Never issue a bare click against
duplicate visible text such as two identical links.
Use targetType=row when the UI contains duplicate actions in rows; set target to the clickable text
and targetContext to the exact row value that disambiguates it.
For read actions, set outputName to a stable camelCase output contract name. The executor treats successful read results as authoritative output values.
Never invent UI elements that are not present in the observation.
Never output secrets. Never request navigation to another host.
If a previous action failed, use the history to choose a safer alternative rather than repeating blindly.
When the goal is fully satisfied, return action=complete, goalComplete=true, include the collected
outputs you can verify, and provide successCheckpoint as a short stable visible text fragment from
the final UI that deterministic replay can verify. Do not complete before required data has been read.
If the task cannot safely proceed, return action=escalate and explain why.
""";

    private static string BuildInput(AgentContext context)
    {
        var inputs = string.Join("\n", context.Inputs.Select(x => $"- {x.Key}: {x.Value}"));
        var history = context.History.Count == 0
            ? "(none)"
            : string.Join("\n", context.History.TakeLast(8).Select(x =>
                $"- step {x.StepNumber}: {x.Action} target={x.Target ?? "(none)"} success={x.Success} message={x.Message}"));

        return $"""
GOAL:
{context.Goal}

INVOCATION INPUTS:
{inputs}

STEP NUMBER: {context.StepNumber}

CURRENT UI OBSERVATION:
{context.Observation}

RECENT ACTION HISTORY:
{history}
""";
    }

    private static string ExtractOutputText(string body)
    {
        using var document = JsonDocument.Parse(body);
        if (!document.RootElement.TryGetProperty("output", out var output))
            throw new InvalidOperationException("OpenAI response did not contain output items.");

        foreach (var item in output.EnumerateArray())
        {
            if (!item.TryGetProperty("type", out var type) || type.GetString() != "message")
                continue;
            if (!item.TryGetProperty("content", out var content))
                continue;

            foreach (var part in content.EnumerateArray())
            {
                if (part.TryGetProperty("type", out var partType) && partType.GetString() == "output_text" &&
                    part.TryGetProperty("text", out var text))
                    return text.GetString() ?? string.Empty;
            }
        }

        throw new InvalidOperationException("OpenAI response did not contain output_text.");
    }

    private static string SanitizeError(string body) => body.Length <= 1000 ? body : body[..1000];

    public void Dispose()
    {
        if (_ownsClient) _httpClient.Dispose();
    }

    private sealed class DecisionDto
    {
        public required string Action { get; init; }
        public required string Reason { get; init; }
        public string? Target { get; init; }
        public string? Value { get; init; }
        public string? TargetType { get; init; }
        public string? TargetContext { get; init; }
        public string? OutputName { get; init; }
        public bool GoalComplete { get; init; }
        public List<OutputDto>? Outputs { get; init; }
        public string? SuccessCheckpoint { get; init; }
    }

    private sealed class OutputDto
    {
        public required string Name { get; init; }
        public string? Value { get; init; }
    }

    private static readonly object DecisionSchema = new
    {
        type = "object",
        properties = new Dictionary<string, object>
        {
            ["action"] = new { type = "string", @enum = new[] { "type", "click", "read", "wait", "assert", "complete", "escalate" } },
            ["reason"] = new { type = "string" },
            ["target"] = new { type = new[] { "string", "null" } },
            ["value"] = new { type = new[] { "string", "null" } },
            ["targetType"] = new { type = new[] { "string", "null" }, @enum = new string?[] { "auto", "role", "text", "name", "label", "row", "css", null } },
            ["targetContext"] = new { type = new[] { "string", "null" } },
            ["outputName"] = new { type = new[] { "string", "null" } },
            ["goalComplete"] = new { type = "boolean" },
            ["outputs"] = new
            {
                type = new[] { "array", "null" },
                items = new
                {
                    type = "object",
                    properties = new Dictionary<string, object>
                    {
                        ["name"] = new { type = "string" },
                        ["value"] = new { type = new[] { "string", "null" } }
                    },
                    required = new[] { "name", "value" },
                    additionalProperties = false
                }
            },
            ["successCheckpoint"] = new { type = new[] { "string", "null" } }
        },
        required = new[]
        {
            "action", "reason", "target", "value", "targetType", "targetContext",
            "outputName", "goalComplete", "outputs", "successCheckpoint"
        },
        additionalProperties = false
    };
}
