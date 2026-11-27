# Validation evidence

Edition checked: 28 November 2026.

- SDK: .NET 11.0.100, installed from Microsoft's official installer.
- Local domain reference: 35 behavior checks passed on macOS arm64.
- Lambda application: restored locked dependencies and successfully published self-contained Linux x64 .NET 11 archive.
- Packaging: bootstrap, executable permissions, runtime configuration and expected archive entries checked separately.
- CloudFormation: five independent parameterized native templates pass cfn-lint 1.46.0 locally.
- Live AWS deployment: not performed. No AWS resources or external clinical/payer/research systems were invoked during authoring validation.
- Linux CI: [run 46065257771](https://github.com/codingtalkswithvishnu/healthcare-it-on-aws/actions/runs/46065257771) passed for implementation commit `413d9e108e1a65988c465549c07ccf404e9204da`, including domain checks, Linux archive build, five template lints and fixture/archive inspection. A later documentation/fixture revision adds JSON state-key files to avoid shell quoting problems; the publication project records that revision and its own workflow run.
- Dependency audit: NuGet vulnerability listing found no reported vulnerable direct or transitive packages at the checked source/date. This is not a general security certification.

The local store models an atomic acceptance boundary inside one process. It does not prove real DynamoDB transaction execution. A self-contained archive build does not prove Amazon Linux runtime execution. Template lint does not prove deployment permission or region availability. The public workflow runs checks and builds without AWS credentials; it does not deploy a stack.

## Expanded learning routes — 28 November 2026

The FHIR .NET project passes one reference graph and four invalid-relationship/ID mutations. The AI .NET project passes a reference response and five rejected response mutations, then explicitly demonstrates a factually false candidate that passes mechanical checks. Neither performs a network or model call. The HealthLake template passes cfn-lint and is not deployed. It provisions storage only; authenticated CRUD, partner conformance and clinical validation remain outside this exercise.

A clean Linux CI run exposed a runtime-identifier/lock mismatch. The Lambda project now explicitly declares `linux-x64`, and publishing reuses the locked restore with `--no-restore`. The helper removes only its generated publish folder before building to prevent obsolete dependencies from entering a later archive. The new FHIR/AI readers also handle invalid exercise data with a concise nonzero-exit error; actual mutated-file runs verify that route.
