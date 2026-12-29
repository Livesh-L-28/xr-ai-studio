"""Independent copied-package Unity acceptance against owned actual cross-encoder HTTP service."""
from pathlib import Path
import argparse
import hashlib
import importlib.util
import json
import os
import secrets
import shutil
import socket
import subprocess
import sys
import time
import urllib.request
import xml.etree.ElementTree as ET

ROOT=Path(__file__).resolve().parents[2]
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--output',type=Path,default=ROOT/'ReleaseValidation/current/RerankUnityAcceptance')
OUT=parser.parse_args().output.resolve()
if OUT.exists(): raise RuntimeError('Use a new output directory; preserve existing evidence.')
spec=importlib.util.spec_from_file_location('release_validation',ROOT/'Tools/release_validation.py')
validation=importlib.util.module_from_spec(spec)
spec.loader.exec_module(validation)
validation.OUT=OUT
validation.package()
validation.init_project()
project=OUT/'CleanUnityProject'
testdir=project/'Assets/RerankAcceptance'
testdir.mkdir(parents=True)
fixture=Path(__file__).with_name('RerankRuntimeAcceptance.cs')
shutil.copyfile(fixture,testdir/fixture.name)
(testdir/'RerankAcceptance.asmdef').write_text(json.dumps({'name':'XRAI.RerankAcceptance','references':['XRAI.Toolkit.Runtime','UnityEngine.TestRunner','UnityEditor.TestRunner'],
    'includePlatforms':['Editor'],'defineConstraints':['UNITY_INCLUDE_TESTS'],'overrideReferences':True,'precompiledReferences':['nunit.framework.dll'],'autoReferenced':False}),encoding='utf-8')
evidence=OUT/'evidence'
evidence.mkdir()
with socket.socket() as listener:
    listener.bind(('127.0.0.1',0))
    port=listener.getsockname()[1]
endpoint='http://127.0.0.1:'+str(port)
environment=dict(os.environ,XRAI_RERANK_TOKEN=secrets.token_urlsafe(40),XRAI_RERANK_MODEL_DIR=str(ROOT/'Services/.rerank-model'),XRAI_RERANK_TEST_ENDPOINT=endpoint)
log=(evidence/'service.log').open('w',encoding='utf-8')
service=subprocess.Popen([str(ROOT/'Services/.venv-rerank/Scripts/python.exe'),'-m','uvicorn','xrai_rerank_service:app','--host','127.0.0.1','--port',str(port),'--no-access-log'],
    cwd=ROOT/'Services',env=environment,stdout=log,stderr=subprocess.STDOUT,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
record={'production_ready':False,'scope':'actual authenticated CPU cross-encoder through shipped Unity client and configured retrieval pipeline',
    'packages':json.loads((OUT/'package-manifest.json').read_text())['packages'],
    'fixture_sha256':hashlib.sha256(fixture.read_bytes()).hexdigest(),
    'service_sha256':hashlib.sha256((ROOT/'Services/xrai_rerank_service.py').read_bytes()).hexdigest()}
try:
    for attempt in range(150):
        if service.poll() is not None: raise RuntimeError('Owned service failed to start.')
        try:
            with urllib.request.urlopen(endpoint+'/health',timeout=1) as response:
                if response.status==200: break
        except Exception: time.sleep(.1)
    else: raise RuntimeError('Owned service did not become healthy.')
    args=[r'C:\Program Files\Unity\Hub\Editor\6000.3.5f2\Editor\Unity.exe','-batchmode','-projectPath',str(project),'-runTests','-testPlatform','EditMode',
          '-testFilter','XRAI.RerankAcceptance','-testResults',str(evidence/'results.xml'),'-logFile',str(evidence/'Unity.log')]
    start=time.monotonic()
    run=subprocess.run(args,env=environment,cwd=ROOT,timeout=600,creationflags=getattr(subprocess,'CREATE_NO_WINDOW',0))
    record['exit_code']=run.returncode
    if not (evidence/'results.xml').is_file(): raise RuntimeError('Unity produced no results; inspect preserved compilation log.')
    result=ET.parse(evidence/'results.xml').getroot()
    record['tests']={key:result.attrib.get(key) for key in ('total','passed','failed','skipped','duration')}
    if run.returncode!=0 or result.attrib.get('passed')!='1' or result.attrib.get('failed')!='0' or result.attrib.get('skipped')!='0':
        raise RuntimeError('Actual Unity reranker acceptance failed; inspect preserved XML/log.')
    record['elapsed_seconds']=round(time.monotonic()-start,3)
    record['result']='PASSED'
except Exception as error:
    record['result']='FAILED'
    record['error_type']=type(error).__name__
    raise
finally:
    if service.poll() is None:
        service.terminate()
        try: service.wait(timeout=10)
        except subprocess.TimeoutExpired: service.kill(); service.wait(timeout=5)
    log.close()
    (evidence/'acceptance.json').write_text(json.dumps(record,indent=2)+'\n',encoding='utf-8')
    print(json.dumps(record,indent=2))
