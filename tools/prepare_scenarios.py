"""Generate independent, small CloudFormation examples from a reviewed resource shape."""
import json
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]
SCENARIOS = {
 '01-patient': ('patient', ['booked','arrived'], 'Appointment status; not slot reservation or a patient portal.'),
 '02-provider': ('provider', ['preliminary','final','corrected'], 'Result lifecycle; not clinical interpretation or a FHIR endpoint.'),
 '03-payer': ('payer', ['submitted','acknowledged','decision-recorded'], 'Claim status; not eligibility determination, adjudication or payment.'),
 '04-pharma': ('pharma', ['received','needs-information','ready-for-review'], 'Safety intake; not causality assessment or regulatory submission.'),
 '05-medtech': ('medtech', ['observed','available','maintenance'], 'Equipment status; not a real-time clinical alarm or device control.')}
def sub(s): return {'Fn::Sub':s}
def ref(s): return {'Ref':s}
def arn(s): return {'Fn::GetAtt':[s,'Arn']}
for folder,(scenario,statuses,scope) in SCENARIOS.items():
 d=ROOT/'scenarios'/folder;d.mkdir(parents=True,exist_ok=True)
 resources={
 'Table': {'Type':'AWS::DynamoDB::Table','Properties':{'BillingMode':'PAY_PER_REQUEST','AttributeDefinitions':[{'AttributeName':'pk','AttributeType':'S'}],'KeySchema':[{'AttributeName':'pk','KeyType':'HASH'}],'SSESpecification':{'SSEEnabled':True}}},
 'InputDLQ':{'Type':'AWS::SQS::Queue','Properties':{'SqsManagedSseEnabled':True,'MessageRetentionPeriod':1209600}},
 'DeliveryDLQ':{'Type':'AWS::SQS::Queue','Properties':{'SqsManagedSseEnabled':True,'MessageRetentionPeriod':1209600}},
 'OutputQueue':{'Type':'AWS::SQS::Queue','Properties':{'SqsManagedSseEnabled':True,'MessageRetentionPeriod':345600}},
 'InputQueue':{'Type':'AWS::SQS::Queue','Properties':{'SqsManagedSseEnabled':True,'VisibilityTimeout':180,'MessageRetentionPeriod':345600,'RedrivePolicy':{'deadLetterTargetArn':arn('InputDLQ'),'maxReceiveCount':5}}},
 'Bus':{'Type':'AWS::Events::EventBus','Properties':{'Name':sub('${AWS::StackName}-events')}},
 'WorkerLog':{'Type':'AWS::Logs::LogGroup','Properties':{'LogGroupName':sub('/aws/lambda/${AWS::StackName}-worker'),'RetentionInDays':7}},
 'PublisherLog':{'Type':'AWS::Logs::LogGroup','Properties':{'LogGroupName':sub('/aws/lambda/${AWS::StackName}-publisher'),'RetentionInDays':7}}
 }
 trust={'Version':'2012-10-17','Statement':[{'Effect':'Allow','Principal':{'Service':'lambda.amazonaws.com'},'Action':'sts:AssumeRole'}]}
 def role(statements, log):
  return {'Type':'AWS::IAM::Role','Properties':{'AssumeRolePolicyDocument':trust,'Policies':[{'PolicyName':'LearningResources','PolicyDocument':{'Version':'2012-10-17','Statement':statements+[{'Effect':'Allow','Action':['logs:CreateLogStream','logs:PutLogEvents'],'Resource':arn(log)}]}}]}}
 resources['WorkerRole']=role([
 {'Effect':'Allow','Action':['dynamodb:GetItem','dynamodb:PutItem','dynamodb:ConditionCheckItem'],'Resource':arn('Table')},
 {'Effect':'Allow','Action':['sqs:ReceiveMessage','sqs:DeleteMessage','sqs:GetQueueAttributes'],'Resource':arn('InputQueue')}], 'WorkerLog')
 resources['PublisherRole']=role([
 {'Effect':'Allow','Action':['dynamodb:Scan','dynamodb:DeleteItem'],'Resource':arn('Table')},
 {'Effect':'Allow','Action':['events:PutEvents'],'Resource':arn('Bus')}], 'PublisherLog')
 for name,mode,timeout,memory,concurrency in [('Worker','process',30,512,5),('Publisher','publish',60,512,1)]:
  resources[name]={'Type':'AWS::Lambda::Function','DependsOn':name+'Log','Properties':{
  'FunctionName':sub('${AWS::StackName}-'+name.lower()),'Runtime':'provided.al2023','Handler':'bootstrap','Architectures':['x86_64'],
  'Code':{'S3Bucket':ref('CodeBucket'),'S3Key':ref('CodeKey')},'Role':arn(name+'Role'),'Timeout':timeout,'MemorySize':memory,'ReservedConcurrentExecutions':concurrency,
  'Environment':{'Variables':{'TABLE_NAME':ref('Table'),'SCENARIO':scenario,'MODE':mode,'BUS_NAME':ref('Bus')}}}}
 resources['InputMapping']={'Type':'AWS::Lambda::EventSourceMapping','Properties':{'EventSourceArn':arn('InputQueue'),'FunctionName':ref('Worker'),'BatchSize':10,'FunctionResponseTypes':['ReportBatchItemFailures'],'ScalingConfig':{'MaximumConcurrency':2},'Enabled':True}}
 resources['PublishSchedule']={'Type':'AWS::Events::Rule','Properties':{'ScheduleExpression':'rate(1 minute)','State':'ENABLED','Targets':[{'Arn':arn('Publisher'),'Id':'Publisher'}]}}
 resources['PublishPermission']={'Type':'AWS::Lambda::Permission','Properties':{'Action':'lambda:InvokeFunction','FunctionName':ref('Publisher'),'Principal':'events.amazonaws.com','SourceArn':arn('PublishSchedule')}}
 resources['Route']={'Type':'AWS::Events::Rule','DependsOn':'QueuePolicies','Properties':{'EventBusName':ref('Bus'),'EventPattern':{'source':['learning.'+scenario],'detail-type':['LearningRecordChanged']},'Targets':[{'Arn':arn('OutputQueue'),'Id':'InspectOutput','DeadLetterConfig':{'Arn':arn('DeliveryDLQ')},'RetryPolicy':{'MaximumEventAgeInSeconds':3600,'MaximumRetryAttempts':10}}]}}
 # Conditions use the exact generated rule ARN without a circular dependency.
 rule_arn=sub('arn:${AWS::Partition}:events:${AWS::Region}:${AWS::AccountId}:rule/${'+ 'Bus' +'}/'+ '${AWS::StackName}-route')
 resources['Route']['Properties']['Name']=sub('${AWS::StackName}-route')
 resources['QueuePolicies']={'Type':'AWS::SQS::QueuePolicy','Properties':{'Queues':[ref('OutputQueue'),ref('DeliveryDLQ')],'PolicyDocument':{'Version':'2012-10-17','Statement':[{'Effect':'Allow','Principal':{'Service':'events.amazonaws.com'},'Action':'sqs:SendMessage','Resource':[arn('OutputQueue'),arn('DeliveryDLQ')],'Condition':{'ArnEquals':{'aws:SourceArn':rule_arn}}}]}}}
 for queue in ['InputDLQ','DeliveryDLQ']:
  resources[queue+'Alarm']={'Type':'AWS::CloudWatch::Alarm','Properties':{'AlarmDescription':'Investigate parked synthetic learning work. Add notification actions for an operated service.','Namespace':'AWS/SQS','MetricName':'ApproximateNumberOfMessagesVisible','Dimensions':[{'Name':'QueueName','Value':{'Fn::GetAtt':[queue,'QueueName']}}],'Statistic':'Maximum','Period':60,'EvaluationPeriods':1,'Threshold':0,'ComparisonOperator':'GreaterThanThreshold','TreatMissingData':'notBreaching'}}
 resources['PublisherErrorAlarm']={'Type':'AWS::CloudWatch::Alarm','Properties':{'Namespace':'AWS/Lambda','MetricName':'Errors','Dimensions':[{'Name':'FunctionName','Value':ref('Publisher')}],'Statistic':'Sum','Period':60,'EvaluationPeriods':1,'Threshold':0,'ComparisonOperator':'GreaterThanThreshold','TreatMissingData':'notBreaching'}}
 outputs={n:{'Value':ref(x)} for n,x in [('InputQueueUrl','InputQueue'),('OutputQueueUrl','OutputQueue'),('InputDLQUrl','InputDLQ'),('DeliveryDLQUrl','DeliveryDLQ'),('TableName','Table'),('EventBusName','Bus'),('WorkerFunction','Worker'),('PublisherFunction','Publisher')]}
 template={'AWSTemplateFormatVersion':'2010-09-09','Description':f'Synthetic healthcare learning scenario: {scenario}. {scope}','Parameters':{'CodeBucket':{'Type':'String','Description':'Private deployment archive bucket in this region'},'CodeKey':{'Type':'String','Description':'Immutable key for the .NET Linux x64 archive'}},'Resources':resources,'Outputs':outputs}
 (d/'template.json').write_text(json.dumps(template,indent=2)+'\n')
 for i,status in enumerate(statuses,1):
  event={'eventId':f'{scenario}-e{i}','source':'learning.'+scenario,'scenario':scenario,'recordId':'DEMO-001','version':i,'status':status,'occurredAt':f'2026-11-28T09:0{i}:00Z','country':'IN'}
  (d/f'event-{i}.json').write_text(json.dumps(event,indent=2)+'\n')
 (d/'state-key.json').write_text(json.dumps({'pk':{'S':'state#DEMO-001'}},indent=2)+'\n')
 (d/'README.md').write_text(f'''# {scenario.title()} scenario

{scope}

This is an independently deployable learning stack. It does not need the other scenario stacks. Use only the supplied synthetic events. The default fixtures use IN; copy a fixture and use US for the alternative jurisdiction while keeping each record's country stable. These internal contracts are neither FHIR resources nor national transaction formats.

## Start locally

From the repository root, run `dotnet run --project tests/Healthcare.Checks/Healthcare.Checks.csproj`. Build the shared Linux Lambda package once with `python3 tools/build.py`.

## Deploy only this scenario

Prerequisites: .NET SDK 11.0.100, Python 3, AWS CLI v2, an approved AWS profile, and permission to create/pass the listed roles and resources. Create or choose a private deployment-artifact S3 bucket in the same selected region. Never use a bucket containing clinical data. Review the template before deployment. The example creates recurring scheduled work and can incur charges.

Use these commands from the repository root. Replace YOUR_PROFILE, YOUR_REGION and YOUR_ARTIFACT_BUCKET. Do not type those placeholders literally. Use a unique stack name if sharing an account.

```bash
aws sts get-caller-identity --profile YOUR_PROFILE
python3 tools/deploy.py {scenario} --bucket YOUR_ARTIFACT_BUCKET --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation describe-stacks --stack-name healthcare-learning-{scenario} --region YOUR_REGION --profile YOUR_PROFILE --query 'Stacks[0].Outputs'
```

Expected: stack creation completes and outputs include InputQueueUrl, OutputQueueUrl, TableName and function names. If creation fails, inspect CloudFormation stack events before changing permissions or retrying.

## Send and inspect

Copy InputQueueUrl from the output into INPUT_QUEUE_URL below. Send event-1 first, then event-2 only after the table state shows version 1. This avoids deliberately causing an out-of-order version gap.

```bash
aws sqs send-message --queue-url INPUT_QUEUE_URL --message-body file://scenarios/{folder}/event-1.json --region YOUR_REGION --profile YOUR_PROFILE
aws dynamodb get-item --table-name TABLE_NAME --key file://scenarios/{folder}/state-key.json --consistent-read --region YOUR_REGION --profile YOUR_PROFILE
```

Replace TABLE_NAME from stack output. Expected state: version 1, status {statuses[0]}, country IN. Re-send event-1: state and accepted outbox intent should not multiply. The relay can still publish a duplicate after a publication/deletion interruption; downstream consumers must deduplicate.

```bash
aws sqs send-message --queue-url INPUT_QUEUE_URL --message-body file://scenarios/{folder}/event-2.json --region YOUR_REGION --profile YOUR_PROFILE
aws sqs receive-message --queue-url OUTPUT_QUEUE_URL --max-number-of-messages 10 --wait-time-seconds 20 --region YOUR_REGION --profile YOUR_PROFILE
```

OUTPUT_QUEUE_URL comes from the stack. Allow the scheduled relay to run; receiving an empty response once does not prove failure. Inspect the worker/publisher logs and table outbox items if output is delayed. The output body is an EventBridge envelope whose detail contains the learning event. Receiving it is inspection, not proof that a clinical application consumed it. For the provider example, event-3 demonstrates a correction after version 2 exists.

Malformed or invalid-transition messages are retried and eventually moved to InputDLQ. EventBridge target failures use DeliveryDLQ. The alarm resources have no notification destinations; configure those before operating a real service. No patient notifications, external medical systems, claims decisions or regulatory submissions are performed.

## Cleanup

```bash
aws cloudformation delete-stack --stack-name healthcare-learning-{scenario} --region YOUR_REGION --profile YOUR_PROFILE
aws cloudformation wait stack-delete-complete --stack-name healthcare-learning-{scenario} --region YOUR_REGION --profile YOUR_PROFILE
```

This destroys the learning table and queues. Verify the stack is deleted. Deployment archives in the separately selected S3 artifact bucket remain; delete only this exercise's archives when no stack depends on them. Remove the bucket only if it was dedicated to this exercise and is no longer needed. Never empty a shared bucket as a generic cleanup step.

## Evidence boundary

Local behavior checks, compilation, archive inspection and template linting are recorded separately from a live AWS deployment. Consult the repository validation record for actual results. The scheduled scan is deliberately bounded and is not an unlimited production outbox relay.
''')
print('Prepared',len(SCENARIOS),'independent scenarios')
