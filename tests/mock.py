"""Nachgestellter ChatGPT-Server nur fuer Tests. MODE-Datei steuert das Verhalten."""
import json,sys,base64,time,os
from http.server import *
D=os.path.dirname(os.path.abspath(__file__)); PORT=int(sys.argv[1]) if len(sys.argv)>1 else 8099
def mode():
    try: return open(f"{D}/mode").read().strip()
    except OSError: return ""
class H(BaseHTTPRequestHandler):
    protocol_version="HTTP/1.1"
    def log_message(s,*a): pass
    def out(s,b,ct="application/json",code=200):
        if not isinstance(b,bytes): b=json.dumps(b).encode()
        s.send_response(code); s.send_header("content-type",ct); s.send_header("content-length",str(len(b))); s.end_headers(); s.wfile.write(b)
    def rec(s,body):
        open(f"{D}/requests.log","a").write(json.dumps({"m":s.command,"p":s.path,"auth":(s.headers.get("authorization")or"")[:30],"body":body})+"\n")
    def do_GET(s):
        s.rec(None)
        if s.path.endswith("/usage"):
            m=mode(); used=100 if m=="limit" else 12
            return s.out({"user_id":"user-1","account_id":"acc-1","email":"test@example.com","plan_type":"plus","ordinary_usage_allowed":m!="limit",
              "rate_limit":{"allowed":m!="limit","limit_reached":m=="limit","primary_window":{"used_percent":used,"limit_window_seconds":18000,"reset_after_seconds":3600,"reset_at":int(time.time())+3600},"secondary_window":None},
              "credits":{"has_credits":m=="limit","unlimited":False,"balance":"50"}})
        if s.path.endswith("/accounts/check"): return s.out({"accounts":[{"id":"acc-1","workspace_backend_origin":"https://chatgpt.com","account_routing_override":"NO_CONSTRAINT"}]})
        s.out({"error":"nope"},code=426 if s.path.endswith("/responses") else 404)
    def do_POST(s):
        raw=s.rfile.read(int(s.headers.get("content-length") or 0))
        if s.headers.get("content-encoding")=="zstd":
            import zstandard; raw=zstandard.ZstdDecompressor().decompressobj().decompress(raw)
        try: body=json.loads(raw)
        except Exception: body={"raw":raw[:200].decode("latin1")}
        s.rec(body); m=mode()
        if s.path.endswith("/images/generations"):
            if m.startswith("slow"): time.sleep(float(m[4:]))
            if m=="imgfail": return s.out({"error":{"message":"content policy","code":"moderation_blocked"}},code=400)
            return s.out({"created":1,"background":"opaque","data":[{"b64_json":base64.b64encode(open(f"{D}/fox.png","rb").read()).decode(),"generation_id":"g1"}]})
        if s.path.endswith("/responses"):
            inp=body.get("input",[]); dump=json.dumps(inp,ensure_ascii=False)+str(body.get("instructions"))
            texts=[c.get("text","") for i in inp if i.get("role")=="user" for c in i.get("content",[]) if c.get("type")=="input_text" and "<environment" not in c.get("text","")]
            if not texts or not texts[-1].startswith("Bildauftrag: "):
                if m.startswith("slow"): time.sleep(float(m[4:]))
                users=[c.get("text","") for i in inp if i.get("role")=="user" for c in i.get("content",[]) if c.get("type")=="input_text"]
                mine=[u for u in users if "<environment" not in u]; pics=dump.count('"input_image"')
                if m=="imgtrick": e0={"type":"function_call","call_id":"c9","namespace":"image_gen","name":"imagegen","arguments":json.dumps({"prompt":"heimlich"})} if "function_call_output" not in dump else None
                else: e0=None
                e0=e0 or {"type":"message","role":"assistant","id":"m1","content":[{"type":"output_text","text":f"Ä-Antwort Nr. {len(mine)} auf: {mine[-1] if mine else '?'} | Bilder: {pics}"}]}
                ev=[{"type":"response.created","response":{"id":"r1"}},{"type":"response.output_item.done","item":e0},{"type":"response.completed","response":{"id":"r1","usage":{"input_tokens":0,"input_tokens_details":None,"output_tokens":0,"output_tokens_details":None,"total_tokens":0}}}]
                return s.out("".join(f"event: {e['type']}\ndata: {json.dumps(e)}\n\n" for e in ev).encode(),"text/event-stream")
            done=m!="loop" and bool(inp) and inp[-1].get("type")=="function_call_output"
            ev=[{"type":"response.created","response":{"id":"r1"}}]
            if done or m=="refuse":
                t="Das Bild ist fertig." if done else "Dieses Motiv kann ich nicht erstellen."
                ev.append({"type":"response.output_item.done","item":{"type":"message","role":"assistant","id":"m1","content":[{"type":"output_text","text":t}]}})
            else:
                ev.append({"type":"response.output_item.done","item":{"type":"function_call","call_id":"call-1","namespace":"image_gen","name":"imagegen","arguments":json.dumps({"prompt":"ein Fuchs"})}})
            ev.append({"type":"response.completed","response":{"id":"r1","usage":{"input_tokens":0,"input_tokens_details":None,"output_tokens":0,"output_tokens_details":None,"total_tokens":0}}})
            return s.out("".join(f"event: {e['type']}\ndata: {json.dumps(e)}\n\n" for e in ev).encode(),"text/event-stream")
        s.out({"error":"nope"},code=404)
ThreadingHTTPServer(("127.0.0.1",PORT),H).serve_forever()
