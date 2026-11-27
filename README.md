# Healthcare IT on AWS

Companion examples for **Healthcare IT on AWS: Terms, Workflows, and Serverless Applications**, by **Vishnu VG**.

These original examples help IT professionals new to healthcare understand patient, provider, payer, pharma and MedTech workflows. All data is fictional. The examples teach administrative state and integration behavior; they are not clinical systems, FHIR servers, claims adjudicators, medical-device controls or certified national exchanges.

## Start here

1. Install stable **.NET SDK 11.0.100** (or a compatible patch), Git and Python 3. The application is C#/.NET; Python only supports portable build/deployment scripts.
2. Clone the companion and open its root:

```bash
git clone https://github.com/codingtalkswithvishnu/healthcare-it-on-aws.git
cd healthcare-it-on-aws
```

3. Run the local checks before using AWS:

```bash
dotnet run --project tests/Healthcare.Checks/Healthcare.Checks.csproj
```

Expected: **35 behavior checks pass**, including all five initial states, identical/conflicting duplicates, correction, old versions, version gaps, invalid transition, timezone/identifier checks, simulated atomic failure and concurrent local duplicate processing. This uses a process-local reference store, not DynamoDB.

4. Choose **one** scenario below. Its template is independent of every other scenario.

| Scenario | Start-here guide | Domain meaning |
| --- | --- | --- |
| Patient | [01-patient](scenarios/01-patient/README.md) | Appointment status |
| Provider | [02-provider](scenarios/02-provider/README.md) | Preliminary, final and corrected result status |
| Payer | [03-payer](scenarios/03-payer/README.md) | Claim-processing milestones |
| Pharma | [04-pharma](scenarios/04-pharma/README.md) | Safety intake awaiting human review |
| MedTech | [05-medtech](scenarios/05-medtech/README.md) | Administrative equipment status |

The fixtures use `country: IN`; use a distinct synthetic record with `US` for the alternative context. These flags do not implement national policy or translate standards. The contracts contain no real names, ABHA numbers, clinical values or insurance identifiers.

## Build once, deploy one

```bash
python3 tools/build.py
python3 tools/deploy.py provider --bucket YOUR_ARTIFACT_BUCKET --region YOUR_REGION --profile YOUR_PROFILE
```

Replace all YOUR_* values. Deployment requires an approved AWS account/profile, AWS CLI v2, a private S3 artifact bucket in the selected region and permissions for the listed resources and role passing. Review the selected [CloudFormation template](scenarios/02-provider/template.json) first. No stack is deployed by local checks or CI.

The build creates a **self-contained .NET 11 Linux x64** archive. Lambda uses **`provided.al2023`**, not a managed identifier called `dotnet11`. The application team must rebuild for bundled runtime security updates. [Microsoft .NET](https://dotnet.microsoft.com/en-us/download/dotnet) and [Lambda runtimes](https://docs.aws.amazon.com/lambda/latest/dg/lambda-runtimes.html) have separate release/support schedules.

The deploy helper checks AWS caller identity, uploads the archive under a SHA-256-derived immutable object key, deploys only the requested scenario through ordinary CloudFormation, and prints outputs. `--stack` selects a unique stack name if needed. Read the scenario instructions for sending fixtures, inspecting state/output and deleting the learning stack.

## Architecture

Input SQS → .NET Lambda worker → DynamoDB transaction (state + receipt + outbox) → scheduled .NET publisher → EventBridge → output SQS.

The worker enforces the same domain rules tested locally. It returns partial batch failures. A stable source/event ID and content fingerprint detect repeated or conflicting deliveries. The transaction prevents a partial state/receipt/outbox acceptance. The relay can publish twice after interruption; downstream consumers still need idempotency. The output queue is for inspection and has no clinical application consumer.

The relay uses a bounded scan for this small teaching table. It does not establish production-scale ordering or unlimited backlog processing. Scheduled invocation incurs recurring usage even when there is no work. Input-processing and EventBridge-delivery failures use separate DLQs. Learning alarms have no notification destinations. Queue/log retention and stack deletion behavior are learning settings, not medical-record policies.

## Source map

- [Domain rules and local store](src/Healthcare.Core/Domain.cs)
- [Executable behavior checks](tests/Healthcare.Checks/Program.cs)
- [Lambda custom runtime and AWS adapters](src/Healthcare.Lambda/Program.cs)
- [Build helper](tools/build.py)
- [Single-scenario deployment helper](tools/deploy.py)
- [Validation record](VALIDATION.md)

Book Chapters 1–13 explain the domain and standards; 14–19 introduce AWS and patterns; 20–23 apply scenarios; 24–28 cover integration, privacy, analytics, operation and deployment; Chapter 29 introduces AI services, models, protection, evaluation and review. The manuscript, cover, review files and EPUB are maintained outside this public Git root. No store/book-product URL was supplied; none is invented here.

## Cost and cleanup

AWS usage can incur charges. There is no free-tier guarantee. Delete the selected learning stack using its README instructions and verify deletion. Deployment objects remain in the separately selected S3 bucket; delete only the printed artifact key after no stack needs it. Do not empty a shared bucket. Use only synthetic data.

## Evidence

Local checks, compilation, archive inspection, static template lint and Linux CI are distinct from a live AWS run. See [VALIDATION.md](VALIDATION.md) for the exact results and limits. No clinical, payer, regulatory or national-exchange acceptance is claimed.

## Additional independent learning routes

- `learning/fhir`: four fictional resources, a .NET relationship inspector with five checks, and an optional, separately billed HealthLake CloudFormation storage exercise.
- `learning/ai`: a .NET draft-response checker with six checks and a demonstration that mechanical validation cannot establish factual correctness. No model call or AI deployment is performed.

Run each project using its README. Neither local learning route deploys AWS resources. The five original scenarios still deploy independently through `tools/deploy.py`; the optional HealthLake stack uses the separate explicit instructions in its own README.
