using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
using IObject=Il2CppSystem.Object;
namespace AstralPersonalMod {
 internal sealed class RuntimeGameCatalog {
  readonly RuntimeReplayMaps replayMaps=new RuntimeReplayMaps();
  readonly RuntimeLandLayouts landLayouts=new RuntimeLandLayouts();
  internal static long Generation{get;private set;}
  static int revision;int seenRevision;
  internal static void Invalidate(){revision++;}
  readonly Dictionary<int,string> propertyKeys=new Dictionary<int,string>();
  bool propertyKeysLoaded;string propertyBindingState;
  static Dictionary<int,int> portraits=new Dictionary<int,int>();
  static Dictionary<int,int> cardTypes=new Dictionary<int,int>();
  internal static int CardType(int id){return cardTypes.TryGetValue(id,out int kind)?kind:0;}
  static Dictionary<int,string> cardImages=new Dictionary<int,string>();
  static Dictionary<int,string> chipImages=new Dictionary<int,string>();
  static Dictionary<int,string> landImages=new Dictionary<int,string>();
  internal static string LandImage(int id){return landImages.TryGetValue(id,out string image)?image:"";}
  static Dictionary<int,string> buffImages=new Dictionary<int,string>();
  internal static string BuffImage(int id){return buffImages.TryGetValue(id,out string image)?image:"";}
  internal static string CardImage(int id){return cardImages.TryGetValue(id,out string image)?image:"";}
  internal static string ChipImage(int id){return chipImages.TryGetValue(id,out string image)?image:"";}
  internal static int PortraitGroup(int hero){return portraits.TryGetValue(hero,out int group)&&group>0?group:hero;}
  sealed class AwardInfo {public string metric{get;set;}public int weight{get;set;}public string description{get;set;}}
  sealed class Entry {
   [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
   public AwardInfo award{get;set;}
   public int? card_type{get;set;}public int id{get;set;}public int name_key{get;set;}public string name{get;set;}public string image{get;set;}public string property_key{get;set;}public string property_key_source{get;set;}public bool? visible{get;set;}public bool? show_zero{get;set;}public int rarity{get;set;}public int portrait_group{get;set;}}
  sealed class Spec {internal string Category,Config,Localization,Id,Name,List;internal bool Rarity,Portrait,Optional;internal Spec(string category,string config,string local,string id="Id",string name="NameID",bool rarity=false,bool portrait=false,string list="Infos",bool optional=false){List=list;Category=category;Config=config;Localization=local;Id=id;Name=name;Rarity=rarity;Portrait=portrait;Optional=optional;}}
  static readonly Spec[] specs={new Spec("cards","Card","STRCard"),new Spec("characters","Character","STRCharacter",portrait:true),new Spec("monsters","Monster","STRMonster",portrait:true),new Spec("maps","Map","STRMap",name:"MapName"),new Spec("chips","Relic","STRRelic",rarity:true),new Spec("modes","GameMode","STRGameMode",id:"MapModeType"),new Spec("difficulties","ChoosingTimeLimit","STRChoosingTimeLimit",id:"GameDifficultyType",name:"DescriptionID",list:"Difficultys"),new Spec("buffs","Buff","STRBuff",name:"NameId",optional:true),new Spec("skills","Skill","STRSkill",optional:true),new Spec("lands","Land","STRLand",id:"LandType",optional:true),new Spec("events","Event","STREvent",optional:true),new Spec("map_events","MapEvent","STRMapEvent",name:"CardID",optional:true),new Spec("buildings","Build","STRBuild",optional:true),new Spec("missions","PVEMission","STRPVEMission",name:"MissionDescID",optional:true),new Spec("achievements","Achieve","STRAchieve",id:"FinishAchieveType",name:"AchievedescId",optional:true)};
  static Entry ReadAward(IObject info,IObject locals,int id,int key){
   string Local(int k)=>k>0&&NativeValue.Boolean(NativeUI.Call(locals,"ContainsKey",k))?NativeUI.Text(NativeUI.Call(NativeUI.Call(locals,"get_Item",k),"GetLocal")):"";
   var kind=NativeUI.Get(info,"FinishAchieveType");
   if(kind==null||!kind.GetIl2CppType().IsEnum)return null;
   string metric=Il2CppSystem.Enum.GetName(kind.GetIl2CppType(),kind);
   if(string.IsNullOrEmpty(metric))return null;
   return new Entry{id=id,name_key=key,name=Local(key),image=NativeUI.Text(NativeUI.Get(info,"AchievePicSettlement")),
    award=new AwardInfo{metric=metric,weight=(int)NativeUI.Long(info,"Weight"),description=Local((int)NativeUI.Long(info,"DescId"))}};
  }
  static string EventImage(IObject info){
   try{return NativeUI.Text(NativeUI.Call(info,"GetImage"));}
   catch(Exception error){RuntimeDiagnostics.Error("catalog.event_image",error);return null;}
  }
  static string MissionTitle(IObject info,string fallback){
   try{
    var type=NativeUI.Type("UI.UIStringType");if(type==null)return fallback;
    var category=Il2CppSystem.Enum.Parse(type,"PVEMission");
    string title=NativeUI.Text(NativeUI.CallStatic("IPVEMissionTargetConfigs","GetTitleByMissionTargetConfigs",info,category));
    return string.IsNullOrWhiteSpace(title)?fallback:title;
   }catch{return fallback;}
  }
  sealed class Source {internal Spec Spec;internal IObject Infos,Locals;internal int Count;internal IObject Cards;internal int CardCount,CardIndex;internal Dictionary<int,int> CardKeys;internal Dictionary<int,string> CardImages;}
  List<Source> sources;Dictionary<string,List<Entry>> output;HashSet<int> ids;int sourceIndex,rowIndex,language;float next;string activeStamp,lastStamp,lastContent;
  bool CapturePlayerPropertyKeys(IObject player){
   var property=NativeUI.Get(player,"Property");var list=NativeUI.Get(property,"propertyBuffDataList");int count=(int)NativeUI.Long(list,"Count");
   if(property==null||list==null||count<=0||count>256)return false;
   foreach(string field in new[]{"CureCount","SalaryCount","MarkCount","CounterCount","ModifyNum","UniqueNum","CrimeNum","EnergyNum"}){
    var value=NativeUI.Get(property,field);if(value==null)continue;
    for(int i=0;i<count;i++){var item=NativeUI.Call(list,"get_Item",i);var linked=NativeUI.Get(item,"property");if(item.Pointer==value.Pointer||(linked!=null&&linked.Pointer==value.Pointer)){int id=(int)NativeUI.Long(item,"buffId");if(id>0)propertyKeys[id]=field;break;}}
   }
   return true;
  }
  string CapturePropertyKeys(){
   if(!propertyKeysLoaded){
    propertyKeysLoaded=true;
    try{string path=Path.Combine(Plugin.Instance.DataDir,"plugin-game-catalog.json");if(File.Exists(path)&&new FileInfo(path).Length<=4194304){using var doc=JsonDocument.Parse(File.ReadAllText(path));var root=doc.RootElement;if(root.GetProperty("source").GetString()=="live_game_configuration"&&root.GetProperty("complete").GetBoolean()&&root.GetProperty("game_version").GetString()==Application.version)foreach(var row in root.GetProperty("catalogs").GetProperty("buffs").EnumerateArray())if(row.TryGetProperty("property_key",out var key)&&key.ValueKind==JsonValueKind.String&&(!row.TryGetProperty("property_key_source",out var origin)||origin.GetString()!="bundled_observed"))propertyKeys[row.GetProperty("id").GetInt32()]=key.GetString();}}
    catch(Exception error){RuntimeDiagnostics.Error("catalog.property_cache",error);}
   }
   try{
    var manager=NativeUI.Static("GameLogic.GameLogicManager","inst");var roomLogic=NativeUI.Get(manager,"room");var controller=NativeUI.Get(roomLogic,"roomController");var room=NativeUI.Get(roomLogic,"curRoomInfo")??NativeUI.Get(controller,"localRoom");
    var players=NativeUI.Get(room,"Players");int count=(int)NativeUI.Long(players,"Count"),scanned=0;
    if(players!=null&&count>0&&count<=64)for(int p=0;p<count;p++){var player=NativeUI.Call(players,"get_Item",p);if(CapturePlayerPropertyKeys(player))scanned++;}
    if(scanned==0){
     var battle=NativeUI.Get(manager,"battle");var active=NativeUI.Get(battle,"PlayerDatas");int n=(int)NativeUI.Long(active,"Count");
     if(active!=null&&n>0&&n<=64)for(int p=0;p<n;p++){var player=NativeUI.Get(NativeUI.Call(active,"get_Item",p),"player");if(CapturePlayerPropertyKeys(player))scanned++;}
    }
    string state="room="+(room!=null?1:0)+" players="+count+" properties="+scanned+" bindings="+propertyKeys.Count;
    if(state!=propertyBindingState){propertyBindingState=state;RuntimeDiagnostics.Event("property_buff_binding_state",state);}
   }catch(Exception error){RuntimeDiagnostics.Error("catalog.property_binding",error);}
   var ids=new List<int>(propertyKeys.Keys);ids.Sort();string stamp="/property-buffs-roster-seed-v1";foreach(int id in ids)stamp+="/"+id+":"+propertyKeys[id];return stamp;
  }
  string Capture(out List<Source> captured,out int lang){
   lang=(int)NativeValue.Integer(NativeUI.Static("Core.GameSettings","languageType"));captured=new List<Source>();string propertyStamp=CapturePropertyKeys();string stamp=propertyStamp+"/"+lang+"/"+Application.version+"/buff-icons-v1/"+revision+"/"+NativeValue.Boolean(NativeUI.Static("Core.GameSettings","angelMode"));
   foreach(var spec in specs){var root=NativeUI.Static("StaticConfigure",spec.Config);var infos=NativeUI.Get(root,spec.List);var localRoot=NativeUI.Static("StaticConfigure",spec.Localization);var locals=NativeUI.Get(localRoot,"LocalDict");int n=(int)NativeUI.Long(infos,"Count"),localCount=(int)NativeUI.Long(locals,"Count");if(infos==null||locals==null||n<=0||n>20000||localCount<=0){if(spec.Optional){stamp+="/optional-unavailable:"+spec.Category;continue;}throw new InvalidDataException("Configuration not ready: "+spec.Config);}var source=new Source{Spec=spec,Infos=infos,Locals=locals,Count=n};
    if(spec.Category=="map_events"){
     source.Cards=NativeUI.Get(root,"MapEventCards");
     source.CardCount=(int)NativeUI.Long(source.Cards,"Count");
     if(source.Cards==null||source.CardCount<=0||source.CardCount>20000){stamp+="/map-event-cards-unavailable";continue;}
     stamp+="/map-event-cards:"+source.Cards.Pointer+":"+source.CardCount;
    }
    captured.Add(source);stamp+="/"+root.Pointer+"/"+infos.Pointer+":"+n+"/"+localRoot.Pointer+"/"+locals.Pointer+":"+localCount;}
   var skin=NativeUI.Static("StaticConfigure","Skin");stamp+="/skin:"+(skin==null?IntPtr.Zero:skin.Pointer);return stamp;
  }
  internal void Update(){
   float now=Time.realtimeSinceStartup;if(seenRevision!=revision){seenRevision=revision;landLayouts.Invalidate();Reset(0);}
   replayMaps.Update();landLayouts.Update();if(now<next||ProfileStatsUI.AccountId<=0)return;
   try{
    if(sources==null){string stamp=Capture(out var captured,out int lang);if(stamp==lastStamp){next=now+5;return;}sources=captured;language=lang;activeStamp=stamp;sourceIndex=rowIndex=0;ids=new HashSet<int>();output=new Dictionary<string,List<Entry>>();foreach(var spec in specs)output[spec.Category]=new List<Entry>();}
    for(int batch=0;batch<12&&sourceIndex<sources.Count;batch++){
     var source=sources[sourceIndex];var spec=source.Spec;
     // MapEvent.Info.CardID references a card, not a localization key.
     if(source.CardIndex<source.CardCount){
      var card=NativeUI.Call(source.Cards,"get_Item",source.CardIndex++);
      source.CardKeys??=new Dictionary<int,int>();
      source.CardImages??=new Dictionary<int,string>();
      int cardId=(int)NativeUI.Long(card,"Id");
      source.CardImages[cardId]=EventImage(card);
      source.CardKeys[cardId]=(int)NativeUI.Long(card,"NameID");
      continue;
     }
     var info=NativeUI.Call(source.Infos,"get_Item",rowIndex);int id=(int)NativeUI.Long(info,spec.Id),key=(int)NativeUI.Long(info,spec.Name);
     string eventArt=null;
     if(source.CardImages!=null)source.CardImages.TryGetValue(key,out eventArt);
     if(source.CardKeys!=null)key=source.CardKeys.TryGetValue(key,out int nameKey)?nameKey:0;
     if(spec.Category=="achievements"){
      try{if(id>0&&ids.Add(id)){var award=ReadAward(info,source.Locals,id,key);if(award!=null)output[spec.Category].Add(award);}}
      catch(Exception error){RuntimeDiagnostics.Error("catalog.achievement",error);}
      if(rowIndex+1==source.Count)RuntimeDiagnostics.Event("catalog_achievements","count="+output[spec.Category].Count);
     }else if(id>=0){if(!ids.Add(id))throw new InvalidDataException("Duplicate definition: "+spec.Category);string name="";if(key>0&&NativeValue.Boolean(NativeUI.Call(source.Locals,"ContainsKey",key)))name=NativeUI.Text(NativeUI.Call(NativeUI.Call(source.Locals,"get_Item",key),"GetLocal"));if(spec.Category=="missions")name=MissionTitle(info,name);output[spec.Category].Add(new Entry{card_type=spec.Category=="cards"?(int?)NativeUI.Long(info,"CardType"):null,id=id,name_key=key,name=name,image=spec.Category=="map_events"?eventArt:spec.Category=="events"?EventImage(info):spec.Category=="lands"?NativeUI.Text(NativeUI.Get(info,"LandIcon")):spec.Category=="cards"?NativeUI.Text(NativeUI.Call(info,"GetImage")):spec.Category=="chips"||spec.Category=="buffs"?NativeUI.Text(NativeUI.Get(info,"Icon")):null,property_key=spec.Category=="buffs"&&propertyKeys.TryGetValue(id,out string propertyKey)?propertyKey:null,property_key_source=spec.Category=="buffs"&&propertyKeys.ContainsKey(id)?"live_observation":null,visible=spec.Category=="buffs"?(bool?)NativeUI.Bool(info,"IsShow"):null,show_zero=spec.Category=="buffs"?(bool?)NativeUI.Bool(info,"IsShowIconProgressZero"):null,rarity=spec.Rarity?(int)NativeUI.Long(info,"RelicQualityType"):0,portrait_group=spec.Portrait?(int)NativeUI.Long(info,"StandingPainting"):0});}
     rowIndex++;if(rowIndex>=source.Count){sourceIndex++;rowIndex=0;ids.Clear();}
    }
    if(sourceIndex<sources.Count)return;
    if(Capture(out var current,out int currentLanguage)!=activeStamp||currentLanguage!=language){Reset(now+1);return;}
    foreach(var list in output.Values)list.Sort((a,b)=>a.id.CompareTo(b.id));
    try{
     string seedPath=Path.Combine(Path.GetDirectoryName(typeof(RuntimeGameCatalog).Assembly.Location),"metadata","property-buff-bindings.json");
     if(File.Exists(seedPath)&&new FileInfo(seedPath).Length<=32768){
      var definitions=new List<KeyValuePair<int,int>>();foreach(var entry in output["buffs"])definitions.Add(new KeyValuePair<int,int>(entry.id,entry.name_key));
      var seeds=PropertyBindingSeed.Validate(File.ReadAllText(seedPath),Application.version,definitions,propertyKeys);
      foreach(var entry in output["buffs"])if(entry.property_key==null&&seeds.TryGetValue(entry.id,out string key)){entry.property_key=key;entry.property_key_source="bundled_observed";}
      RuntimeDiagnostics.Event("property_buff_seed_validated","applied="+seeds.Count);
     }
    }catch(Exception error){RuntimeDiagnostics.Error("catalog.property_seed",error);}

    string json=JsonSerializer.Serialize(new{schema=1,source="live_game_configuration",complete=true,game_version=Application.version,language=language,catalogs=output});
    if(json!=lastContent){string path=Path.Combine(Plugin.Instance.DataDir,"plugin-game-catalog.json");File.WriteAllText(path+".part",json);File.Move(path+".part",path,true);lastContent=json;Plugin.Instance.Log.LogInfo("Runtime game catalogue updated.");}
    var groups=new Dictionary<int,int>();foreach(string category in new[]{"monsters","characters"})foreach(var entry in output[category])if(entry.portrait_group>0)groups[entry.id]=entry.portrait_group;portraits=groups;var images=new Dictionary<int,string>();foreach(var entry in output["cards"])if(!string.IsNullOrEmpty(entry.image))images[entry.id]=entry.image;cardImages=images;var types=new Dictionary<int,int>();foreach(var entry in output["cards"])if(entry.card_type.HasValue)types[entry.id]=entry.card_type.Value;cardTypes=types;var icons=new Dictionary<int,string>();foreach(var entry in output["chips"])if(!string.IsNullOrEmpty(entry.image))icons[entry.id]=entry.image;chipImages=icons;var buffIcons=new Dictionary<int,string>();foreach(var entry in output["buffs"])if(!string.IsNullOrEmpty(entry.image))buffIcons[entry.id]=entry.image;buffImages=buffIcons;var landIcons=new Dictionary<int,string>();foreach(var entry in output["lands"])if(!string.IsNullOrEmpty(entry.image))landIcons[entry.id]=entry.image;landImages=landIcons;Generation++;lastStamp=activeStamp;Reset(now+5);
   }catch(Exception e){RuntimeDiagnostics.Error("catalog.export",e);Plugin.Instance.Log.LogWarning("Runtime game catalogue retry: "+e.GetType().Name);Reset(now+10);}
  }
  void Reset(float time){sources=null;output=null;ids=null;sourceIndex=rowIndex=0;next=time;}
 }
}
