# Evidence index

This folder contains curated evidence from the final working flow. JSONL files are structured run logs. PNG files are screenshots captured for exceptional states.

| File | Scenario |
|---|---|
| `discovery-fa8edfbab7b84bcba4ec179f5fa22cf7.jsonl` | Successful LLM discovery of the savings-balance workflow and artifact generation. |
| `run-163c4cbf24344bd189274e7519bf3239.jsonl` | Deterministic replay for `10001`, success with `$4,385.72`. |
| `run-065680acff044d10ac4a5fe4a0ee6180.jsonl` | Deterministic replay for `20001`, slow-response recovery, success with `$9,050.25`. |
| `run-113822d5cec84442868e550e1661924a.jsonl` | Deterministic replay for `30001`, optional informational-dialog `Continue`, success with `$6,625.80`. |
| `run-73e2b23ed6df477ba58b2a3e66e8973e.jsonl` | Deterministic replay for `99999`, business outcome `MEMBER_NOT_FOUND`. |
| `run-73e2b23ed6df477ba58b2a3e66e8973e-outcome-discovery-04-click.png` | Screenshot evidence for member-not-found. |
| `run-201b5f48de6a4bc79cb39c5d0749bfd6.jsonl` | Deterministic replay for `40001`, hard failure `APPLICATION_ERROR`. |
| `run-201b5f48de6a4bc79cb39c5d0749bfd6-outcome-discovery-05-click.png` | Screenshot evidence for application error. |
| `run-012aad4626ad4bb7b01be7a0a8e140a6.jsonl` | Deterministic replay for `50001`, escalation and same-session resume. |
| `run-012aad4626ad4bb7b01be7a0a8e140a6-escalation-discovery-05-click.png` | Screenshot evidence for human verification requirement. |

Development-only failed runs were intentionally removed from the submission package so the evidence folder focuses on the final behavior.
