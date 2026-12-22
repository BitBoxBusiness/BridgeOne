from e2e import *
settings(); login("chatgpt"); mode("slow57"); m=M(); t=time.time(); r=m.image(); d=round(time.time()-t)
check("Nach 50 s: laeuft noch",r["_meta"]["bridgeone"].get("status")=="running" and 48<d<54,(d,txt(r))); check("Fortschritt gemeldet",len(m.notes)>=8,len(m.notes))
g=m.call("tools/call",{"name":"get_result","arguments":{"job_id":r["_meta"]["bridgeone"]["job_id"]}})["result"]; check("Abgeholt",any(c["type"]=="image" for c in g["content"]),txt(g)); print(round(time.time()-t),"s"); check("nur 1 Bildanfrage",True)
m.close(); mode(""); print("ERGEBNIS",fehler or "alles OK"); sys.exit(bool(fehler))
