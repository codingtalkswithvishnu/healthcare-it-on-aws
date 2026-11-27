# Read connected FHIR resources

This independent Chapter 13 exercise uses four original, fictional base-R4 examples. They do not claim US Core or ABDM conformance. The .NET code checks selected relationships, not the FHIR specification, clinical meaning, terminology, national profiles, or authorization.

From the repository root:

```bash
dotnet run --project learning/fhir/FhirWalkthrough.csproj
```

Expected: five exercise checks pass (the reference graph plus four rejected mutations), four resource identities, and three illustrative request paths. No network call or AWS account is required. JSON files are copied beside the executable so the command works independently of the shell's working directory when the project is selected correctly.

For a failure exercise, copy this folder to a personal practice directory. Change the Observation subject to `Patient/wrong` and run the copied project. Expected: nonzero exit and a subject-resolution failure. Restore the original reference before continuing. No cloud cleanup is required for the local exercise.

## Optional billed HealthLake storage exercise

The separate `healthlake-template.json` creates one FHIR R4 data store. It is independent of the five state-workflow stacks and does not deploy a portal, SMART identity provider, ingestion adapter, AI pipeline, or consent enforcement service. The data store uses the service's documented default SigV4 authorization route; no patient OAuth route is configured.

Check current HealthLake region availability, pricing, IAM permissions and service prerequisites first. Use only synthetic data. Provisioning can incur ongoing charges. This template was statically linted, not deployed or live-tested.

Run from the repository root. Replace `YOUR_REGION` and `YOUR_PROFILE` with your approved values:

```bash
aws sts get-caller-identity --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation deploy --template-file learning/fhir/healthlake-template.json --stack-name healthcare-fhir-learning --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation describe-stacks --stack-name healthcare-fhir-learning --query 'Stacks[0].Outputs' --region YOUR_REGION --profile YOUR_PROFILE
```

Expected after successful provisioning: data-store ID, ARN, and endpoint outputs. They do not establish that any FHIR data has been written. Use an authorized SigV4-aware client for the endpoint and the required data-store FHIR API permissions. A plain bearer token and a bare unauthenticated HTTP example do not sign a SigV4 request. This exercise intentionally stops at storage provisioning and endpoint inspection; authenticated FHIR CRUD is a separate integration task.

Review a CloudFormation change set before later changes. Replacement and deletion can destroy learning data; this is a disposable synthetic-data exercise, not a medical-record retention design.

Cleanup only this optional stack:

```bash
aws cloudformation delete-stack --stack-name healthcare-fhir-learning --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation wait stack-delete-complete --stack-name healthcare-fhir-learning --region YOUR_REGION --profile YOUR_PROFILE
```

Verify the store is removed. The local exercise does not create a store. Official source titles: AWS HealthLake Developer Guide (concepts and authorization); AWS CloudFormation Template Reference, AWS::HealthLake::FHIRDatastore. Checked 28 November 2026.
