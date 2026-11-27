# Provider scenario

Result lifecycle; not clinical interpretation or a FHIR endpoint.

This is an independently deployable learning stack. It does not need the other scenario stacks. Use only the supplied synthetic events. The default fixtures use IN; copy a fixture and use US for the alternative jurisdiction while keeping each record's country stable. These internal contracts are neither FHIR resources nor national transaction formats.

## Start locally

From the repository root, run `dotnet run --project tests/Healthcare.Checks/Healthcare.Checks.csproj`. Build the shared Linux Lambda package once with `python3 tools/build.py`.

## Deploy only this scenario

Prerequisites: .NET SDK 11.0.100, Python 3, AWS CLI v2, an approved AWS profile, and permission to create/pass the listed roles and resources. Create or choose a private deployment-artifact S3 bucket in the same selected region. Never use a bucket containing clinical data. Review the template before deployment. The example creates recurring scheduled work and can incur charges.

Use these commands from the repository root. Replace YOUR_PROFILE, YOUR_REGION and YOUR_ARTIFACT_BUCKET. Do not type those placeholders literally. Use a unique stack name if sharing an account.

```bash
aws sts get-caller-identity --profile YOUR_PROFILE
python3 tools/deploy.py provider --bucket YOUR_ARTIFACT_BUCKET --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation describe-stacks --stack-name healthcare-learning-provider --region YOUR_REGION --profile YOUR_PROFILE --query 'Stacks[0].Outputs'
```

Expected: stack creation completes and outputs include InputQueueUrl, OutputQueueUrl, TableName and function names. If creation fails, inspect CloudFormation stack events before changing permissions or retrying.

## Send and inspect

Copy InputQueueUrl from the output into INPUT_QUEUE_URL below. Send event-1 first, then event-2 only after the table state shows version 1. This avoids deliberately causing an out-of-order version gap.

```bash
aws sqs send-message --queue-url INPUT_QUEUE_URL --message-body file://scenarios/02-provider/event-1.json --region YOUR_REGION --profile YOUR_PROFILE
aws dynamodb get-item --table-name TABLE_NAME --key file://scenarios/02-provider/state-key.json --consistent-read --region YOUR_REGION --profile YOUR_PROFILE
```

Replace TABLE_NAME from stack output. Expected state: version 1, status preliminary, country IN. Re-send event-1: state and accepted outbox intent should not multiply. The relay can still publish a duplicate after a publication/deletion interruption; downstream consumers must deduplicate.

```bash
aws sqs send-message --queue-url INPUT_QUEUE_URL --message-body file://scenarios/02-provider/event-2.json --region YOUR_REGION --profile YOUR_PROFILE
aws sqs receive-message --queue-url OUTPUT_QUEUE_URL --max-number-of-messages 10 --wait-time-seconds 20 --region YOUR_REGION --profile YOUR_PROFILE
```

OUTPUT_QUEUE_URL comes from the stack. Allow the scheduled relay to run; receiving an empty response once does not prove failure. Inspect the worker/publisher logs and table outbox items if output is delayed. The output body is an EventBridge envelope whose detail contains the learning event. Receiving it is inspection, not proof that a clinical application consumed it. For the provider example, event-3 demonstrates a correction after version 2 exists.

Malformed or invalid-transition messages are retried and eventually moved to InputDLQ. EventBridge target failures use DeliveryDLQ. The alarm resources have no notification destinations; configure those before operating a real service. No patient notifications, external medical systems, claims decisions or regulatory submissions are performed.

## Cleanup

```bash
aws cloudformation delete-stack --stack-name healthcare-learning-provider --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation wait stack-delete-complete --stack-name healthcare-learning-provider --region YOUR_REGION --profile YOUR_PROFILE
```

This destroys the learning table and queues. Verify the stack is deleted. Deployment archives in the separately selected S3 artifact bucket remain; delete only this exercise's archives when no stack depends on them. Remove the bucket only if it was dedicated to this exercise and is no longer needed. Never empty a shared bucket as a generic cleanup step.

## Evidence boundary

Local behavior checks, compilation, archive inspection and template linting are recorded separately from a live AWS deployment. Consult the repository validation record for actual results. The scheduled scan is deliberately bounded and is not an unlimited production outbox relay.
