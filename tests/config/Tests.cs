using System.Text.Json.Nodes;
using BridgeOne;
var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
var classic = Path.Combine(roaming, "Claude", "claude_desktop_config.json");
var package = Path.Combine(local, "Packages", "Claude_test123");
var store = Path.Combine(package, "LocalCache", "Roaming", "Claude", "claude_desktop_config.json");
var data = Path.Combine(local, "Claude-Data", "claude_test123");
var current = Path.Combine(data, "claude_desktop_config.json");
// Diese Tests loeschen Claude-Dateien. Auf einem echten Windows-Profil duerfen sie nie laufen, nur unter Wine oder mit umgeleiteten Ordnern.
var wine = System.Runtime.InteropServices.NativeLibrary.TryGetExport(System.Runtime.InteropServices.NativeLibrary.Load("ntdll.dll"), "wine_get_version", out _);
if (!wine && roaming == System.Environment.GetFolderPath(System.Environment.SpecialFolder.ApplicationData))
{ Console.WriteLine("ABBRUCH: echtes Windows-Profil, nichts angefasst."); return 99; }
var failed = 0;
void Check(string name, bool ok) { Console.WriteLine((ok ? "OK   " : "FEHLER ") + name); if (!ok) failed++; }
void Reset(bool msix) { File.Delete(classic); if (Directory.Exists(package)) Directory.Delete(package, true); if (Directory.Exists(data)) Directory.Delete(data, true); if (msix) Directory.CreateDirectory(Path.GetDirectoryName(store)!); }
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
Reset(true); Directory.CreateDirectory(data); File.WriteAllText(current, other); File.WriteAllText(store, other); ClaudeApp.Connect();
Check("Neuer Claude-Ordner: eingetragen, andere bleiben", Has(current, "bridgeone") && Has(current, "x") && Has(store, "bridgeone") && ClaudeApp.IsConnected);
File.WriteAllText(current, other); Check("Nur alte Datei eingetragen gilt nicht als verbunden", !ClaudeApp.IsConnected);
ClaudeApp.Connect(); ClaudeApp.Disconnect(); Check("Neuer Claude-Ordner: ausgetragen", !Has(current, "bridgeone") && Has(current, "x"));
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
