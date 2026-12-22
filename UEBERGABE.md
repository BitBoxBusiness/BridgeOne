# Übergabe an eine lokale Claude-Sitzung

BridgeOne verbindet die Claude-Desktop-App per MCP mit ChatGPT, über das offizielle Codex-Programm und das Abo des Nutzers. Der Nutzer ist kein Programmierer: kurz und auf Deutsch erklären, keine PowerShell-Befehle von ihm verlangen.

**Regeln:** nur Abo-Login, keine API-Keys, keine Extrakosten, höchstens 5 automatische Bilder pro Aufgabe, keine Passwörter speichern, andere Claude-Verbindungen nie verändern, nichts als funktionierend melden, was nicht getestet ist.

**Stand:** Unter Linux/Wine mit echtem Codex 0.179.0 und nachgestelltem ChatGPT und Claude getestet. Offen auf dem echten PC: Anmeldung, Verbindung mit Claude, Bild und Antwort im Chat, Sichtbarkeit der Gespräche in der ChatGPT-App, Websuche, Ausschalten.

**Aufbau (`src/`):** `McpServer.cs` Werkzeuge für Claude (`BridgeOne.exe --mcp`), `Jobs.cs` Aufträge und Grenzen, `Conversation.cs` und `CodexClient.cs` Codex app-server, `ClaudeApp.cs` Eintrag in `claude_desktop_config.json` (normale und Store-Version), `CodexDownload.cs` Codex beim ersten Start laden, `MainWindow.cs`, `Ui.cs`, `BridgeView.cs` Fenster, `viewer.html` Bildanzeige im Chat.

**Bauen:** `build.sh` läuft unter Linux (dotnet-sdk-10.0, nsis). Die Tests in `tests/` erwarten die Wine-Umgebung der Cloud-Sitzung und laufen nicht direkt unter Windows.

**Daten des Programms:** `%USERPROFILE%\.bridgeone`, Installation in `%LOCALAPPDATA%\Programs\BridgeOne`.

**Offenes Problem:** In den letzten zwei Tests (Wine, Setup mit 41 MB) öffnete sich BridgeOne nach der Installation nicht von selbst (`Exec` in `installer/bridgeone.nsi`). Von Hand gestartet lief es, lud Codex und entpackte es. Ursache unbekannt, die Testumgebung kommt auch in Frage. Zuerst am echten PC prüfen.

**Setup.exe** liegt nicht im Repository, sie entsteht mit `build.sh`.
