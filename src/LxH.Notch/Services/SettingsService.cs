using System.IO;
using System.Text.Json;
using LxH.Notch.Models;
namespace LxH.Notch.Services;
public sealed class SettingsService
{
 private readonly string _folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LxH","Notch");
 private string FilePath=>Path.Combine(_folder,"settings.json");
 public NotchSettings Load(){try{if(File.Exists(FilePath))return JsonSerializer.Deserialize<NotchSettings>(File.ReadAllText(FilePath))??new();}catch{}return new();}
 public void Save(NotchSettings settings){Directory.CreateDirectory(_folder);File.WriteAllText(FilePath,JsonSerializer.Serialize(settings,new JsonSerializerOptions{WriteIndented=true}));}
}
