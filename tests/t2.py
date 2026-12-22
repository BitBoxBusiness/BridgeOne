from e2e import *
def reset(): 
    if os.path.exists(BO+"/limits.json"): os.remove(BO+"/limits.json")
settings(); reset(); login("chatgpt"); m=M()
def fails(name,r,word,reqs=0):
    n=hits("images/generations"); check(name,r.get("isError") and word in txt(r) and n==base+reqs,(txt(r)[:300],n-base))
def b(): 
    global base; base=hits("images/generations")
b(); mode("limit"); fails("Kontingent leer: kein Bild, kein Guthaben",m.image(),"Kontingent")
mode("refuse"); fails("ChatGPT lehnt ab",m.image(),"Dieses Motiv")
mode("imgfail"); r=m.image(); check("Bildfehler gemeldet",r.get("isError"),r); print("  ->",txt(r)[:200])
b(); mode("loop"); r=m.image(); n=hits("images/generations")-base; check("Endlosschleife gestoppt, Bild trotzdem da",any(c["type"]=="image" for c in r["content"]) and n<=2,(n,txt(r)[:300])); print("  Bildanfragen:",n)
mode("slow15"); b(); i=m.start("tools/call",{"name":"create_image","arguments":{"prompt":"x","title":"x","requested_by":"user","task":"t"}}); time.sleep(4); settings(Enabled=False); t=time.time(); r=m.wait(i)["result"]; check("Ausschalten bricht laufenden Auftrag ab",r.get("isError") and "ausgeschaltet" in txt(r) and time.time()-t<9,(txt(r),time.time()-t)); settings()
i=m.start("tools/call",{"name":"create_image","arguments":{"prompt":"x","title":"x","requested_by":"user","task":"t"}}); time.sleep(3); m.send({"method":"notifications/cancelled","params":{"requestId":i}}); time.sleep(1); check("Server lebt noch","result" in m.call("ping"))
# Automatik-Grenze
mode(""); b(); reset(); ids=[m.start("tools/call",{"name":"create_image","arguments":{"prompt":"x","title":f"Auto {k}","requested_by":"claude","task":"Web" if k%2 else "web "}}) for k in range(8)]
rs=[m.wait(i)["result"] for i in ids]; good=[r for r in rs if not r.get("isError")]; check("8 gleichzeitig: genau 5 automatische Bilder",len(good)==5 and hits("images/generations")-base==5,len(good)); print("  ->",txt([r for r in rs if r.get("isError")][0])[:140])
check("Neuer Aufgabenname umgeht Grenze nicht",m.image(by="claude",task="Andere Aufgabe").get("isError"))
check("Eigener Wunsch geht weiter",not m.image().get("isError"))
l=json.load(open(BO+"/limits.json")); [e.update(At="2026-12-21T00:00:00+00:00") for e in l]; json.dump(l,open(BO+"/limits.json","w"))
check("Gleiche Aufgabe am naechsten Tag weiter gesperrt",m.image(by="claude",task="web").get("isError")); check("Neue Aufgabe spaeter erlaubt",not m.image(by="claude",task="neu").get("isError"))
reset(); mode("refuse"); [m.image(by="claude") for _ in range(2)]; check("Fehlschlag verbraucht nichts",json.load(open(BO+"/limits.json"))==[]); mode("")
settings(AllowAutomatic=False); check("Automatik aus",m.image(by="claude").get("isError")); pass
# Kopieren
P=C+"/Projekt"; shutil.rmtree(P,ignore_errors=True); os.makedirs(P); open(P+"/Logo.png","w").write("alt"); settings()
r=m.image(title="Logo",copy_to_folder=r"C:\Projekt"); check("Kopie im Projekt, nichts ueberschrieben",open(P+"/Logo.png").read()=="alt" and os.path.exists(P+"/Logo (2).png"),os.listdir(P))
for f in [r"C:\gibtsnicht",r"..\x",r"\\srv\x",r"C:\windows\system32"]: check("Ordner abgelehnt "+f,m.image(copy_to_folder=f).get("isError"))
settings(AllowCopy=False); check("Kopieren verboten",m.image(copy_to_folder=r"C:\Projekt").get("isError")); settings()
r=m.image(title='CON: "Bö/s" \\ <..>?'); check("Boeser Titel",not r.get("isError"),r); print("  ->",r["_meta"]["bridgeone"].get("path"))
check("Pfadtrick bei job_id",m.call("tools/call",{"name":"get_result","arguments":{"job_id":"job-..\\..\\x"}})["result"].get("isError"))
for a in [{},{"prompt":5},{"prompt":"x","title":"x","requested_by":"evil","task":"t"}]: check("Kaputte Eingabe",m.call("tools/call",{"name":"create_image","arguments":a})["result"].get("isError"))
m.close()
for k,w in [("apikey","API-Key"),("none","nicht mit ChatGPT")]:
    login(k); m=M(); b(); fails("Login "+k,m.image(),w); m.close()
print("ERGEBNIS",fehler or "alles OK"); sys.exit(bool(fehler))
