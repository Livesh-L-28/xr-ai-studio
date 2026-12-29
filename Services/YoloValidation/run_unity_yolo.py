"""Actual authenticated GPU YOLO -> Unity provider -> scene mapping -> Ollama workflow acceptance."""
import argparse, base64, hashlib, importlib.util, json, os
from pathlib import Path
import secrets, shutil, socket, subprocess, sys, threading, time, urllib.request, urllib.error
import xml.etree.ElementTree as ET

def digest(path): return hashlib.sha256(Path(path).read_bytes()).hexdigest()
def save(path,value): Path(path).write_text(json.dumps(value,indent=2)+'\n',encoding='utf-8')
parser=argparse.ArgumentParser(description=__doc__)
parser.add_argument('--repository',type=Path,required=True)
parser.add_argument('--model',type=Path,required=True)
parser.add_argument('--core-package',type=Path,required=True)
parser.add_argument('--output',type=Path,required=True)
args=parser.parse_args()
for key in vars(args): setattr(args,key,getattr(args,key).resolve())
if args.output.exists() and any(args.output.iterdir()): raise ValueError('Preserve previous output; select an empty directory')
args.output.mkdir(parents=True,exist_ok=True)
evidence=args.output/'evidence'; evidence.mkdir()
sys.path.insert(0,str(args.repository))
token=secrets.token_urlsafe(32)
os.environ['XRAI_SERVICE_TOKEN']=token
os.environ['XRAI_YOLO_MODEL']=str(args.model)
from Services import xrai_yolo_service as service
import uvicorn,torch
asset=Path(importlib.util.find_spec('ultralytics').origin).parent/'assets/bus.jpg'
with socket.socket() as probe:
 probe.bind(('127.0.0.1',0)); port=probe.getsockname()[1]
url='http://127.0.0.1:'+str(port)
server=uvicorn.Server(uvicorn.Config(service.app,host='127.0.0.1',port=port,log_level='warning'))
thread=threading.Thread(target=server.run,daemon=True)
record={'result':'FAILED','production_ready':False,'core_package_sha256':digest(args.core_package),'model_sha256':digest(args.model),
 'image_sha256':digest(asset),'service_sha256':digest(service.__file__),'test_source_sha256':digest(Path(__file__).with_name('XraiLiveVisionAcceptanceTests.cs')),
 'torch':torch.__version__,'cuda_available':torch.cuda.is_available(),'physical_camera_tested':False,'xr_device_tested':False}
def request(body=None,authorized=True):
 headers={'Authorization':'Bearer '+token} if authorized else {}
 if body is not None: headers['Content-Type']='application/json'
 req=urllib.request.Request(url+('/health' if body is None else '/vision/yolo'),data=None if body is None else json.dumps(body).encode(),headers=headers)
 try:
  with urllib.request.urlopen(req,timeout=60) as response: return response.status,json.load(response)
 except urllib.error.HTTPError as exc: return exc.code,None
started=time.monotonic(); unity=None
try:
 thread.start()
 deadline=time.monotonic()+30
 while not server.started and time.monotonic()<deadline: time.sleep(.1)
 if not server.started: raise RuntimeError('Owned YOLO HTTP service did not start')
 assert request(authorized=False)[0]==401
 body={'image_base64':base64.b64encode(asset.read_bytes()).decode(),'task':'ObjectDetection','confidence_threshold':.25}
 assert request({'image_base64':'invalid!','task':'ObjectDetection'})[0]==400
 assert request(dict(body,task='Ocr'))[0]==422
 status,detected=request(body)
 assert status==200 and detected['Succeeded']
 assert {'bus','person'}.issubset({item['Label'] for item in detected['Detections']})
 service._SLOT.acquire()
 try: assert request(body)[0]==503
 finally: service._SLOT.release()
 assert request(body)[0]==200
 record['http_boundaries']={'unauthorized':401,'malformed':400,'unsupported_task':422,'busy':503,'recovered':True}
 record['actual_inference']={key:detected[key] for key in ('Device','LatencyMs','PeakVramMb')}
 project=args.output/'UnityProject'
 for folder in ('Assets/LiveVision/Editor','Packages','ProjectSettings','LocalPackages'): (project/folder).mkdir(parents=True,exist_ok=True)
 package=project/'LocalPackages'/args.core_package.name; shutil.copyfile(args.core_package,package)
 (project/'ProjectSettings/ProjectVersion.txt').write_text('m_EditorVersion: 6000.3.5f2\n')
 deps={'com.xrai.toolkit.core':'file:../LocalPackages/'+package.name,'com.unity.test-framework':'1.6.0','com.unity.nuget.newtonsoft-json':'3.2.1','com.unity.ugui':'2.0.0'}
 for name in ('animation','audio','imageconversion','imgui','jsonserialize','ui','uielements','unitywebrequest','unitywebrequestaudio','physics'): deps['com.unity.modules.'+name]='1.0.0'
 save(project/'Packages/manifest.json',{'dependencies':deps,'testables':['com.xrai.toolkit.core']})
 test=Path(__file__).with_name('XraiLiveVisionAcceptanceTests.cs'); shutil.copyfile(test,project/'Assets/LiveVision/Editor'/test.name)
 save(project/'Assets/LiveVision/Editor/XRAI.LiveVision.asmdef',{'name':'XRAI.LiveVision','references':['XRAI.Toolkit.Runtime','UnityEngine.TestRunner','UnityEditor.TestRunner'],'includePlatforms':['Editor'],'overrideReferences':True,'precompiledReferences':['nunit.framework.dll','Newtonsoft.Json.dll'],'autoReferenced':False,'defineConstraints':['UNITY_INCLUDE_TESTS']})
 config=args.output/'vision-config.json'; save(config,{'url':url,'image':str(asset),'evidence':str(evidence)})
 env=os.environ.copy();env.update({'XRAI_LIVE_VISION_CONFIG':str(config),'XRAI_LIVE_VISION_TOKEN':token})
 xml=evidence/'UnityVision.xml'
 command=[r'C:\Program Files\Unity\Hub\Editor\6000.3.5f2\Editor\Unity.exe','-batchmode','-projectPath',str(project),'-runTests','-testPlatform','EditMode','-testFilter','XRAI.LiveVision;XraiVisionCredentialTests','-testResults',str(xml),'-logFile',str(evidence/'UnityVision.log')]
 record['project']=str(project);record['arguments']=command
 with (evidence/'unity-process.log').open('wb') as log:
  unity=subprocess.Popen(command,env=env,stdout=log,stderr=subprocess.STDOUT,creationflags=subprocess.CREATE_NO_WINDOW)
  record['unity_pid']=unity.pid
  record['exit_code']=unity.wait(timeout=600)
 if not xml.exists(): raise RuntimeError('Unity produced no results XML')
 root=ET.parse(xml).getroot();record['tests']={key:root.get(key) for key in ('result','total','passed','failed','skipped','duration')}
 if record['exit_code'] or root.get('result')!='Passed' or root.get('total')!='7' or root.get('skipped')!='0': raise RuntimeError('Actual vision acceptance failed; inspect XML')
 record['result']='PASSED'
except Exception as exc:
 record['error_type']=type(exc).__name__;record['error']=str(exc).replace(token,'[REDACTED]');raise
finally:
 if unity is not None and unity.poll() is None:
  unity.terminate()
  try: unity.wait(timeout=15)
  except subprocess.TimeoutExpired: unity.kill();unity.wait(timeout=10)
 server.should_exit=True;thread.join(timeout=15)
 if thread.is_alive(): record['result']='FAILED';record['cleanup_error']='Owned service did not exit'
 record['elapsed_seconds']=time.monotonic()-started
 save(evidence/'unity-yolo-acceptance.json',record)
 print(json.dumps(record,indent=2))
