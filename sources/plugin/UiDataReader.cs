using System;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;

namespace AstralPersonalMod {
 // Only the Unity thread owns the slot. A worker sees immutable request arguments,
 // never the UI, its mutable snapshot or any Unity / IL2CPP objects.
 internal sealed class UiReadJob<T> where T:class {
  Task<T> task;
  bool discard;
  internal bool Busy=>task!=null;
  internal void Start(Func<T> read){
   if(task!=null)return;
   discard=false;
   task=Task.Run(read);
  }
  // A bounded read already in progress may finish. Never wait on close or queue work behind it.
  internal void Discard(){discard=true;}
  internal bool Take(string phase,out T result){
   result=null;
   if(task==null||!task.IsCompleted)return false;
   var done=task;task=null;
   if(done.IsFaulted){
    var error=done.Exception.GetBaseException();
    if(!discard)RuntimeDiagnostics.Error(phase,error);
    return false;
   }
   if(discard||done.IsCanceled)return false;
   result=done.GetAwaiter().GetResult();
   return result!=null;
  }
 }

 internal sealed class UiSnapshotRead {
  internal long Request;
  internal FileInfo File;
  internal StatsSnapshot Value;
  internal string DetailKey;
  internal double Milliseconds;
  internal long Bytes;
  internal static UiSnapshotRead Load(string root,long request,long ticks,long length,int selected){
   var start=RuntimeDiagnostics.Clock();long bytes=GC.GetAllocatedBytesForCurrentThread();
   var file=new FileInfo(Path.Combine(root,"plugin-ui-snapshot.json"));
   if(!file.Exists||file.Length>4194304||file.LastWriteTimeUtc.Ticks==ticks&&file.Length==length)return null;
   var value=UiViewCache.ReadSnapshotFile(file.FullName);
   // Only compare the selected detail. List responses with a different request ID
   // always differed in the old full-snapshot JSON comparison.
   string key=null;
   if(selected>=0&&value!=null&&value.request_id==request&&value.replay_view==null){
    var game=value.detail_only?value.detail_game:value.details!=null&&selected<value.details.Length?value.details[selected]:null;
    if(game!=null)key=JsonSerializer.Serialize(new {game,value.metric_detail,value.summary,value.pve_summary,value.pvp_summary});
   }
   return new UiSnapshotRead{Request=request,File=file,Value=value,DetailKey=key,
    Milliseconds=(RuntimeDiagnostics.Clock()-start)*1000.0/System.Diagnostics.Stopwatch.Frequency,
    Bytes=GC.GetAllocatedBytesForCurrentThread()-bytes};
  }
 }

 internal sealed class UiStatusRead {
  internal CollectionState Collection;
  internal UiCacheStatus Cache;
  internal string FailureStamp,CatalogStamp;
  internal static T Read<T>(string root,string name,int limit) where T:class {
   try{
    string path=Path.Combine(root,name);
    if(!File.Exists(path))return null;
    using(var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
     return stream.Length<=limit?JsonSerializer.Deserialize<T>(stream):null;
    }
   }catch(IOException){return null;}catch(JsonException){return null;}
  }
  internal static UiStatusRead Load(string root){
   var collection=Read<CollectionState>(root,"plugin-collection-status.json",2097152);
   return new UiStatusRead{Collection=collection,FailureStamp=JsonSerializer.Serialize(collection?.failures??Array.Empty<CollectionFailure>()),
    Cache=Read<UiCacheStatus>(root,"plugin-ui-cache-status.json",4096),CatalogStamp=UiViewCache.CatalogStamp(root)};
  }
 }
}
