using System.Text.Json;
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
    Console.WriteLine("PASS: atomic writes, previous-version backups, corrupt JSON recovery, quarantine, restore and safe clear.");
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
