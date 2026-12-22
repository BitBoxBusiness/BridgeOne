"""End-to-End: echtes BridgeOne.exe --mcp + echtes codex.exe unter Wine, ChatGPT-Server nachgestellt."""
import subprocess,json,threading,queue,os,sys,time,shutil,base64,glob,re
R=os.path.dirname(os.path.abspath(__file__)); S=os.path.dirname(R); C=S+"/wp/drive_c"; HOME=C+"/users/root"; BO=HOME+"/.bridgeone"
def mode(m): open(R+"/mode","w").write(m)
def settings(**k): os.makedirs(BO,exist_ok=True); json.dump({"Enabled":True,"AllowAutomatic":True,"MaxAutomatic":5,"AllowCopy":True,"AllowAsk":True,"SetupDone":True,**k},open(BO+"/settings.json","w"))
def login(kind):
    shutil.rmtree(C+"/ch",ignore_errors=True); subprocess.run([sys.executable,"-W","ignore",R+"/mkhome.py",C+"/ch",kind],check=True); shutil.copy(S+"/t/ch1/installation_id",C+"/ch")
def hits(path): return sum(path in json.loads(l)["p"] for l in open(R+"/requests.log"))
class M:
    def __init__(s,extra=""):
        env=dict(os.environ,WENV=r"CODEX_HOME=C:\ch OPENAI_API_KEY=sk-darf-nie-benutzt-werden "+extra)
        s.p=subprocess.Popen([R+"/w.sh",os.environ.get("EXE",S+"/stage/BridgeOne.exe"),"--mcp"],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,text=True,encoding="utf8",env=env)
        s.q=queue.Queue(); s.n=0; s.notes=[]; s.got={}
        threading.Thread(target=lambda:[s.q.put(json.loads(l)) for l in s.p.stdout],daemon=True).start()
        s.init=s.call("initialize",{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"claude-ai","version":"0.1.0"}})
        s.send({"method":"notifications/initialized"})
    def send(s,o): s.p.stdin.write(json.dumps({"jsonrpc":"2.0",**o})+"\n"); s.p.stdin.flush()
    def start(s,m,p): s.n+=1; s.send({"id":s.n,"method":m,"params":p}); return s.n
    def wait(s,i,t=58):
        end=time.time()+t
        while i not in s.got:
            o=s.q.get(timeout=max(.1,end-time.time()))
            if "method" in o: s.notes.append(o)
            else: s.got[o["id"]]=o
        return s.got.pop(i)
    def call(s,m,p={}): return s.wait(s.start(m,p))
    def image(s,by="user",task="Test",title="Fuchs",**k): return s.call("tools/call",{"name":"create_image","arguments":{"prompt":"ein Fuchs im Wald","title":title,"requested_by":by,"task":task,**k},"_meta":{"progressToken":"t1"}})["result"]
    def close(s): s.p.stdin.close(); s.p.wait(15)
fehler=[]
def check(name,cond,info=""):
    
    if not cond: fehler.append(name)
    print(("OK   " if cond else "FEHLER ")+name, info if not cond else "",flush=True)
txt=lambda r: "\n".join(c.get("text","") for c in r["content"])
