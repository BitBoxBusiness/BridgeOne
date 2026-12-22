from e2e import *
def codex(): return "codex.exe" in subprocess.run(["ps","ax"],capture_output=True,text=True).stdout.replace("[codex.exe] <defunct>","")
settings(); os.path.exists(BO+"/limits.json") and os.remove(BO+"/limits.json"); login("chatgpt"); mode(""); m=M()
r=m.image(title='CON: "Bö/s" \\ <..>?'); check("Boeser Titel",not r.get("isError"),r); print("  ->",r["_meta"]["bridgeone"].get("path"))
settings(MaxAutomatic=99); ids=[m.start("tools/call",{"name":"create_image","arguments":{"prompt":"x","title":f"H {k}","requested_by":"claude","task":"T"}}) for k in range(7)]
check("Handgeaenderte Grenze 99 bleibt 5",sum(not m.wait(i)["result"].get("isError") for i in ids)==5)
mode("slow20"); i=m.start("tools/call",{"name":"create_image","arguments":{"prompt":"x","title":"x","requested_by":"user","task":"t"}}); time.sleep(3); check("Codex laeuft",codex()); m.send({"method":"notifications/cancelled","params":{"requestId":i}}); t=time.time()
while codex() and time.time()-t<18: time.sleep(.5)
check("Abbruch in Claude beendet Codex",not codex()); print("  nach",round(time.time()-t,1),"s")
i=m.start("tools/call",{"name":"create_image","arguments":{"prompt":"x","title":"x","requested_by":"user","task":"t"}}); time.sleep(3); m.p.stdin.close(); t=time.time()
while codex() and time.time()-t<18: time.sleep(.5)
check("Claude geschlossen: Codex endet",not codex()); print("  nach",round(time.time()-t,1),"s"); mode("")
print("ERGEBNIS",fehler or "alles OK"); sys.exit(bool(fehler))
