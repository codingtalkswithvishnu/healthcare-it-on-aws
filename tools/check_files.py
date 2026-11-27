from pathlib import Path
import json,zipfile
r=Path(__file__).resolve().parents[1]
for p in sorted((r/'scenarios').glob('*/template.json')):
 j=json.loads(p.read_text());assert j['Parameters']['CodeBucket']['Type']=='String'
 assert j['Resources']['Worker']['Properties']['Runtime']=='provided.al2023'
 assert j['Resources']['InputMapping']['Properties']['FunctionResponseTypes']==['ReportBatchItemFailures']
 for fixture in p.parent.glob('event-*.json'):
  e=json.loads(fixture.read_text());assert e['source']=='learning.'+e['scenario']
 print('PASS',p.parent.name,'template structure and fixtures')
with zipfile.ZipFile(r/'artifacts/lambda.zip') as z:
 names=z.namelist()
 for name in ['bootstrap','Healthcare.Lambda','Healthcare.Lambda.runtimeconfig.json']:
  assert name in names,name
  if name in ['bootstrap','Healthcare.Lambda']:assert (z.getinfo(name).external_attr>>16)&0o111
 config=json.loads(z.read('Healthcare.Lambda.runtimeconfig.json'));assert config['runtimeOptions']['tfm']=='net11.0'
 print('PASS self-contained archive, .NET target and executable modes')
