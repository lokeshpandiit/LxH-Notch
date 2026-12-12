using System.Text.Json;
using LxH.Notch.Models;
using LxH.Notch.Services;

var root = Path.Combine(Path.GetTempPath(), "LxH-Storage-SelfTest-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);

try
{
    var settingsPath = Path.Combine(root, "settings.json");
    AtomicFileStorage.WriteJson(settingsPath, new Probe { Value = 1 });
    AtomicFileStorage.WriteJson(settingsPath, new Probe { Value = 2 });

    File.WriteAllText(settingsPath, "{ broken json");
    var recovered = AtomicFileStorage.ReadJson<Probe>(settingsPath);
    Assert(recovered?.Value == 1, "A corrupt settings file must recover the last valid backup.");
    var repaired = JsonSerializer.Deserialize<Probe>(File.ReadAllText(settingsPath));
    Assert(repaired?.Value == 1, "A recovered settings file must be atomically restored.");
    Assert(Directory.GetFiles(root, "settings.json.corrupt-*").Length == 1, "The damaged settings file must be retained for diagnostics.");

    // A settings upgrade must preserve keys this application version does not know yet.
    var compatibilityPath = Path.Combine(root, "future-settings.json");
    File.WriteAllText(compatibilityPath, """
        {
          "Theme": "Ocean Blue",
          "MusicDanceModeEnabled": true,
          "FutureFeatureEnabled": true,
          "FutureLayout": { "leftWidth": 74, "rightWidth": 91 },
          "FutureItems": ["alpha", "beta"]
        }
        """);
    var compatible = AtomicFileStorage.ReadJson<AppSettings>(compatibilityPath);
    Assert(compatible?.Theme == "Ocean Blue", "Known settings must still load normally.");
    Assert(compatible?.MusicDanceModeEnabled == true, "Current Notch settings must remain compatible.");
    Assert(compatible?.AdditionalSettings?.ContainsKey("FutureFeatureEnabled") == true,
        "Unknown future boolean settings must be retained.");
    AtomicFileStorage.WriteJson(compatibilityPath, compatible!);
    using (var document = JsonDocument.Parse(File.ReadAllText(compatibilityPath)))
    {
        var json = document.RootElement;
        Assert(json.GetProperty("FutureFeatureEnabled").GetBoolean(),
            "A save must not discard unknown future boolean settings.");
        Assert(json.GetProperty("FutureLayout").GetProperty("rightWidth").GetInt32() == 91,
            "A save must retain nested future settings.");
        Assert(json.GetProperty("FutureItems").GetArrayLength() == 2,
            "A save must retain future setting arrays.");
    }

    AtomicFileStorage.DeleteBackup(settingsPath);
    Assert(!File.Exists(settingsPath + ".bak"), "Explicit clear must delete the recoverable backup.");
    Assert(Directory.GetFiles(root, "settings.json.corrupt-*").Length == 0, "Explicit clear must also delete quarantined private data.");

    var listPath = Path.Combine(root, "calendar-events.json");
    AtomicFileStorage.WriteJson(listPath, new List<Probe> { new() { Value = 10 } });
    AtomicFileStorage.WriteJson(listPath, new List<Probe> { new() { Value = 20 } });
    File.WriteAllText(listPath, "[");
    var recoveredList = AtomicFileStorage.ReadJson<List<Probe>>(listPath);
    Assert(recoveredList?.Count == 1 && recoveredList[0].Value == 10, "JSON list data must recover from backup.");

    var notesPath = Path.Combine(root, "notes.txt");
    AtomicFileStorage.WriteAllText(notesPath, "previous note");
    AtomicFileStorage.WriteAllText(notesPath, "latest note");
    Assert(File.ReadAllText(notesPath + ".bak") == "previous note", "Text writes must retain a previous version.");
    Assert(AtomicFileStorage.ReadTextWithBackup(notesPath) == "latest note", "Healthy text must remain unchanged.");

    AtomicFileStorage.DeleteFileAndBackup(notesPath);
    Assert(!File.Exists(notesPath) && !File.Exists(notesPath + ".bak"), "Clear must delete both the active file and its backup.");

    var temps = Directory.GetFiles(root, "*.tmp", SearchOption.TopDirectoryOnly);
    Assert(temps.Length == 0, "Successful writes must clean up temporary files.");
    Console.WriteLine("PASS: atomic writes, corrupt JSON recovery, quarantine, clear and forward-compatible settings round-trip.");
}
finally
{
    try { Directory.Delete(root, recursive: true); } catch { }
}

static void Assert(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

sealed class Probe
{
    public int Value { get; set; }
}
