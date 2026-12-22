using System;
using System.IO;
using System.Collections.Concurrent;
using System.Text.Json;
namespace AstralPersonalMod {
 public sealed class UiCacheStatus {public int schema{get;set;}public long owner_id{get;set;}public string phase{get;set;}public long revision{get;set;}public long heartbeat{get;set;}}
 internal static class UiViewCache {
  internal const int Format=1;
  internal static StatsSnapshot ReadSnapshotFile(string path){
   using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
    if(stream.Length>4194304)return null;
    return JsonSerializer.Deserialize<StatsSnapshot>(stream);
   }
  }
  sealed class Cached {internal long Ticks,Length;internal StatsSnapshot Value;}
  static readonly ConcurrentDictionary<string,Cached> memory=new ConcurrentDictionary<string,Cached>();
  internal static StatsSnapshot Peek(string root,long owner,string key){
   if(memory.TryGetValue(Path.Combine(root,"plugin-ui-cache",key+".json"),out var cached)&&
      cached.Value.owner_id==owner&&cached.Value.cache_key==key)return cached.Value;
   return null;
  }
  internal static string Key(long owner,int tab,int mode,int map,int hero,int difficulty,int page,int column,bool descending){return string.Join("-",owner,tab,mode,map,hero,difficulty,page,column,descending?1:0);}
  internal static string CatalogStamp(string root){try{var file=new FileInfo(Path.Combine(root,"plugin-game-catalog.json"));return file.Exists?new DateTimeOffset(file.LastWriteTimeUtc).ToUnixTimeMilliseconds()+":"+file.Length:"";}catch(IOException){return "";}}
  internal static StatsSnapshot Read(string root,long owner,string key){
   try{
    var file=new FileInfo(Path.Combine(root,"plugin-ui-cache",key+".json"));if(!file.Exists||file.Length>4194304)return null;
    if(memory.TryGetValue(file.FullName,out var cached)&&cached.Ticks==file.LastWriteTimeUtc.Ticks&&cached.Length==file.Length&&cached.Value.owner_id==owner&&cached.Value.cache_key==key)return cached.Value;
    var value=ReadSnapshotFile(file.FullName);
    if(value!=null&&value.schema==1&&value.cache_format==Format&&value.owner_id==owner&&value.cache_key==key&&value.rows!=null&&value.columns!=null&&(value.tab==1||value.tab==2||value.tab==4)){
     if(memory.Count>=32)memory.Clear();memory[file.FullName]=new Cached{Ticks=file.LastWriteTimeUtc.Ticks,Length=file.Length,Value=value};
    }
    return value!=null&&value.schema==1&&value.cache_format==Format&&value.owner_id==owner&&value.cache_key==key&&value.rows!=null&&value.columns!=null?value:null;
   }catch(IOException){return null;}catch(JsonException){return null;}
  }
 }
}
