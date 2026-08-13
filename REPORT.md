# Technical Report

## 1. Architecture

The system separates discovery, artifact representation, and execution. `ComputerUse.Discovery.Cli` runs a goal-driven observe-decide-act loop through an `IAgentReasoner`. The current implementation uses an OpenAI Responses API reasoner, but the application layer depends on the reasoner abstraction rather than directly on a vendor SDK. Successful discovery is compiled into a typed `CapabilityArtifact` by `CapabilityCompiler`.

`ReplayEngine` is the production execution path. It consumes a saved artifact, resolves runtime input expressions such as `{{memberId}}`, checks policy before each action, drives an `IComputerSurface`, extracts declared outputs, and verifies the final checkpoint. The browser implementation is `PlaywrightComputerSurface`; additional adapters could target desktop or remote surfaces through the same surface contract.

The included `MockBankingApp` is a deliberately legacy-style ASP.NET Core target. It exercises duplicate links, weak labels, slow loads, application errors, informational interstitials, and a verification step that must not be automated.

## 2. Artifact schema

The artifact is a versioned, reviewable contract rather than a raw model transcript. It declares:

- capability identity, name, version, and surface type,
- required typed inputs (`baseUrl`, `employeeId`, `memberId`),
- typed outputs (`savingsBalance` in the discovered artifact),
- ordered replay steps,
- target strategies for each step,
- expected business outcomes,
- hard failure definitions,
- escalation conditions,
- allowed hosts/actions policy,
- a success checkpoint.

Target strategies are deliberately higher-level than Playwright calls. They include semantic target types such as `name`, `role`, `label`, `text`, and `row` with contextual row matching. That keeps the artifact understandable to a reviewer while still giving replay enough information to select stable controls.

## 3. Determinism & error handling

Replay is deterministic: it never asks the LLM what to do. It executes the saved artifact in order, using only runtime inputs and the current UI state.

The result contract distinguishes:

- `Success` for completed workflows with outputs,
- `BusinessOutcome` for legitimate alternate results such as `MEMBER_NOT_FOUND`,
- `HardFailure` for application or automation failures such as `APPLICATION_ERROR`,
- `Escalated` when a human must take over,
- `RecoverableFailure` as a modeled category for future retry policies.

The tested replay scenarios are:

| Scenario | Result |
|---|---|
| `10001` normal lookup | `Success`, `$4,385.72` |
| `20001` slow load | `Success`, `$9,050.25` |
| `30001` informational dialog | Optional `Continue` recovery, then `Success`, `$6,625.80` |
| `40001` app error | `HardFailure / APPLICATION_ERROR` |
| `50001` verification | `Escalated`, then same-session resume to `Success`, `$7,812.90` |
| `99999` not found | `BusinessOutcome / MEMBER_NOT_FOUND` |

For success verification, checkpoints normalize whitespace so layout differences such as table cells or line breaks do not break a valid state assertion. For duplicate controls, row-context targeting selects the `View` link inside the `Savings` row instead of blindly clicking the first link.

## 4. Heterogeneity & multi-tenant

The code treats browser automation as one implementation of a broader computer-use surface. `IComputerSurface` exposes observe, execute, and snapshot operations; the replay engine does not depend on DOM-specific APIs.

The current Playwright adapter uses accessibility-style observations and layered target resolution: name/id, roles, labels, nearby text, unique editable controls, and row-scoped context. This is intended for legacy enterprise applications that often lack stable test IDs or clean semantic markup.

For multi-tenant use, the capability artifact is versioned and parameterized. A shared vendor workflow could be reused across institutions by changing runtime inputs and, where necessary, layering tenant-specific artifact overrides rather than rebuilding the execution engine.

## 5. Escalation & handoff

The `50001` scenario demonstrates human-in-the-loop control. When replay observes text indicating that a human attestation is required, it returns `Escalated / HUMAN_VERIFICATION_REQUIRED`, captures a screenshot, writes an intervention evidence event, and leaves the same headed browser session open.

The CLI tells the operator to complete verification in the live browser. After the operator returns and presses Enter, replay records the intervention completion and resumes from the saved next step in the same browser session. This intentionally avoids automating a sensitive attestation while preserving continuity of the run.

## 6. Safety

Each artifact contains an explicit policy with allowed hosts and allowed action types. `CapabilityPolicyEvaluator` checks policy before every action and fails closed for disallowed hosts or actions. Human-verification conditions are modeled as escalation conditions, not as ordinary click steps.

Secrets are supplied through environment variables for discovery and are not written into artifacts. Evidence captures structured run details and screenshots for debugging, but the target application uses only demo financial data. A production implementation would need stronger audit trails, retention controls, operator authentication, and secure remote-control infrastructure.

## 7. Cuts

This is a vertical slice optimized for the load-bearing parts of the assignment: discovery, artifact schema, deterministic replay, runtime outcome handling, safety checks, evidence, and human handoff.

Deliberate cuts:

- no distributed worker queue,
- no multi-tenant persistence database,
- no production operator web console,
- no VNC/co-browsing service,
- no desktop automation adapter,
- no production secret vault integration,
- no generalized artifact editor UI.

Those cuts are isolated behind existing seams: `IComputerSurface`, `IAgentReasoner`, evidence sinks, artifact storage, and policy evaluation.
