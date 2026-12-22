import json,base64,sys,os,datetime
h=sys.argv[1]; kind=sys.argv[2]; os.makedirs(h,exist_ok=True); U="http://127.0.0.1:8099"
b=lambda d: base64.urlsafe_b64encode(json.dumps(d).encode()).decode().rstrip("=")
jwt=b({"alg":"none","typ":"JWT"})+"."+b({"email":"test@example.com","exp":4102444800,"https://api.openai.com/auth":{"chatgpt_plan_type":"plus","chatgpt_user_id":"user-1","chatgpt_account_id":"acc-1"}})+"."+b("s")
if kind=="chatgpt": a={"auth_mode":"chatgpt","OPENAI_API_KEY":None,"tokens":{"id_token":jwt,"access_token":jwt,"refresh_token":"rt","account_id":"acc-1"},"last_refresh":datetime.datetime.utcnow().isoformat()+"Z"}
elif kind=="apikey": a={"auth_mode":"apikey","OPENAI_API_KEY":"sk-test-dummy"}
else: a=None
if a: json.dump(a,open(h+"/auth.json","w"))
open(h+"/config.toml","w").write(f'chatgpt_base_url = "{U}"\nopenai_base_url = "{U}/api/codex"\n[mcp_servers."mein.server"]\ncommand = "does-not-exist-xyz"\n')
