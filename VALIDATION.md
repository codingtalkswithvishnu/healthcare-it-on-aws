# Validation evidence

Edition checked: 28 November 2026.

- SDK: .NET 11.0.100, installed from Microsoft's official installer.
- Local domain reference: 35 behavior checks passed on macOS arm64.
- Lambda application: restored locked dependencies and successfully published self-contained Linux x64 .NET 11 archive.
- Packaging: bootstrap, executable permissions, runtime configuration and expected archive entries checked separately.
- CloudFormation: five independent parameterized native templates pass cfn-lint 1.46.0 locally.
- Live AWS deployment: not performed. No AWS resources or external clinical/payer/research systems were invoked during authoring validation.
- Linux CI: results will be recorded for the exact published commit after the first push.

The local store models an atomic acceptance boundary inside one process. It does not prove real DynamoDB transaction execution. A self-contained archive build does not prove Amazon Linux runtime execution. Template lint does not prove deployment permission or region availability. The public workflow runs checks and builds without AWS credentials; it does not deploy a stack.
