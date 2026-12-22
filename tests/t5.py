from e2e import *
settings(); login("chatgpt"); mode(""); shutil.rmtree(BO+"/conversations",ignore_errors=True); m=M()
def ask(msg="Was denkst du?",by="user",**k): return m.call("tools/call",{"name":"ask_chatgpt","arguments":{"message":msg,"title":"Frage","requested_by":by,**k}})["result"]
info=lambda r:r["_meta"]["bridgeone"]
check("Drei Werkzeuge",[t["name"] for t in m.call("tools/list")["result"]["tools"]]==["ask_chatgpt","create_image","get_result"])
b=hits("images/"); r=ask("Größe des Mondes?"); check("Antwort kommt an","Ä-Antwort Nr. 1 auf: Größe des Mondes?" in txt(r),r); cid=info(r)["conversation_id"]
r=ask("Und die Sonne?",conversation_id=cid); check("Gespraech geht weiter (kennt Vorgeschichte)","Nr. 2 auf: Und die Sonne?" in txt(r) and info(r)["conversation_id"]==cid,txt(r))
r=m.image(conversation_id=cid,title="Sonne"); check("Bild im selben Gespraech",any(c["type"]=="image" for c in r["content"]) and info(r)["conversation_id"]==cid,txt(r))
r=ask("Gut?",conversation_id=cid); check("Nach dem Bild weiterreden","Nr. 4 auf: Gut?" in txt(r),txt(r))
mode("imgtrick"); b=hits("images/"); r=ask("x"); check("Textweg kann keine Bilder erzeugen (Grenze nicht umgehbar)",hits("images/")==b,(hits("images/")-b,txt(r))); mode("")
P=C+"/Projekt"; os.makedirs(P,exist_ok=True); shutil.copy(R+"/fox.png",P+"/foto.png"); open(P+"/geheim.png","w").write("Kontodaten")
r=ask("Was siehst du?",image_paths=[r"C:\Projekt\foto.png"]); check("ChatGPT sieht mein Bild","Bilder: 1" in txt(r),txt(r))
check("Umbenanntes Dokument wird nicht verschickt",ask(image_paths=[r"C:\Projekt\geheim.png"]).get("isError"))
check("Fehlende Datei",ask(image_paths=[r"C:\Projekt\nix.png"]).get("isError"))
import uuid
for x in [str(uuid.uuid4()),"..\\..\\x"]: check("Fremdes Gespraech abgelehnt",ask(conversation_id=x).get("isError"))
settings(AllowAsk=False); check("Von sich aus fragen verboten",ask(by="claude").get("isError")); check("Eigener Wunsch geht",not ask().get("isError"))
settings(AllowCopy=False); check("Bildaustausch verboten",ask(image_paths=[r"C:\Projekt\foto.png"]).get("isError"))
settings(Enabled=False); check("Aus",ask().get("isError")); settings()
mode("limit"); r=ask(); check("Kontingent leer",r.get("isError") and "Kontingent" in txt(r)); mode("")
m.close(); print("ERGEBNIS",fehler or "alles OK"); sys.exit(bool(fehler))
