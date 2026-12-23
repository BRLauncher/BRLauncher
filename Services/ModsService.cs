using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Gta6Launcher.Models;
namespace Gta6Launcher.Services;
public sealed record ModEntry(string Name,string FullPath,string Folder,bool Enabled,long Size,bool Conflict);
public sealed record ModHashEntry(string Name,string FullPath,bool Enabled,long Size,string Sha256);
public sealed record ModProfile(string Name,DateTime SavedAt,List<string> EnabledMods);
public static class ModsService
{
 private static readonly string[] NativeExts={".dll",".asi"};
 private static readonly HashSet<string> Reserved=new(StringComparer.OrdinalIgnoreCase){"xinput1_4.dll"};
 public static string? MainFolder(LauncherConfig c)=>string.IsNullOrWhiteSpace(c.RuntimeRoot)?null:Path.Combine(c.RuntimeRoot,"mods");
 public static string? ExtraFolder(LauncherConfig c)=>string.IsNullOrWhiteSpace(c.ModsDir)||!Directory.Exists(c.ModsDir)?null:c.ModsDir;
 public static string ProfilesFolder=>Path.Combine(AppPaths.DataDir,"ModProfiles");
 public static List<ModEntry> Scan(LauncherConfig c){var list=new List<ModEntry>();var dirs=new[]{MainFolder(c),ExtraFolder(c)}.Where(x=>x!=null&&Directory.Exists(x)).Select(x=>x!).Distinct(StringComparer.OrdinalIgnoreCase);foreach(var d in dirs){IEnumerable<string> fs;try{fs=Directory.GetFiles(d,"*",SearchOption.TopDirectoryOnly);}catch{continue;}foreach(var f in fs){var n=Path.GetFileName(f);if(Reserved.Contains(n))continue;var(logical,on)=LoadedName(n);if(KindOf(logical)==null)continue;long z=0;try{z=new FileInfo(f).Length;}catch{}list.Add(new(logical,f,d,on,z,false));}}foreach(var g in list.Where(x=>x.Enabled).GroupBy(x=>x.Name,StringComparer.OrdinalIgnoreCase).Where(x=>x.Count()>1))for(int i=0;i<list.Count;i++)if(g.Any(x=>ReferenceEquals(x,list[i])))list[i]=list[i]with{Conflict=true};return list.OrderBy(x=>x.Folder).ThenByDescending(x=>x.Enabled).ThenBy(x=>x.Name).ToList();}
 public static List<ModHashEntry> BuildIntegrity(LauncherConfig c){var r=new List<ModHashEntry>();foreach(var m in Scan(c))try{using var s=File.OpenRead(m.FullPath);using var h=SHA256.Create();r.Add(new(m.Name,AppPaths.ToPortablePath(m.FullPath),m.Enabled,m.Size,Convert.ToHexString(h.ComputeHash(s))));}catch{r.Add(new(m.Name,AppPaths.ToPortablePath(m.FullPath),m.Enabled,m.Size,"ERRO_LEITURA"));}return r;}
 public static string SaveIntegrityReport(LauncherConfig c){Directory.CreateDirectory(AppPaths.DataDir);var p=Path.Combine(AppPaths.DataDir,"mods-manifest-sha256.json");File.WriteAllText(p,JsonSerializer.Serialize(new{generatedAt=DateTime.Now,files=BuildIntegrity(c)},new JsonSerializerOptions{WriteIndented=true}));return p;}
 public static List<string> ListProfiles(){try{if(!Directory.Exists(ProfilesFolder))return new();return Directory.GetFiles(ProfilesFolder,"*.json").Select(Path.GetFileNameWithoutExtension).Where(x=>!string.IsNullOrWhiteSpace(x)).OrderBy(x=>x).ToList()!;}catch{return new();}}
 public static string SaveProfile(LauncherConfig c,string name){name=Safe(name);if(name.Length==0)throw new InvalidOperationException("Informe um nome para o perfil.");Directory.CreateDirectory(ProfilesFolder);var en=Scan(c).Where(x=>x.Enabled).Select(x=>x.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList();var p=Path.Combine(ProfilesFolder,name+".json");File.WriteAllText(p,JsonSerializer.Serialize(new ModProfile(name,DateTime.Now,en),new JsonSerializerOptions{WriteIndented=true}));return p;}
 public static(int Changed,int Failed) ApplyProfile(LauncherConfig c,string name){var p=Path.Combine(ProfilesFolder,Safe(name)+".json");if(!File.Exists(p))return(0,1);var profile=JsonSerializer.Deserialize<ModProfile>(File.ReadAllText(p));if(profile==null)return(0,1);var want=profile.EnabledMods.ToHashSet(StringComparer.OrdinalIgnoreCase);int ch=0,fail=0;foreach(var m in Scan(c)){var on=want.Contains(m.Name);if(m.Enabled!=on){if(SetEnabled(m,on).Ok)ch++;else fail++;}}return(ch,fail);}
 public static(bool Ok,string Error) SetEnabled(ModEntry m,bool enabled){try{if(m.Enabled==enabled)return(true,"");var d=Path.GetDirectoryName(m.FullPath)!;if(enabled){var t=Path.Combine(d,m.Name);if(File.Exists(t))return(false,$"Já existe {m.Name} em {d}.");File.Move(m.FullPath,t);}else File.Move(m.FullPath,m.FullPath+".off");return(true,"");}catch(Exception e){return(false,e.Message);}}
 public static(int Changed,int Failed) SetAll(LauncherConfig c,bool enabled){int ch=0,fail=0;foreach(var m in Scan(c).Where(x=>x.Enabled!=enabled)){if(SetEnabled(m,enabled).Ok)ch++;else fail++;}return(ch,fail);}
 private static string Safe(string n){foreach(var c in Path.GetInvalidFileNameChars())n=n.Replace(c,'_');return n.Trim();}
 private static(string Name,bool Enabled) LoadedName(string n){foreach(var x in new[]{".off",".disabled"})if(n.EndsWith(x,StringComparison.OrdinalIgnoreCase))return(n[..^x.Length],false);return(n,true);}
 private static string? KindOf(string n){var e=Path.GetExtension(n);return NativeExts.FirstOrDefault(x=>x.Equals(e,StringComparison.OrdinalIgnoreCase));}
}
