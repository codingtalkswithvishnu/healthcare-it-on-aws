"""Deploy one explicitly selected scenario. Never runs automatically during tests."""
import argparse
import hashlib
from pathlib import Path
import subprocess
p=argparse.ArgumentParser(description=__doc__)
p.add_argument('scenario',choices=['patient','provider','payer','pharma','medtech'])
p.add_argument('--bucket',required=True,help='Existing private artifact bucket in the selected region')
p.add_argument('--region',required=True)
p.add_argument('--profile',required=True)
p.add_argument('--stack',help='Optional unique stack name')
a=p.parse_args()
r=Path(__file__).resolve().parents[1]
archive=r/'artifacts/lambda.zip'
if not archive.exists():p.error('Run python3 tools/build.py first.')
key='healthcare-learning/'+hashlib.sha256(archive.read_bytes()).hexdigest()+'/lambda.zip'
folder=next((r/'scenarios').glob('*-'+a.scenario))
stack=a.stack or 'healthcare-learning-'+a.scenario
base=['aws','--region',a.region,'--profile',a.profile]
def run(args):subprocess.run(base+args,check=True)
run(['sts','get-caller-identity'])
print('Deploying ONLY',a.scenario,'stack',stack,'in',a.region,flush=True)
print('Artifact:',f's3://{a.bucket}/{key}',flush=True)
run(['s3','cp',str(archive),f's3://{a.bucket}/{key}','--only-show-errors'])
run(['cloudformation','deploy','--template-file',str(folder/'template.json'),'--stack-name',stack,
 '--parameter-overrides','CodeBucket='+a.bucket,'CodeKey='+key,'--capabilities','CAPABILITY_IAM'])
run(['cloudformation','describe-stacks','--stack-name',stack,'--query','Stacks[0].Outputs'])
print('Record the stack, region, profile and artifact key for cleanup. No other scenario was deployed.')
