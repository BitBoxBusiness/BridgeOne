# Übergabe an eine lokale Claude-Sitzung

BridgeOne verbindet die Claude-Desktop-App per MCP mit ChatGPT, über das offizielle Codex-Programm und das Abo des Nutzers. Der Nutzer ist kein Programmierer: kurz und auf Deutsch erklären, keine PowerShell-Befehle von ihm verlangen.

**Regeln:** nur Abo-Login, keine API-Keys, keine Extrakosten, höchstens 5 automatische Bilder pro Aufgabe, keine Passwörter speichern, andere Claude-Verbindungen nie verändern, nichts als funktionierend melden, was nicht getestet ist.

**Stand:** Unter Linux/Wine mit echtem Codex 0.179.0 und nachgestelltem ChatGPT und Claude getestet. Offen auf dem echten PC: Anmeldung, Verbindung mit Claude, Bild und Antwort im Chat, Sichtbarkeit der Gespräche in der ChatGPT-App, Websuche, Ausschalten.

**Wunsch des Nutzers:** Claude und ChatGPT sollen miteinander reden, und Claude soll BridgeOne von sich aus nutzen. Dafür wurden Anweisung und Beschreibung in `src/McpServer.cs` geschärft (seit 22.12.2026 auf dem PC installiert, wirkt erst nach Neustart von Claude).

**Echter PC, 22.12.2026:** Codex-Download, Anmeldung, Verbindung mit Claude, Antwort, Weiterreden, Austausch über mehrere Runden, Websuche und Bild klappen mit dem installierten 1.0.0. Offen: Ausschalten, Sichtbarkeit in der ChatGPT-App, Nutzung ohne Aufforderung in einem neuen Chat. Neuere Store-Versionen von Claude lesen `%LOCALAPPDATA%\Claude-Data\<paketname>\claude_desktop_config.json`; das installierte BridgeOne 1.0.0 kennt diesen Ort nicht, „Verbinde …“ wartet dann vergeblich. In `src/ClaudeApp.cs` behoben und getestet, aber Setup.exe ist noch nicht neu gebaut. Auf diesem PC wurde der Eintrag von Hand ergänzt (Sicherung daneben: `.vor-bridgeone`). Am 22.12.2026 wurde dort nur `BridgeOne.dll` durch den neuen Stand ersetzt (Versionsnummer weiterhin 1.0.0; MCP-Start und Fenster geprüft). Alte Datei: `Sicherung\BridgeOne-alt-1.0.0.dll`, zusätzlich `BridgeOne.dll.alt` im Installationsordner. Start über Verknüpfung oder Doppelklick scheiterte still (Exit 0x80008081), weil `build.sh` die `BridgeOne.deps.json` löschte. Jetzt erzeugt `installer/deps.py` sie; auf dem PC nachgelegt. `build.sh` ist damit noch nicht gelaufen, das alte Setup.exe hat den Fehler noch.

**Neues Aussehen, 22.12.2026:** Hängebrücke als Kopfbild, Schalter statt rundem Knopf, neue Farben (`BridgeView.cs`, `Ui.cs`, `MainWindow.cs`). Installiert und geprüft. Alte Fassung: `Sicherung/Aussehen-alt/`.

**Gespräche in der ChatGPT-App, 22.12.2026 (installiert, DLL-SHA256 1657806e…):** Claude gibt `project` mit, jedes Projekt hat genau ein Codex-Gespräch „BridgeOne: <Projekt>“.
- `Projects.cs`: Zuordnung in `.bridgeone/projects.json`, Sperren (`Gate`) über Prozesse hinweg. Ohne `project` zählt die `conversation_id`.
- `ChatGptApp.cs`: öffnet nach dem Auftrag einmal `codex://threads/<id>`. Die App holt sich dabei selbst den Vordergrund; BridgeOne wartet auf eine Tipppause und holt das vorherige Fenster zurück (Aufblitzen etwa 0,1 s).
- `Conversation.cs`: Hat die App das Gespräch offen, sperrt sie es („already has an active writer“), auch noch lange nach dem Wegklicken. Seit 1.1 geht es dann in einer Kopie mit ganzem Verlauf weiter (`thread/fork`), siehe unten.
- Schalter „Chats in ChatGPT anzeigen“ (`Settings.ShowChats`, Standard an, wird sofort gespeichert). Aus: nichts öffnet sich, neue Gespräche werden offiziell archiviert und zum Fortsetzen kurz zurückgeholt.
- Gelöscht oder vom Nutzer archiviert: still ein neues Gespräch.
- Getestet mit der installierten Version, Bilder in `Bildschirmfotos-Test/`. Vorige DLL: `Sicherung/BridgeOne-vor-Projektgespraechen.dll`, voriger Quelltext: `Sicherung/Quelle-vor-Projektgespraechen/`.

**Version 1.1.0, 22.12.2026 (installiert, DLL-SHA256 0464a6f2…, `out/Setup.exe` SHA256 ac7508b0…):**
- **Keine Aufträge mehr in der App.** In einem von der App geführten Gespräch hatte ChatGPT die Werkzeuge der App, darunter Seiten freigeben, Chats löschen, Automationen, ElevenLabs und PC-Steuerung (Liste geprüft, nichts davon benutzt). `thread/queue/add` nimmt keine Einschränkungen an. Deshalb Kopie: dort fehlen diese Werkzeuge (geprüft). Das alte Gespräch heißt „(früher)“ und wird bei einem späteren Auftrag archiviert, sobald die App es freigibt und der Nutzer dort nichts geschrieben hat (`Known.Next`, `Known.LastTurn`, `ArchiveReplaced`).
- **Öffnen erst nach 15 s Ruhe** (`ChatGptApp.Quiet`), damit eine Serie von Aufträgen nur eine Kopie braucht.
- **Fenster:** „Nicht verbunden“ erst nach zwei Prüfungen, weil die Claude-Einstellungen kurz nicht lesbar sein können. Das BridgeOne-Fenster ging in den Tests mit je 5 Aufträgen nie zu.
- **Deinstallieren** fragt, ob auch `.bridgeone` gelöscht werden soll (Standard und `/S`: behalten). Der Claude-Eintrag wird entfernt, nach einer Neuinstallation „Neu verbinden“ klicken.
- **Bauen unter Windows:** `build-windows.sh` (nimmt die .NET-Dateien aus der installierten Version, lädt nichts). `build.sh` für Linux ist angepasst, aber nicht gelaufen.
- Setup nie aus der Claude-Umgebung heraus direkt starten, sonst leitet Windows Schreibzugriffe um; über den Desktop starten.
- Vorige Fassung: `Sicherung/BridgeOne-vor-1.1.dll`, `Sicherung/Quelle-1.0-Projektgespraeche/`.

**Version 1.2.0, 23.12.2026 (installiert, DLL-SHA256 cce9b56f…, `out/Setup.exe` SHA256 9f3b5a6a…):**
- **Mehrere ChatGPT-Konten** (`Accounts.cs`, `.bridgeone/accounts.json`). Hauptkonto = Id "", normaler Codex-Login. Jedes weitere hat einen eigenen `CODEX_HOME` unter `.bridgeone/accounts/<id>/`. Das Projekt bestimmt das Konto (`Projects.SetAccount`), `Kept` merkt Gespräche anderer Konten. Claude kann das Konto nicht wählen.
- **Bewusst kein automatischer Wechsel bei leerem Kontingent:** OpenAIs Nutzungsbedingungen verbieten, Limits zu umgehen. Mehrere Claude-Konten kann BridgeOne nicht umschalten, das geht nur in der Claude-App.
- **Limit-Anzeige** im Fenster (`account/rateLimits/read`, alle 5 Minuten bei sichtbarem Fenster).
- **Aussehen nach Apples Regeln:** `Ui.cs`, `BridgeView.cs`, `MainWindow.cs`; hell, dunkel, Kontrastmodus.
- Getestet: Kontenlogik, Fensterseiten hell und dunkel, Anmeldung starten/abbrechen, Konto entfernen, Meldung bei nicht angemeldetem Konto, Aufträge im Hauptkonto, Drüberinstallieren. **Offen:** Anmeldung und Aufträge mit einem echten zweiten Konto, Kontrastmodus.
- Vorige Fassung: `Sicherung/BridgeOne-1.1.dll`, `Sicherung/Setup-1.1.exe`, `Sicherung/Quelle-1.1/`.

**Version 1.4.0, 23.12.2026 (installiert, DLL-SHA256 a7b091c4…, `out/Setup.exe` SHA256 da8ee7f6…):**
- **Echte Logos** (Wunsch des Nutzers): `src/AppLogo.cs` holt sie zur Laufzeit aus den installierten Apps Claude und ChatGPT (`IShellItemImageFactory`, `shell:AppsFolder`). BridgeOne liefert keine fremden Logos mit. Fehlt eine App, erscheint die alte Sprechblase. Das ChatGPT-Zeichen ist freistehend und bekommt eine schwarze Kachel.
- Vorige Fassung: `Sicherung/BridgeOne-1.3.dll`, `Sicherung/Setup-1.3.exe`, `Sicherung/Quelle-1.3/`.

**Version 1.3.0, 23.12.2026 (DLL-SHA256 17d3089a…, `out/Setup.exe` SHA256 e916382b…):**
- **Glas-Look nach dem Vorbild von Liquid Glass** (Wunsch des Nutzers): Windows-Acryl hinter dem Fenster (`DwmSetWindowAttribute` 38), darüber `Ui.Backdrop` mit Farblicht, Glasflächen (`Card`), Lichtkanten (`Rim`), Kapselknöpfe. Echte Lichtbrechung gibt es nur in Apples eigenen Programmen. `Ui.Glass` ist aus ohne Windows-Transparenzeffekte und im Kontrastmodus, dann deckende Flächen wie in 1.2 (nicht getestet).
- Vorige Fassung: `Sicherung/BridgeOne-1.2.dll`, `Sicherung/Setup-1.2.exe`, `Sicherung/Quelle-1.2/`.
- GitHub: Quellcode auf `main`, Setup.exe im Zweig `download` (ohne Verlauf, per Git hochgeladen), von README und Release verlinkt.
- Bildschirmaufnahmen nur mit PrintWindow (`cap.ps1`), sonst geraten fremde Fenster ins Bild.

**Aufbau (`src/`):** `McpServer.cs` Werkzeuge für Claude (`BridgeOne.exe --mcp`), `Jobs.cs` Aufträge und Grenzen, `Conversation.cs` und `CodexClient.cs` Codex app-server, `ClaudeApp.cs` Eintrag in `claude_desktop_config.json` (normale und Store-Version), `CodexDownload.cs` Codex beim ersten Start laden, `MainWindow.cs`, `Ui.cs`, `BridgeView.cs` Fenster, `viewer.html` Bildanzeige im Chat.

**Bauen:** `build.sh` läuft unter Linux (dotnet-sdk-10.0, nsis). Die Tests in `tests/` erwarten die Wine-Umgebung der Cloud-Sitzung und laufen nicht direkt unter Windows.

**Daten des Programms:** `%USERPROFILE%\.bridgeone`, Installation in `%LOCALAPPDATA%\Programs\BridgeOne`.
