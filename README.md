# ComputerUseAutomation

ComputerUseAutomation demonstrates a computer-use automation system against a local mock banking operations application.

The system uses an LLM to discover a workflow through the browser, records the successful run as a structured reusable capability artifact, and replays that artifact deterministically without calling the LLM again.

## What this project demonstrates

- LLM-driven observe → decide → act loop against a real browser surface
- Structured capability artifact generation after successful discovery
- Deterministic replay from a saved artifact
- Stable control targeting using accessibility/DOM-based browser automation
- Row-context disambiguation for repeated controls such as duplicate `View` links
- Business outcome handling, such as member not found
- Hard failure handling, such as application errors
- Informational dialog handling
- Human-in-the-loop escalation and same-session resume
- Evidence generation for discovery and replay runs

## Solution structure

```text
ComputerUseAutomation/
├── artifacts/
│   ├── get-savings-balance.v1.json
│   └── discovered-get-savings-balance.v1.json
├── evidence/
├── src/
│   ├── ComputerUse.Application/
│   ├── ComputerUse.Cli/
│   ├── ComputerUse.Discovery.Cli/
│   ├── ComputerUse.Domain/
│   ├── ComputerUse.Infrastructure/
│   ├── ComputerUse.Web/
│   └── MockBankingApp/
├── tests/
│   ├── ComputerUse.Application.Tests/
│   └── ComputerUse.Infrastructure.Tests/
├── README.md
├── REPORT.md
└── ComputerUseAutomation.sln
```

## Projects

### `MockBankingApp`

A local mock banking operations application used as the target system. It simulates member lookup, account navigation, successful balance retrieval, member-not-found behavior, application errors, informational dialogs, slow responses, and human verification.

### `ComputerUse.Discovery.Cli`

Runs the LLM-driven discovery flow. It accepts a natural-language goal, target URL, member ID, and employee ID, then drives the browser to complete the task and emits a reusable capability artifact.

### `ComputerUse.Cli`

Runs deterministic replay from a saved capability artifact. Replay does not call the LLM. It executes the recorded workflow, verifies checkpoints, extracts outputs, and returns a structured result.

### `ComputerUse.Application`

Contains application-level orchestration for discovery, replay, capability execution, result handling, and workflow behavior.

### `ComputerUse.Domain`

Contains domain models for capabilities, actions, results, outcomes, guardrails, and replay contracts.

### `ComputerUse.Infrastructure`

Contains browser automation, Playwright integration, artifact storage, observation, evidence, and surface interaction logic.

## Prerequisites

- .NET SDK 10
- Google Chrome for Testing / Playwright browser dependencies
- OpenAI API key only for discovery runs

Deterministic replay does not require an OpenAI API key.

## Setup

From the repository root:

```bash
dotnet restore ComputerUseAutomation.sln
dotnet build ComputerUseAutomation.sln
dotnet test ComputerUseAutomation.sln
```

## Run the mock application

Start the local target application:

```bash
dotnet run --project src/MockBankingApp/MockBankingApp.csproj
```

The app runs at:

```text
http://localhost:5000
```

Leave this running while using discovery or replay.

## LLM discovery

Discovery uses the OpenAI API.

Set the environment variables:

```bash
export OPENAI_API_KEY="YOUR_API_KEY"
export OPENAI_MODEL="gpt-5"
```

Run discovery:

```bash
dotnet run --project src/ComputerUse.Discovery.Cli/ComputerUse.Discovery.Cli.csproj -- \
"Look up member 10001 and return the current savings balance." \
10001 \
http://localhost:5000 \
EMP001
```

A successful discovery run creates:

```text
artifacts/discovered-get-savings-balance.v1.json
```

Expected output:

```text
Outcome: Success
Code: DISCOVERY_SUCCESS
savingsBalance: $4,385.72
```

## Deterministic replay

Replay uses the saved artifact and does not call the LLM.

Run the normal success case:

```bash
dotnet run --project src/ComputerUse.Cli/ComputerUse.Cli.csproj -- \
10001 \
http://localhost:5000 \
EMP001 \
artifacts/discovered-get-savings-balance.v1.json
```

Expected output:

```text
Outcome: Success
Code: SUCCESS
savingsBalance: $4,385.72
```

## Replay scenarios

The mock application includes multiple scenario IDs to validate runtime behavior.

| Member ID | Scenario | Expected result |
|---|---|---|
| `10001` | Normal success | `Success`, `$4,385.72` |
| `20001` | Slow response | `Success`, `$9,050.25` |
| `30001` | Informational dialog | `Success`, `$6,625.80` |
| `40001` | Application error | `HardFailure / APPLICATION_ERROR` |
| `50001` | Human verification | `Escalated / HUMAN_VERIFICATION_REQUIRED`, then resume to success |
| `99999` | Member not found | `BusinessOutcome / MEMBER_NOT_FOUND` |

Example member-not-found replay:

```bash
dotnet run --project src/ComputerUse.Cli/ComputerUse.Cli.csproj -- \
99999 \
http://localhost:5000 \
EMP001 \
artifacts/discovered-get-savings-balance.v1.json
```

Expected output:

```text
Outcome: BusinessOutcome
Code: MEMBER_NOT_FOUND
Message: The requested member does not exist.
```

Example application-error replay:

```bash
dotnet run --project src/ComputerUse.Cli/ComputerUse.Cli.csproj -- \
40001 \
http://localhost:5000 \
EMP001 \
artifacts/discovered-get-savings-balance.v1.json
```

Expected output:

```text
Outcome: HardFailure
Code: APPLICATION_ERROR
Message: The banking application reported that account servicing is unavailable.
```

Example human-verification replay:

```bash
dotnet run --project src/ComputerUse.Cli/ComputerUse.Cli.csproj -- \
50001 \
http://localhost:5000 \
EMP001 \
artifacts/discovered-get-savings-balance.v1.json
```

Expected initial output:

```text
Outcome: Escalated
Code: HUMAN_VERIFICATION_REQUIRED
```

The browser remains open for human intervention. Complete the verification in the browser, return to the terminal, and press Enter to resume the same session.

Expected resumed output:

```text
RESUMED RESULT
Outcome: Success
Code: SUCCESS
savingsBalance: $7,812.90
```

## Artifact

The generated capability artifact is versioned and reviewable.

It captures:

- capability name and version
- input contract
- output contract
- ordered replay steps
- target identification strategy
- success checkpoint
- business outcomes
- hard failures
- escalation conditions
- safety constraints

Primary artifact:

```text
artifacts/discovered-get-savings-balance.v1.json
```

## Evidence

The `evidence/` folder contains representative logs and screenshots from successful discovery, deterministic replay, business outcome handling, application error handling, and human verification handoff.

## Safety notes

- The mock application uses demo data only.
- Do not commit real API keys or secrets.
- OpenAI API keys should be set through environment variables.
- Replay does not require an OpenAI API key.
- The browser automation is constrained to the configured local target.
- Human verification is not performed automatically; the system escalates and waits for a human to complete it.

## Design write-up

See `REPORT.md` for architecture, artifact schema, determinism, error handling, safety, human handoff, and known trade-offs.
