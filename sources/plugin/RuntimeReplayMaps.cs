using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
namespace AstralPersonalMod {
 internal sealed class RuntimeReplayMaps {
  internal sealed class Node {public int node_id{get;set;}public float x{get;set;}public float y{get;set;}public int[] neighbors{get;set;}}
  internal sealed class Layout {public int map_id{get;set;}public int map_data_id{get;set;}public Node[] nodes{get;set;}}
  internal sealed class Cache {public int schema{get;set;}public string source{get;set;}public bool complete{get;set;}public string game_version{get;set;}public List<Layout> layouts{get;set;}}
  Cache cache;float next;string done;int attempts;bool initialized;
  static bool Valid(Layout layout){
   if(layout?.nodes==null||layout.nodes.Length==0||layout.nodes.Length>2000||layout.map_data_id<0)return false;
   var ids=new HashSet<int>();foreach(var n in layout.nodes)if(n.node_id<0||!ids.Add(n.node_id)||float.IsNaN(n.x)||float.IsInfinity(n.x)||float.IsNaN(n.y)||float.IsInfinity(n.y))return false;
   foreach(var n in layout.nodes)foreach(int neighbor in n.neighbors??Array.Empty<int>())if(!ids.Contains(neighbor))return false;
   return true;
  }
  void Save(){string path=Path.Combine(Plugin.Instance.DataDir,"plugin-replay-maps.json");File.WriteAllText(path+".part",JsonSerializer.Serialize(cache));File.Move(path+".part",path,true);}
  void Initialize(){
   cache=new Cache{schema=1,source="live_scene_replay_layouts",complete=true,game_version=Application.version,layouts=new List<Layout>()};
   string path=Path.Combine(Plugin.Instance.DataDir,"plugin-replay-maps.json");
   try{if(File.Exists(path)&&new FileInfo(path).Length<=4194304){var old=JsonSerializer.Deserialize<Cache>(File.ReadAllText(path));if(old?.schema==1&&old.complete&&old.source==cache.source&&old.game_version==Application.version&&old.layouts!=null)foreach(var layout in old.layouts)if(Valid(layout))cache.layouts.Add(layout);}}catch(JsonException error){RuntimeDiagnostics.Error("catalog.replay_map_cache",error);}
   string seed=Path.Combine(Path.GetDirectoryName(typeof(RuntimeReplayMaps).Assembly.Location),"metadata","replay-map-layouts.json");bool changed=false;
   if(File.Exists(seed)&&new FileInfo(seed).Length<=4194304){var bundled=JsonSerializer.Deserialize<Cache>(File.ReadAllText(seed));if(bundled?.schema==1&&bundled.complete&&bundled.source=="bundled_game_scene_coordinates"&&bundled.game_version==Application.version&&bundled.layouts!=null)foreach(var layout in bundled.layouts)if(Valid(layout)&&!cache.layouts.Exists(v=>v.map_data_id==layout.map_data_id&&v.map_id==layout.map_id)){cache.layouts.Add(layout);changed=true;}}
   if(changed)Save();
  }
  internal void Update(){
   float now=Time.realtimeSinceStartup;if(now<next||ProfileStatsUI.AccountId<=0)return;next=now+4;
   try{
    if(!initialized){Initialize();initialized=true;}
    var manager=NativeUI.Static("GameLogic.GameLogicManager","inst");var local=NativeUI.Get(NativeUI.Get(NativeUI.Get(manager,"room"),"roomController"),"localRoom");
    if(local==null||NativeUI.Long(local,"State")!=25)return;var room=NativeUI.Get(local,"info");if(room==null)return;
    int map=(int)NativeUI.Long(room,"MapId"),data=(int)NativeUI.Long(room,"MapDataId");string stamp=NativeUI.Long(room,"StartTime")+"/"+map+"/"+data;
    if(stamp==done)return;if(stamp!=lastAttempt){lastAttempt=stamp;attempts=0;}if(++attempts>12)return;
    var lands=NativeUI.Get(room,"Lands");var dict=NativeUI.Get(NativeUI.Static("Core.Unit.LandManager","inst"),"NodeDict");int count=(int)NativeUI.Long(lands,"Count");
    if(count<=0||count>2000||dict==null||NativeUI.Long(dict,"Count")!=count)return;
    var nodes=new List<Node>();var e=NativeUI.Call(lands,"GetEnumerator");
    while(NativeValue.Boolean(NativeUI.Call(e,"MoveNext"))){
     var pair=NativeUI.Get(e,"Current");int id=(int)NativeUI.Long(pair,"Key");if(!NativeValue.Boolean(NativeUI.Call(dict,"ContainsKey",id)))return;
     var land=NativeUI.Call(dict,"get_Item",id);if(NativeUI.Long(land,"Id")!=id)return;
     var position=NativeUI.Get(NativeUI.Get(land,"transform"),"position");if(position==null)return;
     var list=NativeUI.Get(NativeUI.Get(land,"nodeInfo"),"neighborLandIds");var neighbors=new List<int>();int n=(int)NativeUI.Long(list,"Count");
     if(n<0||n>count)return;for(int i=0;i<n;i++)neighbors.Add((int)NativeValue.Integer(NativeUI.Call(list,"get_Item",i)));
     nodes.Add(new Node{node_id=id,x=NativeUI.Float(position,"x"),y=-NativeUI.Float(position,"z"),neighbors=neighbors.ToArray()});
    }
    var layout=new Layout{map_id=map,map_data_id=data,nodes=nodes.ToArray()};if(!Valid(layout)||nodes.Count!=count)return;
    cache.layouts.RemoveAll(v=>v.map_id==map&&v.map_data_id==data);cache.layouts.Add(layout);Save();done=stamp;
    RuntimeDiagnostics.Event("replay_map_cached","map="+map+" data="+data+" nodes="+count);
   }catch(Exception error){RuntimeDiagnostics.Error("catalog.replay_map",error);next=now+15;}
  }
  string lastAttempt;
 }
}
