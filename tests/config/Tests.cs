using System.Text.Json.Nodes;
using BridgeOne;
var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
var classic = Path.Combine(roaming, "Claude", "claude_desktop_config.json");
var package = Path.Combine(local, "Packages", "Claude_test123");
var store = Path.Combine(package, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json");
var failed = 0;
void Check(string name, bool ok) { Console.WriteLine((ok ? "OK   " : "FEHLER ") + name); if (!ok) failed++; }
void Reset(bool msix) { File.Delete(classic); if (Directory.Exists(package)) Directory.Delete(package, true); if (msix) Directory.CreateDirectory(Path.GetDirectoryName(store)!); }
const string other = """{"mcpServers":{"x":{"command":"a","env":{"T":"1"}}},"preferences":{"a":1.50}}""";
bool Has(string f, string key) => JsonNode.Parse(File.ReadAllText(f))!["mcpServers"]?[key] is not null;

Reset(false); ClaudeApp.Connect(); Check("Keine Datei: neu angelegt", Has(classic, "bridgeone") && ClaudeApp.IsConnected);
ClaudeApp.Disconnect(); Check("Ausgetragen", !ClaudeApp.IsConnected);
Reset(true); File.WriteAllText(classic, other); ClaudeApp.Connect();
Check("Store + normale Datei: keine verdeckende zweite Datei", !File.Exists(store) && Has(classic, "bridgeone") && Has(classic, "x"));
Reset(true); File.WriteAllText(store, other); ClaudeApp.Connect(); Check("Store-Datei wird benutzt", Has(store, "bridgeone") && Has(store, "x") && !File.Exists(classic));
Reset(true); File.WriteAllText(store, other); File.WriteAllText(classic, "{}"); ClaudeApp.Connect(); Check("Beide vorhanden: beide eingetragen", Has(store, "bridgeone") && Has(classic, "bridgeone") && ClaudeApp.IsConnected);
var once = File.ReadAllText(store); ClaudeApp.Connect(); Check("Zweimal verbinden aendert nichts", once == File.ReadAllText(store));
ClaudeApp.Disconnect(); Check("Austragen laesst andere stehen", JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(store)), JsonNode.Parse(other)));
foreach (var bad in new[] { "{ kaputt", "[1]", """{"mcpServers":[]}""", """{"a":1,"a":2}""" })
{
    Reset(false); File.WriteAllText(classic, bad); var threw = false;
    try { ClaudeApp.Connect(); } catch (BridgeException) { threw = true; }
    Check("Beschaedigt, nichts geaendert: " + bad, threw && File.ReadAllText(classic) == bad);
}
Reset(true); File.WriteAllText(classic, other); File.WriteAllText(store, "{ kaputt"); try { ClaudeApp.Connect(); } catch (BridgeException) { }
Check("Eine von zwei kaputt: gar nichts geaendert", File.ReadAllText(classic) == other);
Reset(false); File.WriteAllText(classic, ""); ClaudeApp.Connect(); Check("Leere Datei", Has(classic, "bridgeone"));
Reset(false); Check("Keine Temp-Reste", Directory.GetFiles(Path.GetDirectoryName(classic)!, "*.tmp").Length == 0);
Console.WriteLine(failed == 0 ? "ERGEBNIS alles OK" : $"ERGEBNIS {failed} Fehler"); return failed;
