using System;
using System.IO;
using System.Collections.Generic;
using System.Text.Json;
using UnityEngine;
using IObject=Il2CppSystem.Object;
using IType=Il2CppSystem.Type;
using IFlags=Il2CppSystem.Reflection.BindingFlags;
using IArray=Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppReferenceArray<Il2CppSystem.Object>;
namespace AstralPersonalMod {
 // Native reflection is necessary: FairyGUI and the profile live in HybridCLR's runtime assembly.
 internal static class NativeUI {
  internal const IFlags Flags=IFlags.Public|IFlags.NonPublic|IFlags.Instance|IFlags.Static|IFlags.FlattenHierarchy;
  static Dictionary<string,IType> types=new Dictionary<string,IType>();
  static Dictionary<string,Il2CppSystem.Reflection.MethodInfo> methods=new Dictionary<string,Il2CppSystem.Reflection.MethodInfo>();
  internal static IType Type(string name){if(types.TryGetValue(name,out var found))return found;foreach(var assembly in Il2CppSystem.AppDomain.CurrentDomain.GetAssemblies()){var t=assembly.GetType(name,false,false);if(t!=null){types[name]=t;return t;}}return null;}
  internal static IObject Box(object v){if(v==null)return null;if(v is IObject io)return io;if(v is string s)return (Il2CppSystem.String)s;if(v is long l)return System.Runtime.CompilerServices.Unsafe.As<long,Il2CppSystem.Int64>(ref l).BoxIl2CppObject();if(v is int i)return System.Runtime.CompilerServices.Unsafe.As<int,Il2CppSystem.Int32>(ref i).BoxIl2CppObject();if(v is float f)return System.Runtime.CompilerServices.Unsafe.As<float,Il2CppSystem.Single>(ref f).BoxIl2CppObject();if(v is bool b)return System.Runtime.CompilerServices.Unsafe.As<bool,Il2CppSystem.Boolean>(ref b).BoxIl2CppObject();if(v is Color c)return c.BoxIl2CppObject();throw new ArgumentException("Unsupported UI value");}
  internal static IObject Get(IObject obj,string name){if(obj==null)return null;return Get(obj.GetIl2CppType(),obj,name);}
  internal static IObject Static(string type,string name){return Get(Type(type),null,name);}
  sealed class Accessor {internal IType Type;internal Il2CppSystem.Reflection.FieldInfo Field;internal Il2CppSystem.Reflection.PropertyInfo Property;internal IType ValueType;}
  static readonly Dictionary<(IntPtr,string),Accessor> readers=new Dictionary<(IntPtr,string),Accessor>(),writers=new Dictionary<(IntPtr,string),Accessor>();
  static readonly Dictionary<IntPtr,(IType Type,string Name)> typeNames=new Dictionary<IntPtr,(IType,string)>();
  internal static string TypeName(IObject value)=>value==null?"":TypeName(value.GetIl2CppType());
  static string TypeName(IType type){if(typeNames.TryGetValue(type.Pointer,out var cached))return cached.Name;string name=type.FullName;typeNames[type.Pointer]=(type,name);return name;}
  static Accessor Resolve(IType type,string name,bool write){
   if(type==null)return null;var cache=write?writers:readers;var key=(type.Pointer,name);if(cache.TryGetValue(key,out var found))return found;
   IType requested=type;
   for(int i=0;type!=null&&i<16;i++,type=type.BaseType){
    if(write){var property=type.GetProperty(name,Flags);if(property!=null){found=new Accessor{Type=requested,Property=property,ValueType=property.PropertyType};break;}var field=type.GetField(name,Flags);if(field!=null){found=new Accessor{Type=requested,Field=field,ValueType=field.FieldType};break;}}
    else{var field=type.GetField(name,Flags)??type.GetField("<"+name+">k__BackingField",Flags);if(field!=null){found=new Accessor{Type=requested,Field=field};break;}var property=type.GetProperty(name,Flags);if(property!=null){found=new Accessor{Type=requested,Property=property};break;}}
   }
   // Cache metadata only. Never cache failed late-loaded lookups or live field values.
   if(found!=null)cache[key]=found;return found;
  }
  static IObject Get(IType type,IObject obj,string name){var accessor=Resolve(type,name,false);return accessor==null?null:accessor.Field!=null?accessor.Field.GetValue(obj):accessor.Property.GetValue(obj,null);}
  internal static void Set(IObject obj,string name,object value){if(obj==null)throw new ArgumentNullException(name);var accessor=Resolve(obj.GetIl2CppType(),name,true);if(accessor==null)throw new MissingMemberException(name);var boxed=Convert(value,accessor.ValueType);if(accessor.Field!=null)accessor.Field.SetValue(obj,boxed);else accessor.Property.SetValue(obj,boxed,null);}
  static IObject Convert(object value,IType target){if(target.IsEnum)return Il2CppSystem.Enum.Parse(target,value.ToString());return Box(value);}
  internal static IObject Call(IObject obj,string name,params object[] args){return Invoke(obj.GetIl2CppType(),obj,name,args);}
  internal static IObject CallStatic(string type,string name,params object[] args){return Invoke(Type(type),null,name,args);}
  static readonly Dictionary<(IntPtr,string,bool),Il2CppSystem.Reflection.MethodInfo> noArgMethods=new Dictionary<(IntPtr,string,bool),Il2CppSystem.Reflection.MethodInfo>();
  static IArray emptyArgs;
  static IObject Invoke(IType type,IObject obj,string name,object[] args){if(type==null)throw new TypeLoadException(name);
   if(args.Length==0){
    var id=(type.Pointer,name,obj==null);
    if(!noArgMethods.TryGetValue(id,out var zero)){
     foreach(var m in type.GetMethods(Flags))if(m.Name==name&&m.IsStatic==id.Item3&&m.GetParameters().Length==0){zero=m;break;}
     if(zero==null)throw new MissingMethodException(type.FullName+"."+name+"/0");
     TypeName(type); // retain the type wrapper alongside its pointer key
     noArgMethods[id]=zero;
    }
    return zero.Invoke(obj,emptyArgs??(emptyArgs=new IArray(0)));
   }
   string key=TypeName(type)+"/"+name;var values=new IArray(args.Length);for(int i=0;i<args.Length;i++){values[i]=Box(args[i]);key+="/"+(values[i]==null?"null":TypeName(values[i]));}
   if(!methods.TryGetValue(key,out var method)){
    foreach(var m in type.GetMethods(Flags)){if(m.Name!=name||m.IsStatic!=(obj==null))continue;var ps=m.GetParameters();if(ps.Length!=args.Length)continue;bool match=true;for(int i=0;i<ps.Length;i++){if(values[i]!=null&&!ps[i].ParameterType.IsInstanceOfType(values[i])){match=false;break;}}if(match){method=m;break;}}
    if(method==null)throw new MissingMethodException(type.FullName+"."+name+"/"+args.Length);methods[key]=method;
   }
   return method.Invoke(obj,values);
  }
  internal static IObject New(string type){var t=Type(type);if(t==null)throw new TypeLoadException(type);return Il2CppSystem.Activator.CreateInstance(t);}
  internal static string Text(IObject v){return v==null?"":v.ToString();}
  internal static float Float(IObject obj,string name){return NativeValue.Float(Get(obj,name));}
  internal static long Long(IObject obj,string name){return NativeValue.Integer(Get(obj,name));}
  internal static bool Bool(IObject obj,string name){return NativeValue.Boolean(Get(obj,name));}
  internal static bool Same(IObject a,IObject b){return a!=null&&b!=null&&a.Pointer==b.Pointer;}
 }
 public sealed class KillerItem {public string kind{get;set;}public int hero_id{get;set;}public string hero_name{get;set;}public int count{get;set;}}
 public sealed class KillerPanel {public string filter_label{get;set;}public int analyzed{get;set;}public int total{get;set;}public int unknown{get;set;}public int deaths{get;set;}public KillerItem[] items{get;set;}}
 public sealed class CardTopItem {public int card_id{get;set;}public string name{get;set;}public int count{get;set;}public string average{get;set;}}
 public sealed class ChipOption {public int chip_id{get;set;}public string name{get;set;}public int rarity{get;set;}}
 public sealed class ChipItem {public ChipOption[][] detail_options{get;set;}public string acquisition_label{get;set;}public bool acquisition_only{get;set;}public int selection_id{get;set;}public string[][] detail_rows{get;set;}public string detail_note{get;set;}public bool connection_confirmed{get;set;}public string turn_label{get;set;}public int? selected_turn{get;set;}public int rarity{get;set;}public int chip_id{get;set;}public string name{get;set;}public int count{get;set;}public string average{get;set;}}
 public sealed class ChipPanel {public string key{get;set;}public string title{get;set;}public int analyzed{get;set;}public int total{get;set;}public int selections{get;set;}public int rerolls{get;set;}public ChipItem[] items{get;set;}}
 public sealed class DiceRole {public int count{get;set;}public string average{get;set;}public int[] faces{get;set;}}
 public sealed class DicePanel {public int analyzed{get;set;}public int total{get;set;}public int unknown{get;set;}public DiceRole attack{get;set;}public DiceRole defense{get;set;}public DiceRole dodge{get;set;}}
 public sealed class CardPanel {public string[][] basic_rows{get;set;}public CardTopItem[] battle_used{get;set;}public CardTopItem[] effect_used{get;set;}public DicePanel dice{get;set;}public ChipPanel chips{get;set;}public string key{get;set;}public string title{get;set;}public int analyzed{get;set;}public int total{get;set;}public int unresolved_use{get;set;}public int unresolved_purchase{get;set;}public int assisted_purchase{get;set;}public CardTopItem[] used{get;set;}public CardTopItem[] acquired{get;set;}public CardTopItem[] bought{get;set;}}
 public sealed class BattleCardDetail {public string effect_label{get;set;}public string effect_hint{get;set;}public int definition_id{get;set;}public string name{get;set;}public int? bonus{get;set;}}
 public sealed class BattleBuff {public int definition_id{get;set;}public string name{get;set;}public int progress{get;set;}public bool show_count{get;set;}}
 public sealed class BattleChip {public int rarity{get;set;}public int definition_id{get;set;}public string name{get;set;}public int count{get;set;}}
 public sealed class BattleSide {public BattleChip[] chips{get;set;}public bool chips_known{get;set;}public BattleBuff[] buffs{get;set;}public bool buffs_known{get;set;}public bool dodge{get;set;}public string formula{get;set;}public string name{get;set;}public int hero_id{get;set;}public int standing_painting_id{get;set;}public int? hp_before{get;set;}public int? hp_after{get;set;}public int? hp_max{get;set;}public int? base_attack{get;set;}public int? base_defense{get;set;}public int? attack{get;set;}public int? defense{get;set;}public BattleCardDetail[] cards{get;set;}}
 public sealed class BattlePhase {public string status{get;set;}public bool defeated{get;set;}public bool counter{get;set;}public bool attack_rolled{get;set;}public bool own_attacker{get;set;}public BattleSide own{get;set;}public BattleSide other{get;set;}}
 public sealed class BattleCardVisit {public string result_label{get;set;}public BattlePhase[] phases{get;set;}public string turn{get;set;}public string opponent_name{get;set;}public int hero_id{get;set;}public int standing_painting_id{get;set;}public BattleCardDetail[] cards{get;set;}}
 public sealed class ShopCardVisual {public int definition_id{get;set;}public string name{get;set;}public string status{get;set;}}
 public sealed class ShopPersonVisual {public int hero_id{get;set;}public int standing_painting_id{get;set;}public string name{get;set;}}
 public sealed class ShopTransferVisual {public int? sender_before{get;set;}public int? sender_after{get;set;}public int? recipient_before{get;set;}public int? recipient_after{get;set;}public ShopPersonVisual sender{get;set;}public ShopPersonVisual recipient{get;set;}public int amount{get;set;}public int received{get;set;}}
 public sealed class ShopVisitVisual {public ShopCardVisual[] cards{get;set;}public ShopTransferVisual[] transfers{get;set;}public string purchase_summary{get;set;}}
 public sealed class MetricActionUse {public int card_id{get;set;}public ReplayCardTarget[] targets{get;set;}}
 public sealed class MetricDamage {
  public int? amount{get;set;}public int? before{get;set;}public int? after{get;set;}
  public string source{get;set;}public string other{get;set;}public string result_label{get;set;}
  public int card_id{get;set;}public int phase{get;set;}public BattleCardVisit battle{get;set;}public ReplayCardTarget[] targets{get;set;}
 }
 public sealed class MetricDetail {public ReplayNamedItem[] row_chips{get;set;}public MetricDamage[] damage_rows{get;set;}public MetricActionUse[] skill_uses{get;set;}public MetricActionUse[] card_uses{get;set;}public ShopVisitVisual[] shop_visuals{get;set;}public BattleCardVisit[] battle_details{get;set;}public string[][] shop_details{get;set;}public int[] row_chip_selections{get;set;}public string replay_id{get;set;}public long player_id{get;set;}public int metric{get;set;}public string title{get;set;}public string turn_average{get;set;}public string note{get;set;}public int page{get;set;}public int pages{get;set;}public int total{get;set;}public string[][] rows{get;set;}}
 public sealed class ProfileCharacter {public int hero_id{get;set;}public int standing_painting_id{get;set;}public string hero_name{get;set;}public int matches{get;set;}}
 public sealed class ProfileActivity {public string name{get;set;}public int matches{get;set;}}
 public sealed class EncounterCharacter {public int hero_id{get;set;}public string name{get;set;}public int count{get;set;}}
 public sealed class OverallProfile {
  public string nickname{get;set;}
  public int matches{get;set;}
  public ProfileCharacter[] favorites{get;set;}
  public string[] win_rates{get;set;}
  public string average_stars{get;set;}
  public int star_samples{get;set;}
  public string[][] records{get;set;}
  public int[] record_positions{get;set;}
  public ProfileActivity[] favorite_maps{get;set;}
  public EncounterCharacter[] encounters{get;set;}
  public int[] pick_counts{get;set;}
 }
 public sealed class GameDetail {public string played_date{get;set;}public string map_name{get;set;}public string replay_id{get;set;}public MatchAppearance[] participants{get;set;}public CardPanel cards{get;set;}public string title{get;set;}public string[][] rows{get;set;}}
 public sealed class CollectionFailure {public bool processing{get;set;}public string replay_id{get;set;}public string date{get;set;}public string reason{get;set;}public bool pending{get;set;}}
 public sealed class CollectionState {public int? progress_done{get;set;}public int? progress_total{get;set;}public CollectionFailure[] failures{get;set;}public int schema{get;set;}public long owner_id{get;set;}public long heartbeat{get;set;}public string kind{get;set;}public string label{get;set;}}
 public sealed class DataRevision {public int schema{get;set;}public long owner_id{get;set;}public long revision{get;set;}}
 public sealed class HistoryEntry {public int? mode{get;set;}public int? map{get;set;}public int? hero{get;set;}public int? difficulty{get;set;}public string family{get;set;}public string outcome{get;set;}public string replay_id{get;set;}public string[] row{get;set;}public JsonElement[] sort_values{get;set;}}
 public sealed class StatsSnapshot {public bool metrics_pending{get;set;}public ReplayViewData replay_view{get;set;}public int cache_format{get;set;}public string cache_key{get;set;}public string cache_catalog_stamp{get;set;}public long cache_revision{get;set;}public ProfileMatchInput[] profile_inputs{get;set;}public bool supports_metric_prefetch{get;set;}public MetricDetail metric_next_page{get;set;}public bool detail_only{get;set;}public GameDetail detail_game{get;set;}public MetricDetail[] metric_action_pages{get;set;}public MetricDetail[] metric_first_pages{get;set;}public HistoryEntry[] history_all_entries{get;set;}public HistoryEntry[] history_entries{get;set;}public MetricDetail metric_detail{get;set;}public long request_id{get;set;}public int difficulty{get;set;}=-1;public bool difficulty_enabled{get;set;}=true;public Choice[] difficulties{get;set;}
  public OverallProfile profile{get;set;}public KillerPanel killers{get;set;}public CardPanel card_overview{get;set;}public CardPanel[] row_cards{get;set;}public int schema{get;set;}public long owner_id{get;set;}public long generated_at{get;set;}
  public int hero{get;set;}=-1;public Choice[] heroes{get;set;}public int page_size{get;set;}public int mode{get;set;}public int map{get;set;}public int tab{get;set;}public int page{get;set;}public int pages{get;set;}public int total_rows{get;set;}
  public Choice[] modes{get;set;}public Choice[] maps{get;set;}public string[] summary{get;set;}public string pve_summary{get;set;}public string pvp_summary{get;set;}public string[] columns{get;set;}public string[][] rows{get;set;}public GameDetail[] details{get;set;}public string note{get;set;}
  public StatsSnapshot WithDetail(StatsSnapshot response,int selected){
   var copy=(StatsSnapshot)MemberwiseClone();
   copy.request_id=response.request_id;copy.generated_at=response.generated_at;
   copy.metric_action_pages=response.metric_action_pages;copy.metric_first_pages=response.metric_first_pages;copy.metric_detail=response.metric_detail;
   copy.metric_next_page=response.metric_next_page;copy.supports_metric_prefetch=response.supports_metric_prefetch;
   copy.details=details!=null?(GameDetail[])details.Clone():new GameDetail[rows.Length];
   if(details==null)for(int i=0;i<copy.details.Length;i++){
    int index=page*8+i;
    copy.details[i]=new GameDetail{replay_id=history_entries!=null&&index<history_entries.Length?history_entries[index].replay_id:""};
   }
   copy.details[selected]=response.detail_game;
   return copy;
  }
 }
 public sealed class ProfileStatsUI {
  readonly MatchPortraits portraits=new MatchPortraits();
  public static long AccountId;
  internal bool StatsOpen=>open;
  IObject profile,main,entry,template,window,pane,body,font,modeButton,mapButton,heroButton,difficultyButton,refreshButton,footer,status;
  IObject[] contentTabs,matchContentTabs;IObject contentTabGroup,matchTabGroup,contextBack,matchBack;
  IObject[] tabs;IObject statisticsTab;string navigationFont,metricFont;int lastStatisticsTab=4;IObject[] originals;float[] oldX,oldY,oldW,oldH;
  sealed class ClickBinding { internal IObject Button;internal Action Action;internal string Operation; }
  static readonly string[] metricScreens={"turns","knockouts","npc_kills","card_use","battles","skills","chip_choices","dice_rolls","movement","damage_dealt","damage_taken","max_damage","coins_sent","coins_received","coins_gained","coins_spent","coin_changes","hp_gained","hp_lost","support","shops"};
  internal string DiagnosticScreen {
   get {
    if(!open)return "closed";
    if(failurePane!=null)return "collection_failures";
    if(replayView){
     if(replayLoadingTitle!=null)return "replay_loading";
     if(replayDetail)return "replay_detail";
     if(replayExpandedNode.HasValue)return "replay_occupants";
     return "replay";
    }
    if(chipSelectionId!=0)return "chip_detail";
    if(chipView)return "chips";
    if(cardView)return "cards";
    if(diceView)return "dice";
    if(selected>=0){
     if(metricIndex>=0&&metricIndex<metricScreens.Length)return metricScreens[metricIndex];
     return tab==3?"match":"group";
    }
    return tab==3?"history":tab==0?"summary":tab==1?"map_stats":tab==2?"hero_stats":"overall";
   }
  }
  readonly Dictionary<IntPtr,ClickBinding> clicks=new Dictionary<IntPtr,ClickBinding>();
  sealed class ButtonPaint {internal IObject Background,Text,Border,Underline,Check,Arrow;internal IObject[] MenuBars;internal bool Selected,Primary,Navigation,Filter,Dropdown,Pagination,Segmented,MetricRow,Destructive,Enabled=true;}
  readonly Dictionary<IntPtr,ButtonPaint> paints=new Dictionary<IntPtr,ButtonPaint>();
  IntPtr hover;float nextHover;
  readonly Dictionary<IntPtr,string> buffTooltipNames=new Dictionary<IntPtr,string>();
  readonly Dictionary<IntPtr,Color> itemTooltipColors=new Dictionary<IntPtr,Color>();
  IObject buffTooltip;IntPtr buffHover;float buffHoverSince;
  void HideBuffTooltip(){if(buffTooltip!=null){NativeUI.Call(buffTooltip,"Dispose");buffTooltip=null;}buffHover=IntPtr.Zero;}
  void PollBuffTooltip(IObject hit){
   IObject tile=null;string name=null;
   if(open)for(int i=0;hit!=null&&i<24;i++,hit=NativeUI.Get(hit,"parent"))if(buffTooltipNames.TryGetValue(hit.Pointer,out name)){tile=hit;break;}
   IntPtr key=tile?.Pointer??IntPtr.Zero;
   if(key!=buffHover){HideBuffTooltip();buffHover=key;buffHoverSince=Time.realtimeSinceStartup;}
   if(tile==null||buffTooltip!=null||Time.realtimeSinceStartup-buffHoverSince<.25f)return;
   bool multiline=name!=null&&name.Contains("\n");
   float height=multiline?74:30;
   float width=multiline?360:Math.Min(340f,Math.Max(100f,(name??"").Length*8f+24f));
   float localX=0,localY=0;var ancestor=tile;for(int i=0;ancestor!=null&&!NativeUI.Same(ancestor,pane)&&i<24;i++,ancestor=NativeUI.Get(ancestor,"parent")){localX+=NativeUI.Float(ancestor,"x");localY+=NativeUI.Float(ancestor,"y");}
   float x=Math.Max(8f,Math.Min(W-width-8f,localX));
   float y=Math.Max(4f,localY-height-4f);
   buffTooltip=Component(pane,x,y,width,height);NativeUI.Set(buffTooltip,"touchable",false);
   Round(buffTooltip,0,0,width,height,accent,5);Round(buffTooltip,1,1,width-2,height-2,Color.white,4);
   var text=Label(buffTooltip,name??"버프 이름 미확인",10,2,width-20,height-4,14);if(multiline)NativeUI.Set(text,"singleLine",false);NativeUI.Set(text,"verticalAlign","Middle");
   if(itemTooltipColors.TryGetValue(key,out var color))TextColor(text,color);
  }

  IntPtr pressed;
  IObject failurePane;CollectionFailure[] collectionFailures=new CollectionFailure[0];string failureStamp;int failurePage;
  IObject collectionLabel;float nextCollectionRead;long catalogGeneration;
  IObject pveSummary,pvpSummary,previousButton,nextButton,pageCounter;
  bool diceView;
  bool chipView;int chipPage,cardPage,chipSelectionId,chipDetailPage;
  const int CardsPerPage=5;
  long selectedPlayer;
  bool cardView;string cardKey;
  IObject shield,shieldPaint,blockedProfile;
  bool savedProfileTouchable;
  float shieldWidth,shieldHeight;
  IObject dropdown;
  DropdownModel dropdownModel;
  int dropdownKind;
  Choice[] modeChoices,mapChoices,heroChoices,difficultyChoices;


  int metricIndex=-1,metricPage;StatsSnapshot snapshot;bool open;float nextRead,nextError,nextDiagnostic;long owner;int tab=3,mode=-1,map=-1,hero=-1,difficulty=-1,page;int selected=-1;
  bool profileFound;long profilePlayerId;
  IObject lobby,cachedLobby;float lobbyWidth=-1,lobbyHeight=-1;
  bool entryLayoutApplied,entryStampValid,windowHidden=true;
  bool styleBold;int styleScreenWidth,styleScreenHeight,styleFontSize;long styleGeneration=-1;float styleWidth,styleHeight,styleScaleX,styleScaleY;string styleFont;
  readonly UiPlacementCache capturePlacement=new UiPlacementCache();
  IObject cameraButton,captureToast,captureToastText;byte[] captureImage;int captureFrame=-1;float captureDeadline,nextClipboardTry,toastUntil;
  string pendingReplayCopy;float replayCopyDeadline,nextReplayCopyTry;
  IObject replayDownloadAwaiter;string replayDownloading;long replayDownloadOwner;float nextReplayDownloadRead;
  float nextFit;int shieldOrder=int.MinValue;
  readonly UiPlacementCache placement=new UiPlacementCache();
  long snapshotFileTicks=-1,snapshotFileLength=-1;string snapshotPresentation;int snapshotSelection=int.MinValue;
  string shownCollectionLabel,shownCollectionKind;
  IObject cacheNotice;bool cacheRefreshFailed,cachePendingWork;string cacheRefreshPhase;float nextCachePreload;
  static bool LobbyVisible(IObject node){return NativeUI.Bool(node,"onStage")&&NativeUI.Bool(node,"visible")&&NativeUI.Bool(node,"internalVisible")&&NativeUI.Bool(node,"internalVisible2");}
  static bool SearchMatch(IObject node)=>NativeUI.TypeName(node)=="UI.AccountInfoWindow";
  static int SearchChildren(IObject node){var component=NativeUI.Get(node,"asCom");return component==null?0:Math.Max(0,(int)NativeUI.Long(component,"numChildren"));}
  static IObject SearchChild(IObject node,int index)=>NativeUI.Call(node,"GetChildAt",index);
  static IObject SearchParent(IObject node)=>NativeUI.Get(node,"parent");


  string templateUrl;Color ink=new Color(.19f,.12f,.29f,1),paper=new Color(.965f,.945f,.985f,1),accent=new Color(.46f,.29f,.85f,1),line=new Color(.67f,.57f,.80f,1);
  readonly Color sectionBackground=Rgb(0xF7EFF2);
  Color pink=new Color(.94f,.20f,.61f,1),lime=new Color(.78f,1f,.17f,1),lavender=new Color(.87f,.82f,.95f,1),rose=new Color(.98f,.82f,.90f,1);
  const float W=StatsLayout.Width,H=StatsLayout.Height;
  float nextEntryCheck;
  bool entryInteractive,lastPlaying,lastEntryOpen;
  bool CheckEntry(float now,bool playing){
   if(open==lastEntryOpen&&playing==lastPlaying&&now<nextEntryCheck)return false;
   lastEntryOpen=open;
   lastPlaying=playing;
   nextEntryCheck=now+(!open&&playing?.5f:.1f);
   return true;
  }
  public void Update(bool playing){float now=Time.realtimeSinceStartup;try{
   if(owner!=AccountId){nextEntryCheck=0;CloseStats();DisposeCaptureChrome();Restore();DisposeEntry();if(window!=null){NativeUI.Call(window,"Dispose");window=null;}profile=main=entry=template=null;clicks.Clear();paints.Clear();hover=IntPtr.Zero;pressed=IntPtr.Zero;modeChoices=mapChoices=heroChoices=difficultyChoices=null;owner=AccountId;replayData=null;replayView=replayPlaying=false;cachePendingWork=cacheRefreshFailed=false;cacheRefreshPhase=null;snapshot=null;lobbyWidth=lobbyHeight=-1;entryStampValid=false;snapshotPresentation=null;placement.Invalidate();mode=map=hero=difficulty=-1;page=0;tab=3;}
   PumpDataReads(now);
   if(!open&&owner>0&&snapshot==null&&now>=nextCachePreload){nextCachePreload=now+2;TryRestoreCachedView();}
   UpdateReplayAnimation(now);UpdateReplayDownload(now);if(CheckEntry(now,playing))UpdateEntry();if(now>=nextDiagnostic){Diagnostic(open?"open":entry!=null&&NativeUI.Bool(entry,"visible")?"button_attached":owner>0?"waiting_for_bottom_menu":"waiting_for_login");nextDiagnostic=now+10;}
   if(open){if(catalogGeneration!=RuntimeGameCatalog.Generation){catalogGeneration=RuntimeGameCatalog.Generation;metricCache.Clear();ClearReplayRounds();Request();Render();}using(RuntimeDiagnostics.Measure("portraits"))portraits.Update();if(now>=nextCollectionRead){nextCollectionRead=now+1;ReadCollectionStatus();}if(now>=nextRevisionCheck){nextRevisionCheck=now+.5f;CheckRevision();}if(refreshDue>0&&now>=refreshDue){refreshDue=0;Request();}if(awaitingSnapshot&&now>=nextRead){nextRead=now+.25f;if(now<responseDeadline)ReadSnapshot();else if(snapshot==null&&TryRestoreCachedView()){Request();Render();}else if(cachePendingWork||cacheRefreshPhase=="refreshing"){Request();}else{awaitingSnapshot=false;cacheRefreshFailed=true;UpdateCacheNotice();}}PumpParticipantPrefetch(now);if(now>=nextFit){nextFit=now+.1f;Fit();}UpdateReplayLoadingUI();using(RuntimeDiagnostics.Measure("capture"))UpdateCapture(now);}
  }catch(Exception e){RuntimeDiagnostics.Error("profile.update",e);if(now>=nextError){Plugin.Instance.Log.LogWarning("Profile statistics UI retry: "+e.GetType().Name+" / "+e.Message);Diagnostic("ui_retry");nextError=now+15;}}}
  void Diagnostic(string state){try{File.WriteAllText(Path.Combine(Plugin.Instance.DataDir,"plugin-ui-state.json"),"{\"owner_id\":"+owner+",\"heartbeat\":"+DateTimeOffset.UtcNow.ToUnixTimeSeconds()+",\"status\":\""+state+"\",\"profile_found\":"+(profileFound?"true":"false")+",\"profile_player_id\":"+profilePlayerId+",\"window_showing\":"+(window!=null&&NativeUI.Bool(window,"isShowing")?"true":"false")+",\"window_on_stage\":"+(window!=null&&NativeUI.Bool(window,"onStage")?"true":"false")+",\"window_order\":"+NativeUI.Long(window,"sortingOrder")+",\"profile_order\":"+NativeUI.Long(profile,"sortingOrder")+",\"shield_on_stage\":"+(shield!=null&&NativeUI.Bool(shield,"onStage")?"true":"false")+",\"profile_touchable\":"+(NativeUI.Bool(profile,"touchable")?"true":"false")+"}");}catch{}}
  IObject uiManager;
  bool IsHomeScreen(){var panel=NativeUI.Get(uiManager,"currentPanel");return panel!=null&&NativeUI.TypeName(panel)=="UI.HomePanel";}
  void CloseInactiveEntry(){
   if(open||!windowHidden||shield!=null||blockedProfile!=null||dropdown!=null)CloseStats();
  }
  void UpdateEntry(){
   using var timing=RuntimeDiagnostics.Measure("lobby_check");
   entryInteractive=false;
   using(RuntimeDiagnostics.Measure("lobby_lookup")){
    if(uiManager==null&&NativeUI.Type("UI.UIManager")!=null)uiManager=NativeUI.Static("UI.UIManager","inst");
    if(uiManager!=null)cachedLobby=NativeUI.Get(NativeUI.Get(uiManager,"bottomMenuPanel"),"ui");
   }
   var home=cachedLobby;
   bool disposed,active;
   using(RuntimeDiagnostics.Measure("lobby_panel")){
    disposed=home==null||NativeUI.Bool(home,"isDisposed");
    active=!disposed&&owner>0&&IsHomeScreen();
   }
   if(active)using(RuntimeDiagnostics.Measure("lobby_visibility"))active=LobbyVisible(home);
   if(!active){
    using var closing=RuntimeDiagnostics.Measure("lobby_close");
    if(disposed){cachedLobby=null;if(entry!=null)DisposeEntry();}
    else if(entry!=null&&!NativeUI.Bool(entry,"isDisposed")&&NativeUI.Bool(entry,"visible"))NativeUI.Set(entry,"visible",false);
    CloseInactiveEntry();return;
   }
   // The modal owns input. Refresh the underlying button on the first check after closing.
   if(open)return;
   using var button=RuntimeDiagnostics.Measure("lobby_button");
   if(!NativeUI.Same(lobby,home)||entry==null||NativeUI.Bool(entry,"isDisposed")){
    using var creating=RuntimeDiagnostics.Measure("lobby_create");
    DisposeEntry();lobby=home;profile=null;lobbyWidth=lobbyHeight=-1;
    var functions=NativeUI.Get(home,"list_Function");if(functions!=null&&NativeUI.Long(functions,"numChildren")>0){var nativeText=NativeUI.Call(NativeUI.Call(functions,"GetChildAt",0),"GetTextField");font=NativeUI.Get(NativeUI.Get(nativeText,"textFormat"),"font");}
    entry=NewLobbyEntry(home);NativeUI.Set(entry,"name","astral_personal_stats_lobby");RuntimeDiagnostics.Event("lobby_button_created");
   }
   if(!NativeUI.Bool(entry,"visible"))NativeUI.Set(entry,"visible",true);LayoutLobbyEntry(home);entryInteractive=true;
  }
  IObject NewLobbyEntry(IObject parent){
   var button=Component(parent,0,0,72,86);NativeUI.Set(button,"opaque",true);NativeUI.Set(button,"tooltips","내 전적");
   var text=Label(button,"전적",0,0,72,30,24);TextColor(text,Color.white);
   var format=NativeUI.Get(text,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(text,"textFormat",format);
   var bars=new IObject[3];for(int i=0;i<3;i++){float height=18+i*12;bars[i]=Round(button,18+i*13,77-height,9,height,Color.white,3);}
   paints[button.Pointer]=new ButtonPaint{Text=text,MenuBars=bars};Bind(button,"OpenStats");return button;
  }
  void LayoutLobbyEntry(IObject bottom){
   using var positioning=RuntimeDiagnostics.Measure("lobby_layout");
   var tokens=NativeUI.Get(bottom,"list_Token");if(tokens==null)return;
   float x=NativeUI.Float(tokens,"x"),y=NativeUI.Float(tokens,"y"),h=NativeUI.Float(tokens,"height");
   float scale=Math.Max(.5f,Math.Min(1.5f,h/64f));
   float px=x-84*scale,py=y+(h-86*scale)/2;
   if(px==lobbyWidth&&py==lobbyHeight)return;
   NativeUI.Call(entry,"SetScale",scale,scale);NativeUI.Call(entry,"SetXY",px,py);NativeUI.Set(entry,"sortingOrder",1);
   lobbyWidth=px;lobbyHeight=py;RuntimeDiagnostics.Event("lobby_button_positioned");
  }

  void DisposeEntry(){
   entryInteractive=false;
   if(entry!=null){var pointer=entry.Pointer;clicks.Remove(pointer);paints.Remove(pointer);if(pressed==pointer)pressed=IntPtr.Zero;if(hover==pointer)hover=IntPtr.Zero;try{if(!NativeUI.Bool(entry,"isDisposed"))NativeUI.Call(entry,"Dispose");}catch{}}
   entry=null;entryStampValid=false;
  }
  void Restore(){if(originals==null||oldX==null||!entryLayoutApplied)return;entryLayoutApplied=false;entryStampValid=false;for(int i=0;i<3;i++)try{if(!NativeUI.Bool(originals[i],"isDisposed")){NativeUI.Call(originals[i],"SetXY",oldX[i],oldY[i]);NativeUI.Call(originals[i],"SetSize",oldW[i],oldH[i]);}}catch{} }
  void RefreshEntryStyle(){
   var format=NativeUI.Get(NativeUI.Call(template,"GetTextField"),"textFormat");string currentFont=NativeUI.Text(NativeUI.Get(format,"font"));int size=(int)NativeUI.Long(format,"size");bool bold=NativeUI.Bool(format,"bold");
   float width=NativeUI.Float(template,"width"),height=NativeUI.Float(template,"height"),sx=NativeUI.Float(template,"scaleX"),sy=NativeUI.Float(template,"scaleY");
   if(entryStampValid&&entryLayoutApplied&&styleScreenWidth==Screen.width&&styleScreenHeight==Screen.height&&styleGeneration==RuntimeGameCatalog.Generation&&styleFont==currentFont&&styleFontSize==size&&styleBold==bold&&styleWidth==width&&styleHeight==height&&styleScaleX==sx&&styleScaleY==sy)return;
   entryStampValid=false;entryLayoutApplied=true;LayoutEntry();MatchEntryStyle();
   styleScreenWidth=Screen.width;styleScreenHeight=Screen.height;styleGeneration=RuntimeGameCatalog.Generation;styleFont=currentFont;styleFontSize=size;styleBold=bold;
   styleWidth=NativeUI.Float(template,"width");styleHeight=NativeUI.Float(template,"height");styleScaleX=NativeUI.Float(template,"scaleX");styleScaleY=NativeUI.Float(template,"scaleY");entryStampValid=true;RuntimeDiagnostics.Event("profile_style_refresh");
  }
  static void MatchProfilePart(IObject source,IObject target){
   NativeUI.Call(target,"SetPivot",NativeUI.Float(source,"pivotX"),NativeUI.Float(source,"pivotY"),NativeUI.Bool(source,"pivotAsAnchor"));
   NativeUI.Call(target,"SetSize",NativeUI.Float(source,"width"),NativeUI.Float(source,"height"));
   NativeUI.Call(target,"SetScale",NativeUI.Float(source,"scaleX"),NativeUI.Float(source,"scaleY"));
   NativeUI.Set(target,"rotation",NativeUI.Float(source,"rotation"));
  }
  void MatchEntryStyle(){
   // Package defaults omit per-instance child overrides from the profile component.
   // Copy geometry after layout; SetSize can otherwise move pivot-anchored children.
   MatchProfilePart(template,entry);
   int count=(int)NativeUI.Long(entry,"numChildren");
   for(int i=0;i<count;i++){
    var target=NativeUI.Call(entry,"GetChildAt",i);string name=NativeUI.Text(NativeUI.Get(target,"name"));
    if(string.IsNullOrEmpty(name))continue;var source=NativeUI.Call(template,"GetChild",name);if(source==null)continue;
    MatchProfilePart(source,target);NativeUI.Set(target,"xMin",NativeUI.Float(source,"xMin"));NativeUI.Set(target,"yMin",NativeUI.Float(source,"yMin"));
   }
   var sourceText=NativeUI.Call(template,"GetTextField");var targetText=NativeUI.Call(entry,"GetTextField");
   if(sourceText!=null&&targetText!=null){var format=NativeUI.New("FairyGUI.TextFormat");NativeUI.Call(format,"CopyFrom",NativeUI.Get(sourceText,"textFormat"));NativeUI.Set(targetText,"textFormat",format);}
   bool horizontal=Math.Abs(oldY[0]-oldY[2])<Math.Abs(oldX[0]-oldX[2]);
   // Use displayed bounds, not pivot coordinates, to line up the fourth button.
   if(horizontal){float step=NativeUI.Float(originals[2],"xMin")-NativeUI.Float(originals[1],"xMin");if(step<=0)step=NativeUI.Float(template,"width")*NativeUI.Float(template,"scaleX")+8;NativeUI.Set(entry,"xMin",NativeUI.Float(template,"xMin")+step);NativeUI.Set(entry,"yMin",NativeUI.Float(template,"yMin"));}
   else{float step=NativeUI.Float(originals[2],"yMin")-NativeUI.Float(originals[1],"yMin");if(step<=0)step=NativeUI.Float(template,"height")*NativeUI.Float(template,"scaleY")+8;NativeUI.Set(entry,"xMin",NativeUI.Float(template,"xMin"));NativeUI.Set(entry,"yMin",NativeUI.Float(template,"yMin")+step);}
  }
  void LayoutEntry(){bool horizontal=Math.Abs(oldY[0]-oldY[2])<Math.Abs(oldX[0]-oldX[2]);float min=float.MaxValue,max=float.MinValue;for(int i=0;i<3;i++){min=Math.Min(min,horizontal?oldX[i]:oldY[i]);max=Math.Max(max,horizontal?oldX[i]+oldW[i]:oldY[i]+oldH[i]);}
   float gap=8,slot=(max-min-3*gap)/4;if(slot<24)throw new InvalidOperationException("Unexpected profile button layout");var order=new List<int>{0,1,2};order.Sort((a,b)=>(horizontal?oldX[a]:oldY[a]).CompareTo(horizontal?oldX[b]:oldY[b]));
   for(int k=0;k<4;k++){IObject b=k==3?entry:originals[order[k]];float x=horizontal?min+k*(slot+gap):oldX[order[0]],y=horizontal?oldY[order[0]]:min+k*(slot+gap);NativeUI.Call(b,"SetXY",x,y);NativeUI.Call(b,"SetSize",horizontal?slot:oldW[order[0]],horizontal?oldH[order[0]]:slot);}
  }
  void Bind(IObject button,string method){
   var info=GetType().GetMethod(method,System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public);
   if(info==null)throw new MissingMethodException(method);
   // This is a CoreCLR-only Action. Never convert it into an IL2CPP delegate.
   var action=(Action)System.Delegate.CreateDelegate(typeof(Action),this,info);
   Bind(button,action,method);
  }
  void Bind(IObject button,Action action,[System.Runtime.CompilerServices.CallerMemberName]string operation=null){clicks[button.Pointer]=new ClickBinding{Button=button,Action=action,Operation=operation};}
  int heldReplayDirection;
  float replayRepeatAt;
  int ReplayArrow(IntPtr target){
   if(target==IntPtr.Zero||!open||!replayView||replayDetail)return 0;
   return replayPrev!=null&&target==replayPrev.Pointer?-1:replayNext!=null&&target==replayNext.Pointer?1:0;
  }
  internal void PollPointer(){
   if(!open&&!entryInteractive){pressed=IntPtr.Zero;return;}
   using(RuntimeDiagnostics.Measure("hover_scroll")){PollDropdownScroll();PollReplayStatusScroll();PollHover();}
   bool down=Input.GetMouseButtonDown(0),up=Input.GetMouseButtonUp(0);
   if(up||down)heldReplayDirection=0;
   if(!down&&!up){
    if(heldReplayDirection==0)return;
    if(!open||!replayView||replayDetail||!Input.GetMouseButton(0)){heldReplayDirection=0;pressed=IntPtr.Zero;return;}
    if(Time.realtimeSinceStartup<replayRepeatAt||replayBoundaryDirection!=0)return;
   }
   if(owner<=0||clicks.Count==0)return;
   var root=NativeUI.Static("FairyGUI.GRoot","inst");var hit=NativeUI.Get(root,"touchTarget");bool insideDropdown=Within(hit,dropdown);IntPtr target=IntPtr.Zero;if(open&&!Within(hit,window)&&!Within(hit,cameraButton)){if(down){pressed=IntPtr.Zero;CloseDropdown();}heldReplayDirection=0;return;}
   for(int i=0;hit!=null&&i<24;i++,hit=NativeUI.Get(hit,"parent")){
    if(clicks.TryGetValue(hit.Pointer,out var binding)&&!NativeUI.Bool(binding.Button,"isDisposed")&&NativeUI.Bool(binding.Button,"onStage")&&NativeUI.Bool(binding.Button,"visible")){target=hit.Pointer;break;}
   }
   if(down){if(dropdown!=null&&!insideDropdown&&target!=(modeButton?.Pointer??IntPtr.Zero)&&target!=(mapButton?.Pointer??IntPtr.Zero)&&target!=(heroButton?.Pointer??IntPtr.Zero)&&target!=(difficultyButton?.Pointer??IntPtr.Zero))CloseDropdown();pressed=target;
    heldReplayDirection=ReplayArrow(target);
    if(heldReplayDirection!=0){replayRepeatAt=Time.realtimeSinceStartup+.35f;replayNextStep=replayRepeatAt+1.1f;}
   }
   if(!down&&!up&&heldReplayDirection!=0){
    pressed=IntPtr.Zero;
    if(ReplayArrow(target)!=heldReplayDirection){heldReplayDirection=0;return;}
    replayRepeatAt=Time.realtimeSinceStartup+.10f;
    RuntimeDiagnostics.ActionName(heldReplayDirection>0?"hold_next":"hold_previous");
    MoveReplayRecord(heldReplayDirection);return;
   }
   if(up){var previous=pressed;pressed=IntPtr.Zero;if(previous!=IntPtr.Zero&&target==previous&&clicks.TryGetValue(target,out var binding)){
    int arrow=ReplayArrow(target);
    RuntimeDiagnostics.ActionName(arrow>0?"replay_next":arrow<0?"replay_previous":binding.Operation);
    using(RuntimeDiagnostics.Measure("click"))binding.Action();
   }}
  }
  readonly List<IntPtr> deadClicks=new List<IntPtr>();
  void PruneClicks(){var dead=deadClicks;dead.Clear();foreach(var pair in clicks)if(NativeUI.Bool(pair.Value.Button,"isDisposed"))dead.Add(pair.Key);foreach(var key in dead){clicks.Remove(key);paints.Remove(key);buffTooltipNames.Remove(key);itemTooltipColors.Remove(key);if(hover==key)hover=IntPtr.Zero;}}
  IObject NewProfileEntry(IObject parent,string title,string method,float x,float y,float w,float h){var b=NativeUI.CallStatic("FairyGUI.UIPackage","CreateObjectFromURL",templateUrl);NativeUI.Set(b,"title",title);NativeUI.Set(b,"selectedTitle",title);NativeUI.Set(b,"relatedController",null);NativeUI.Set(b,"mode",0);NativeUI.Set(b,"selected",false);NativeUI.Call(b,"SetXY",x,y);NativeUI.Call(b,"SetSize",w,h);if(method!=null)Bind(b,method);NativeUI.Call(parent,"AddChild",b);return b;}
  IObject NewButton(IObject parent,string title,string method,float x,float y,float w,float h){
   if(NativeUI.Same(parent,pane)&&!StatsLayout.Contains(x,y,w,h,W,H))throw new InvalidOperationException("Control outside statistics panel");
   var b=Component(parent,x,y,w,h);NativeUI.Set(b,"opaque",true);bool primary=method=="RefreshStats";
   Round(b,0,0,w,h,line,11);var bg=Round(b,1,1,w-2,h-2,Color.white,10);var text=Label(b,title,14,(h-26)/2,w-28,26,18,true);
   var format=NativeUI.Get(text,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(text,"textFormat",format);
   paints[b.Pointer]=new ButtonPaint{Background=bg,Text=text,Primary=primary};Paint(b.Pointer,false);if(method!=null)Bind(b,method);return b;
  }
  IObject Round(IObject parent,float x,float y,float w,float h,Color fill,float radius){var graph=NativeUI.New("FairyGUI.GGraph");NativeUI.Call(graph,"SetXY",x,y);NativeUI.Call(graph,"SetSize",w,h);var radii=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<float>(new float[]{radius,radius,radius,radius});NativeUI.Call(graph,"DrawRoundRect",w,h,fill,new IObject(radii.Pointer));NativeUI.Set(graph,"touchable",false);NativeUI.Call(parent,"AddChild",graph);return graph;}
  void TextColor(IObject text,Color color){var format=NativeUI.Get(text,"textFormat");NativeUI.Set(format,"color",color);NativeUI.Set(text,"textFormat",format);}
  void ApplyMetricFont(IObject text,bool bold=false){
   if(metricFont==null)return;
   var format=NativeUI.Get(text,"textFormat");
   NativeUI.Set(format,"font",metricFont);NativeUI.Set(format,"bold",bold);
   NativeUI.Set(text,"textFormat",format);
  }
  void Paint(IntPtr key,bool over){
   if(!paints.TryGetValue(key,out var p))return;
   if(p.MenuBars!=null){var color=over?lime:Color.white;TextColor(p.Text,color);foreach(var bar in p.MenuBars)NativeUI.Set(bar,"color",color);return;}
   if(p.Navigation){
    NativeUI.Set(p.Underline,"visible",p.Selected);
    TextColor(p.Text,p.Selected||over?accent:ink);
    return;
   }
   if(p.Filter){
    NativeUI.Set(p.Border,"color",p.Selected||over?accent:line);
    NativeUI.Set(p.Background,"color",Color.white);
    TextColor(p.Text,p.Selected?accent:ink);
    return;
   }
   if(p.Dropdown){
    NativeUI.Set(p.Background,"color",p.Selected?lavender:over?sectionBackground:Color.white);
    TextColor(p.Text,p.Selected?accent:ink);
    NativeUI.Set(p.Check,"visible",p.Selected);
    return;
   }
   if(p.Pagination){
    NativeUI.Set(p.Background,"visible",over&&p.Enabled);
    TextColor(p.Text,p.Enabled?(p.Destructive?Rgb(0xC74454):ink):line);
    return;
   }
   if(p.Segmented){
    NativeUI.Set(p.Background,"visible",p.Selected||over);
    NativeUI.Set(p.Background,"color",p.Selected?Color.white:paper);
    TextColor(p.Text,p.Selected?ink:Rgb(0x716A7A));
    return;
   }
   if(p.MetricRow){
    NativeUI.Set(p.Background,"color",over?sectionBackground:Color.white);
    TextColor(p.Arrow,over?ink:Rgb(0xB2AAB9));
    return;
   }
   NativeUI.Set(p.Background,"color",p.Selected?lime:p.Primary?(over?pink:accent):(over?rose:Color.white));
   TextColor(p.Text,p.Primary&&!p.Selected?Color.white:ink);
  }
  IObject NavigationTab(string title,string method,float x,float y,float width,float height,int size){
   var button=Component(pane,x,y,width,height);
   NativeUI.Set(button,"opaque",true);
   var text=Label(button,title,8,1,width-16,height-6,size);
   if(navigationFont!=null){
    var format=NativeUI.Get(text,"textFormat");
    NativeUI.Set(format,"font",navigationFont);
    NativeUI.Set(text,"textFormat",format);
   }
   NativeUI.Set(text,"autoSize",0);
   NativeUI.Set(text,"verticalAlign","Middle");
   var underline=Round(button,8,height-3,width-16,3,accent,1);
   paints[button.Pointer]=new ButtonPaint{Text=text,Underline=underline,Navigation=true};
   Paint(button.Pointer,false);Bind(button,method);
   return button;
  }
  IObject FilterField(string label,string title,string method,float x,float width){
   Label(pane,label,x,180,width,17,12);
   var button=Component(pane,x,199,width,29);
   NativeUI.Set(button,"opaque",true);
   var border=Round(button,0,0,width,29,line,4);
   var background=Round(button,1,1,width-2,27,Color.white,3);
   var text=Label(button,title,9,2,width-30,25,15);
   Label(button,"▾",width-21,2,16,25,15);
   paints[button.Pointer]=new ButtonPaint{Border=border,Background=background,Text=text,Filter=true};
   Bind(button,method);return button;
  }
  IObject SegmentedTab(IObject group,string title,string method,float x,float width){
   var button=Component(group,x,4,width,28);
   NativeUI.Set(button,"opaque",true);
   var background=Round(button,0,0,width,28,Color.white,6);
   var text=Label(button,title,7,1,width-14,26,16);
   var format=NativeUI.Get(text,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(text,"textFormat",format);
   paints[button.Pointer]=new ButtonPaint{Background=background,Text=text,Segmented=true};
   Paint(button.Pointer,false);Bind(button,method);
   return button;
  }
  void LayoutNavigation(){
   bool summary=tab==0||recordMatch;
   bool statistics=tab!=3&&!summary;
   SetButtonSelected(tabs[3],tab==3&&!recordMatch);
   SetButtonSelected(tabs[0],summary);
   SetButtonSelected(statisticsTab,statistics);
   foreach(int i in new[]{4,1,2}){
    NativeUI.Set(tabs[i],"visible",statistics);
    SetButtonSelected(tabs[i],i==(recordMatch?0:tab));
   }
  }
  void SetButtonText(IObject b,string title){if(b!=null&&paints.TryGetValue(b.Pointer,out var p))NativeUI.Set(p.Text,"text",title);}
  void SetButtonSelected(IObject b,bool selected){if(b!=null&&paints.TryGetValue(b.Pointer,out var p)){if(p.Selected==selected)return;p.Selected=selected;Paint(b.Pointer,hover==b.Pointer);}}
  void PollHover(){if((!open&&entry==null)||Time.realtimeSinceStartup<nextHover)return;nextHover=Time.realtimeSinceStartup+.06f;var hit=NativeUI.Get(NativeUI.Static("FairyGUI.GRoot","inst"),"touchTarget");PollBuffTooltip(hit);IntPtr target=IntPtr.Zero;for(int i=0;hit!=null&&i<24;i++,hit=NativeUI.Get(hit,"parent"))if(paints.ContainsKey(hit.Pointer)){target=hit.Pointer;break;}if(target==hover)return;var old=hover;hover=target;if(old!=IntPtr.Zero)Paint(old,false);if(target!=IntPtr.Zero)Paint(target,true);}
  IObject Component(IObject parent,float x,float y,float w,float h){var c=NativeUI.New("FairyGUI.GComponent");NativeUI.Call(c,"SetXY",x,y);NativeUI.Call(c,"SetSize",w,h);if(parent!=null)NativeUI.Call(parent,"AddChild",c);return c;}
  void Rect(IObject parent,float x,float y,float w,float h,Color fill){var graph=NativeUI.New("FairyGUI.GGraph");NativeUI.Call(graph,"SetXY",x,y);NativeUI.Call(graph,"SetSize",w,h);NativeUI.Call(graph,"DrawRect",w,h,1,line,fill);NativeUI.Set(graph,"touchable",false);NativeUI.Call(parent,"AddChild",graph);}
  IObject Label(IObject parent,string value,float x,float y,float w,float h,int size=19,bool bold=false){var t=NativeUI.New("FairyGUI.GTextField");var format=NativeUI.New("FairyGUI.TextFormat");if(font!=null)NativeUI.Set(format,"font",font);NativeUI.Set(format,"size",size);NativeUI.Set(format,"color",ink);NativeUI.Set(format,"bold",bold&&size>=24);NativeUI.Set(t,"textFormat",format);NativeUI.Set(t,"autoSize",3);NativeUI.Set(t,"singleLine",true);NativeUI.Set(t,"touchable",false);NativeUI.Call(t,"SetXY",x,y);NativeUI.Call(t,"SetSize",w,h);NativeUI.Set(t,"text",value??"");NativeUI.Call(parent,"AddChild",t);return t;}
  void Build(){DisposeCaptureChrome();
   navigationFont=null;
   try{
    foreach(string installed in UnityEngine.Font.GetOSInstalledFontNames()){
     if(string.Equals(installed,"Malgun Gothic",StringComparison.OrdinalIgnoreCase)){
      navigationFont=installed;break;
     }
    }
   }catch(Exception error){RuntimeDiagnostics.Error("stats.navigation_font",error);}
   metricFont=BundledUIFont.Load();
   if(metricFont==null){metricFont=navigationFont;RuntimeDiagnostics.Event("bundled_ui_font_fallback",metricFont==null?"game":"navigation");}
   window=NativeUI.New("FairyGUI.Window");pane=Component(null,0,0,W,H);NativeUI.Set(pane,"opaque",true);
   Round(pane,0,0,W,H,paper,24);Round(pane,0,0,W,9,pink,4);Round(pane,18,18,214,82,lavender,18);
   Label(pane,"내 전적",34,20,190,38,31,true);var collectionButton=QuietAction(pane,"수집 상태 확인 중",()=>{if(collectionFailures.Length>0){failurePage=0;DrawFailures();}},32,56,200,22,12,"수집 실패 목록");collectionLabel=paints[collectionButton.Pointer].Text;NativeUI.Call(collectionLabel,"SetXY",3f,2f);NativeUI.Call(collectionLabel,"SetSize",195f,18f);var collectionFormat=NativeUI.Get(collectionLabel,"textFormat");NativeUI.Set(collectionFormat,"align",0);NativeUI.Set(collectionLabel,"textFormat",collectionFormat);shownCollectionLabel=shownCollectionKind=null;status=Label(pane,"플레이 기록 확인 중",35,79,195,18,12);
   Round(pane,255,18,345,82,rose,16);Round(pane,610,18,350,82,lavender,16);
   var a=Label(pane,"PvE · 협력전",271,27,310,23,14,true);TextColor(a,pink);pveSummary=Label(pane,"기록 확인 중",271,54,313,29,20,true);
   var b=Label(pane,"PvP · 경쟁전",626,27,310,23,14,true);TextColor(b,accent);pvpSummary=Label(pane,"기록 확인 중",626,54,318,29,20,true);
   NewButton(pane,"닫기","CloseStats",980,30,108,48);
   Round(pane,34,143,1054,1,line,0);
   tabs=new IObject[5];
   tabs[3]=NavigationTab("경기목록","TabHistory",34,108,170,35,22);
   tabs[0]=NavigationTab("요약","TabAll",224,108,122,35,22);
   statisticsTab=NavigationTab("통계","TabStatistics",366,108,122,35,22);
   string[] scopeNames={"전체 통계","맵별","캐릭터별"};
   string[] scopeEvents={"TabOverall","TabMaps","TabHeroes"};
   int[] scopeOrder={4,1,2};
   for(int i=0;i<3;i++)tabs[scopeOrder[i]]=NavigationTab(scopeNames[i],scopeEvents[i],34+i*154,148,144,28,17);
   modeButton=FilterField("모드","전체 모드","NextMode",34,225);
   mapButton=FilterField("맵","전체 맵","NextMap",269,300);
   heroButton=FilterField("캐릭터","전체 캐릭터","NextHero",579,250);
   difficultyButton=FilterField("난이도","전체 난이도","NextDifficulty",839,249);
   refreshButton=QuietAction(pane,"↻",RefreshStats,1052,107,36,36,24,"통계 새로고침");
   if(navigationFont!=null){
    var refreshFormat=NativeUI.Get(paints[refreshButton.Pointer].Text,"textFormat");
    NativeUI.Set(refreshFormat,"font",navigationFont);
    NativeUI.Set(paints[refreshButton.Pointer].Text,"textFormat",refreshFormat);
   }
   cacheNotice=QuietAction(pane,"",()=>{cacheRefreshFailed=false;Request();UpdateCacheNotice();},530,108,510,32,13);NativeUI.Set(cacheNotice,"visible",false);
   contentTabGroup=Component(pane,34,237,648,36);Round(contentTabGroup,0,0,648,36,sectionBackground,9);
   matchTabGroup=Component(pane,386,237,702,36);Round(matchTabGroup,0,0,702,36,sectionBackground,9);
   string[] contentNames={"기본 통계","카드","칩","주사위"};string[] contentEvents={"ShowBasic","ShowCards","ShowChips","ShowDice"};
   contentTabs=new IObject[4];matchContentTabs=new IObject[6];
   for(int i=0;i<4;i++){
    contentTabs[i]=SegmentedTab(contentTabGroup,contentNames[i],contentEvents[i],4+i*160,160);
    matchContentTabs[i]=SegmentedTab(matchTabGroup,i==0?"경기통계":contentNames[i],contentEvents[i],120+i*116,114);
   }
   matchContentTabs[4]=SegmentedTab(matchTabGroup,"리플레이","ShowReplay",584,114);
   matchContentTabs[5]=SegmentedTab(matchTabGroup,"결과","ShowMatchResult",4,114);
   matchBack=QuietAction(pane,"‹ 경기목록으로",BackToList,34,237,198,36);
   var backText=paints[matchBack.Pointer].Text;
   NativeUI.Call(backText,"SetXY",10f,5f);NativeUI.Call(backText,"SetSize",178f,26f);
   var backFormat=NativeUI.Get(backText,"textFormat");
   NativeUI.Set(backFormat,"size",16);NativeUI.Set(backFormat,"align",0);
   NativeUI.Set(backText,"textFormat",backFormat);
   contextBack=NewButton(pane,"전체 목록으로","BackToList",710,237,240,36);
   Round(pane,29,281,1064,400,lavender,16);body=Component(pane,34,287,1054,StatsLayout.TableHeight);Label(body,"통계를 불러오는 중입니다…",15,24,1000,35,22);
   footer=Label(pane,"",34,697,770,28,14);
   previousButton=PageArrow("‹","PreviousPage",842);
   pageCounter=Label(pane,"",884,698,148,28,16);
   var counterFormat=NativeUI.Get(pageCounter,"textFormat");NativeUI.Set(counterFormat,"align",1);NativeUI.Set(pageCounter,"textFormat",counterFormat);
   nextButton=PageArrow("›","NextPage",1038);
   NativeUI.Set(window,"contentPane",pane);NativeUI.Set(window,"modal",true);NativeUI.Set(window,"name","astral_personal_window");
  }
  public void OpenStats(){
   using var timing=RuntimeDiagnostics.Measure("open_stats");try{CloseFailures();collectionFailures=new CollectionFailure[0];failureStamp=null;metricCache.Clear();metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;if(owner<=0||!IsHomeScreen())return;RuntimeDiagnostics.View(true);placement.Invalidate();nextFit=0;if(window==null||NativeUI.Bool(window,"isDisposed"))Build();EnsureFrontOrder();windowHidden=false;NativeUI.Call(window,"Show");NativeUI.Call(window,"BringToFront");open=true;catalogGeneration=RuntimeGameCatalog.Generation;nextCollectionRead=0;BlockProfile();Fit();selected=-1;cardKey=null;replayView=replayPlaying=false;diceView=chipView=cardView=false;revisionValue=0;CheckRevision(true);TryRestoreCachedView();Request();nextRead=0;Render();UpdateCacheNotice();}catch(Exception e){RuntimeDiagnostics.Error("profile.open",e);Plugin.Instance.Log.LogWarning("Could not open statistics: "+e.GetType().Name+" / "+e.Message);Diagnostic("open_failed");CloseStats();if(window!=null){try{NativeUI.Call(window,"Dispose");}catch{}window=null;}}}
  public void CloseStats(){
   DiscardDataReads();
   heldReplayDirection=0;pressed=IntPtr.Zero;drawnGame=null;metricChildren=0;ResetReplayBoard();
   ClearReplayRounds();
   HideBuffTooltip();
   pendingReplayCopy=null;
   captureImage=null;captureFrame=-1;toastUntil=0;if(cameraButton!=null&&!NativeUI.Bool(cameraButton,"isDisposed"))NativeUI.Set(cameraButton,"visible",false);if(captureToast!=null&&!NativeUI.Bool(captureToast,"isDisposed"))NativeUI.Set(captureToast,"visible",false);
   CancelParticipantPrefetch();awaitingSnapshot=false;refreshDue=0;if(open)WriteClosedRequest();RuntimeDiagnostics.View(false);if(!open&&windowHidden&&shield==null&&blockedProfile==null&&dropdown==null)return;
   diceView=false;chipView=false;selectedPlayer=0;portraits.Clear();cardView=false;cardKey=null;
   try{CloseDropdown();}finally{ReleaseModal();open=false;selected=-1;if(window==null)windowHidden=true;else try{if(!NativeUI.Bool(window,"isDisposed"))NativeUI.Call(window,"Hide");windowHidden=true;}catch{}}
  }
  void EnsureFrontOrder(){if(window==null||lobby==null)return;long order=0;var ancestor=lobby;for(int depth=0;ancestor!=null&&depth<32;depth++,ancestor=NativeUI.Get(ancestor,"parent"))order=Math.Max(order,NativeUI.Long(ancestor,"sortingOrder"));int target=(int)Math.Min(int.MaxValue-3,Math.Max(0,order)+2);if(NativeUI.Long(window,"sortingOrder")!=target)NativeUI.Set(window,"sortingOrder",target);}
  void BlockProfile(){if(blockedProfile!=null||lobby==null)return;blockedProfile=lobby;savedProfileTouchable=NativeUI.Bool(lobby,"touchable");NativeUI.Set(lobby,"touchable",false);}
  void ReleaseModal(){if(shield!=null){try{NativeUI.Call(shield,"Dispose");}catch{}shield=shieldPaint=null;shieldWidth=shieldHeight=0;shieldOrder=int.MinValue;}if(blockedProfile!=null){try{if(!NativeUI.Bool(blockedProfile,"isDisposed"))NativeUI.Set(blockedProfile,"touchable",savedProfileTouchable);}catch{}blockedProfile=null;}}
  void Fit(){
   using var timing=RuntimeDiagnostics.Measure("window_fit");
   EnsureFrontOrder();var root=NativeUI.Static("FairyGUI.GRoot","inst");float rw=NativeUI.Float(root,"width"),rh=NativeUI.Float(root,"height");if(rw<=0||rh<=0)return;
   if(shield==null){shield=Component(root,0,0,rw,rh);NativeUI.Set(shield,"opaque",true);NativeUI.Set(shield,"name","astral_personal_input_shield");shieldPaint=NativeUI.New("FairyGUI.GGraph");NativeUI.Set(shieldPaint,"touchable",false);NativeUI.Call(shield,"AddChild",shieldPaint);}
   int order=(int)NativeUI.Long(window,"sortingOrder");int targetOrder=Math.Max(0,order-1);if(shieldOrder!=targetOrder){NativeUI.Set(shield,"sortingOrder",targetOrder);shieldOrder=targetOrder;}
   if(Math.Abs(rw-shieldWidth)>.1f||Math.Abs(rh-shieldHeight)>.1f){NativeUI.Call(shield,"SetSize",rw,rh);NativeUI.Call(shieldPaint,"SetSize",rw,rh);NativeUI.Call(shieldPaint,"DrawRect",rw,rh,0,new Color(0,0,0,0),new Color(.14f,.05f,.25f,.84f));shieldWidth=rw;shieldHeight=rh;}
   var bounds=StatsLayout.Fit(rw,rh);FitCaptureChrome(root,bounds,rw);if(placement.Changed(rw,rh,bounds)){try{NativeUI.Call(window,"SetScale",bounds.Scale,bounds.Scale);NativeUI.Call(window,"SetXY",bounds.X,bounds.Y);RuntimeDiagnostics.Event("window_refit");}catch{placement.Invalidate();throw;}}
  }
  void DisposeCaptureChrome(){
   pendingReplayCopy=null;
   captureImage=null;captureFrame=-1;toastUntil=0;capturePlacement.Invalidate();
   if(cameraButton!=null){var pointer=cameraButton.Pointer;clicks.Remove(pointer);paints.Remove(pointer);if(hover==pointer)hover=IntPtr.Zero;if(pressed==pointer)pressed=IntPtr.Zero;try{if(!NativeUI.Bool(cameraButton,"isDisposed"))NativeUI.Call(cameraButton,"Dispose");}catch{}}
   if(captureToast!=null)try{if(!NativeUI.Bool(captureToast,"isDisposed"))NativeUI.Call(captureToast,"Dispose");}catch{}
   cameraButton=captureToast=captureToastText=null;
  }
  void FitCaptureChrome(IObject root,ModalBounds bounds,float rootWidth){
   if(cameraButton==null||NativeUI.Bool(cameraButton,"isDisposed")){
    capturePlacement.Invalidate();cameraButton=NewButton(root,"","CaptureStats",0,0,40,40);NativeUI.Set(cameraButton,"name","astral_stats_capture");NativeUI.Set(cameraButton,"tooltips","전적창 캡처");
    Round(cameraButton,8,14,24,17,ink,4);Round(cameraButton,13,9,11,7,ink,2);Round(cameraButton,15,17,10,10,Color.white,5);
   }
   if(captureToast==null||NativeUI.Bool(captureToast,"isDisposed")){
    capturePlacement.Invalidate();captureToast=Component(root,0,0,360,40);NativeUI.Set(captureToast,"touchable",false);Round(captureToast,0,0,360,40,lavender,12);captureToastText=Label(captureToast,"",12,8,336,26,17);var format=NativeUI.Get(captureToastText,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(captureToastText,"textFormat",format);
   }
   int order=(int)NativeUI.Long(window,"sortingOrder");if(NativeUI.Long(cameraButton,"sortingOrder")!=order+1)NativeUI.Set(cameraButton,"sortingOrder",order+1);if(NativeUI.Long(captureToast,"sortingOrder")!=order+2)NativeUI.Set(captureToast,"sortingOrder",order+2);
   if(capturePlacement.Changed(rootWidth,NativeUI.Float(root,"height"),bounds)){
   NativeUI.Call(cameraButton,"SetScale",bounds.Scale,bounds.Scale);NativeUI.Call(cameraButton,"SetXY",Math.Max(4,bounds.X-40*bounds.Scale),Math.Max(4,bounds.Y+8*bounds.Scale));
   NativeUI.Call(captureToast,"SetScale",bounds.Scale,bounds.Scale);NativeUI.Call(captureToast,"SetXY",Math.Max(4,Math.Min(rootWidth-360*bounds.Scale-4,bounds.X+(bounds.Width-360*bounds.Scale)/2)),Math.Max(4,bounds.Y-48*bounds.Scale));
   }
   bool cameraVisible=captureFrame<0,toastVisible=toastUntil>Time.realtimeSinceStartup&&captureFrame<0;if(NativeUI.Bool(cameraButton,"visible")!=cameraVisible)NativeUI.Set(cameraButton,"visible",cameraVisible);if(NativeUI.Bool(captureToast,"visible")!=toastVisible)NativeUI.Set(captureToast,"visible",toastVisible);
  }
  public void CaptureStats(){
   pendingReplayCopy=null;
   if(!open||captureFrame>=0)return;CloseDropdown();captureImage=null;toastUntil=0;captureFrame=Time.frameCount+2;captureDeadline=Time.realtimeSinceStartup+1.5f;nextClipboardTry=0;
   if(cameraButton!=null)NativeUI.Set(cameraButton,"visible",false);if(captureToast!=null)NativeUI.Set(captureToast,"visible",false);
  }
  void CaptureNotice(string message){captureImage=null;captureFrame=-1;NativeUI.Set(captureToastText,"text",message);toastUntil=Time.realtimeSinceStartup+1.8f;if(cameraButton!=null)NativeUI.Set(cameraButton,"visible",true);NativeUI.Set(captureToast,"visible",true);}
  void UpdateCapture(float now){
   if(toastUntil>0&&now>=toastUntil){toastUntil=0;if(captureToast!=null)NativeUI.Set(captureToast,"visible",false);}
   if(pendingReplayCopy!=null&&now>=nextReplayCopyTry){
    try{
     if(ScreenshotClipboard.TryCopyText(pendingReplayCopy)){pendingReplayCopy=null;CaptureNotice("리플레이 ID가 복사되었습니다");}
     else if(now>=replayCopyDeadline){pendingReplayCopy=null;CaptureNotice("클립보드를 사용할 수 없습니다");}
     else nextReplayCopyTry=now+.1f;
    }catch(Exception error){pendingReplayCopy=null;RuntimeDiagnostics.Error("stats.copy_replay_id",error);CaptureNotice("리플레이 ID를 복사하지 못했습니다");}
   }
   if(captureFrame<0||Time.frameCount<captureFrame||now<nextClipboardTry)return;
   try{
    if(captureImage==null){var root=NativeUI.Static("FairyGUI.GRoot","inst");captureImage=ScreenshotClipboard.Capture(NativeUI.Float(root,"width"),NativeUI.Float(root,"height"),NativeUI.Float(window,"x"),NativeUI.Float(window,"y"),W*NativeUI.Float(window,"scaleX"),H*NativeUI.Float(window,"scaleY"));}
    if(ScreenshotClipboard.TryCopy(captureImage)){RuntimeDiagnostics.Event("stats_copied_to_clipboard");CaptureNotice("클립보드에 캡처되었습니다");}
    else if(now>=captureDeadline)CaptureNotice("클립보드를 사용할 수 없습니다");else nextClipboardTry=now+.1f;
   }catch(Exception error){RuntimeDiagnostics.Error("stats.capture",error);CaptureNotice("전적창을 캡처하지 못했습니다");}
  }
  void DownloadReplay(string replayId){
   if(!open||owner<=0||replayDownloadAwaiter!=null||string.IsNullOrEmpty(replayId)||replayId.Length<10||replayId.Length>24)return;
   foreach(char digit in replayId)if(digit<'0'||digit>'9')return;
   try{
    var logic=NativeUI.Get(NativeUI.Static("GameLogic.GameLogicManager","inst"),"replay");
    if(logic==null)throw new InvalidOperationException("Replay logic unavailable");
    if(NativeValue.Boolean(NativeUI.Call(logic,"IsReplayCached",replayId))){CaptureNotice("이미 다운로드된 리플레이입니다");return;}
    var task=NativeUI.Call(logic,"TryLoadReplayFile",replayId,true);
    var awaiter=NativeUI.Call(task,"GetAwaiter");if(awaiter==null)throw new InvalidOperationException("Replay task unavailable");
    replayDownloadAwaiter=awaiter;replayDownloading=replayId;replayDownloadOwner=owner;nextReplayDownloadRead=0;
    RuntimeDiagnostics.Event("replay_download_requested");Render();
   }catch(Exception error){RuntimeDiagnostics.Error("stats.replay_download",error);CaptureNotice("리플레이 다운로드를 시작하지 못했습니다");}
  }
  void UpdateReplayDownload(float now){
   if(replayDownloadAwaiter==null||now<nextReplayDownloadRead)return;nextReplayDownloadRead=now+.2f;
   try{
    if(!NativeUI.Bool(replayDownloadAwaiter,"IsCompleted"))return;
    var awaiter=replayDownloadAwaiter;string replayId=replayDownloading;replayDownloadAwaiter=null;replayDownloading=null;
    var result=NativeUI.Call(awaiter,"GetResult");var status=NativeUI.Get(result,"Item2");if(status==null)throw new InvalidOperationException("Replay result unavailable");int failure=(int)NativeValue.Integer(status);
    if(failure==0){var logic=NativeUI.Get(NativeUI.Static("GameLogic.GameLogicManager","inst"),"replay");if(!NativeValue.Boolean(NativeUI.Call(logic,"IsReplayCached",replayId)))throw new InvalidOperationException("Replay file unavailable");}
    if(open&&owner==replayDownloadOwner){Render();CaptureNotice(failure==0?"리플레이 다운로드가 완료되었습니다":failure==3?"게임의 리플레이 저장 개수가 가득 찼습니다":"리플레이를 다운로드하지 못했습니다");}
    RuntimeDiagnostics.Event(failure==0?"replay_download_complete":"replay_download_failed");
   }catch(Exception error){replayDownloadAwaiter=null;replayDownloading=null;RuntimeDiagnostics.Error("stats.replay_download",error);if(open&&owner==replayDownloadOwner){Render();CaptureNotice("리플레이를 다운로드하지 못했습니다");}}
  }
  IObject loadingProgress,loadingBar,loadingTrack,loadingHint;
  void DrawLoadingProgress(float x,float y,float width,int size=17){
   loadingProgress=Label(body,"",x,y,width,28,size);
   loadingTrack=Round(body,x,y+38,width,8,lavender,4);NativeUI.Set(loadingTrack,"visible",false);loadingBar=Round(body,x,y+38,width,8,accent,4);NativeUI.Set(loadingBar,"visible",false);
   loadingHint=Label(body,"게임을 플레이하는 동안에도 분석은 계속됩니다.",x,y+60,width,32,14);NativeUI.Set(loadingHint,"singleLine",false);NativeUI.Set(loadingHint,"visible",false);
  }
  void ReadCollectionStatus(){
   if(!open)return;
   if(!statusRead.Busy){
    string root=Plugin.Instance.DataDir;
    statusRead.Start(()=>UiStatusRead.Load(root));
   }
   if(lastStatus!=null)ApplyCollectionStatus();
  }
  void ApplyCollectionStatus(){
   using var timing=RuntimeDiagnostics.Measure("collection_status");
   if(collectionLabel==null)return;string label="수집 준비 중",kind="waiting";int? progressDone=null,progressTotal=null;
   var state=lastStatus.Collection;long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();if(state!=null&&state.schema==1&&state.owner_id==owner&&now-state.heartbeat>=-5&&now-state.heartbeat<=45&&!string.IsNullOrEmpty(state.label)&&state.label.Length<=80){label=state.label;kind=state.kind;progressDone=state.progress_done;progressTotal=state.progress_total;collectionFailures=state.failures??new CollectionFailure[0];string stamp=lastStatus.FailureStamp;if(stamp!=failureStamp){failureStamp=stamp;if(failurePane!=null)DrawFailures();}}else if(state!=null&&state.owner_id==owner)label="수집 상태 확인 중";
   if(loadingProgress!=null)NativeUI.Set(loadingProgress,"text",kind=="ready"?"화면 통계 응답을 기다리는 중":label);
   if(loadingBar!=null){bool known=progressDone.HasValue&&progressTotal.HasValue&&progressDone.Value>=0&&progressTotal.Value>0;NativeUI.Set(loadingBar,"visible",known);if(loadingTrack!=null)NativeUI.Set(loadingTrack,"visible",known);if(loadingHint!=null)NativeUI.Set(loadingHint,"visible",known);if(known){float fraction=Math.Max(0f,Math.Min(1f,(float)progressDone.Value/progressTotal.Value));NativeUI.Call(loadingBar,"SetScale",fraction,1f);}}
   if(open&&snapshot==null){bool waiting=awaitingSnapshot;if(TryRestoreCachedView()){awaitingSnapshot=waiting;Render();}}
   cachePendingWork=(progressTotal.HasValue&&progressDone.HasValue&&progressDone.Value<progressTotal.Value)||kind=="retry"||label.StartsWith("수집 대기",StringComparison.Ordinal)||label.StartsWith("리플레이 받는 중",StringComparison.Ordinal)||label.StartsWith("경기 분석 중",StringComparison.Ordinal);
   cacheRefreshPhase=null;
   var cacheState=lastStatus.Cache;long age=DateTimeOffset.UtcNow.ToUnixTimeSeconds()-(cacheState?.heartbeat??0);if(cacheState!=null&&cacheState.schema==1&&cacheState.owner_id==owner&&cacheState.revision==revisionValue&&age>=-5&&age<=45){cacheRefreshPhase=cacheState.phase;if(cacheState.phase=="failed")cacheRefreshFailed=true;else if(cacheState.phase=="refreshing")cacheRefreshFailed=false;}
   UpdateCacheNotice();
   string displayLabel=label+(collectionFailures.Length>0&&kind=="attention"?"  ›":"");
   if(shownCollectionLabel!=displayLabel){NativeUI.Set(collectionLabel,"text",displayLabel);shownCollectionLabel=displayLabel;}if(shownCollectionKind!=kind){shownCollectionKind=kind;TextColor(collectionLabel,kind=="ready"?Rgb(0x236B45):kind=="attention"||kind=="retry"?Rgb(0x927019):kind=="working"?accent:ink);}
  }
  void CloseFailures(){if(failurePane!=null){NativeUI.Call(failurePane,"Dispose");failurePane=null;PruneClicks();if(open)UpdatePagination();}}
  void DrawFailures(bool confirmExclude=false){
   CloseFailures();failurePane=Component(pane,34,237,1054,440);NativeUI.Set(failurePane,"opaque",true);Round(failurePane,0,0,1054,440,paper,12);UpdatePagination();
   QuietAction(failurePane,"‹ 돌아가기",CloseFailures,8,4,132,32,16);
   Label(failurePane,"수집 실패 목록",160,7,230,30,20,true);
   var targets=new List<string>();
   foreach(var entry in collectionFailures)if(!entry.processing)targets.Add(entry.replay_id);
   if(targets.Count>0){
    if(confirmExclude){
     Label(failurePane,"전체 "+targets.Count+"건을 수집에서 제외할까요?",360,9,272,26,14,true);
     QuietAction(failurePane,"취소",()=>DrawFailures(),636,4,80,32,15);
    }else{
     QuietAction(failurePane,"모두 다운로드",()=>SendCollectionRequest(null,targets,false),526,4,152,32,15,"모든 페이지의 실패·재시도 대기 건을 다시 수집합니다");
    }
    var bulkExclude=QuietAction(failurePane,confirmExclude?"제외 확정":"모두 수집제외",()=>{
     if(!confirmExclude){DrawFailures(true);return;}
     SendCollectionRequest(null,targets,true);DrawFailures();
    },confirmExclude?724:694,4,confirmExclude?116:146,32,15,"처리 중인 경기를 제외한 모든 페이지에 적용됩니다");
    paints[bulkExclude.Pointer].Destructive=true;Paint(bulkExclude.Pointer,false);
   }
   int pages=Math.Max(1,(collectionFailures.Length+4)/5);failurePage=Math.Max(0,Math.Min(failurePage,pages-1));
   QuietAction(failurePane,"‹",()=>{if(failurePage>0){failurePage--;DrawFailures();}},864,4,36,32,24);
   Label(failurePane,(failurePage+1)+" / "+pages,906,8,80,26,14);
   QuietAction(failurePane,"›",()=>{if(failurePage+1<pages){failurePage++;DrawFailures();}},998,4,36,32,24);
   if(collectionFailures.Length==0)Label(failurePane,"확인이 필요한 경기가 없습니다.",20,76,950,32,18);
   for(int n=0;n<5&&failurePage*5+n<collectionFailures.Length;n++){
    var item=collectionFailures[failurePage*5+n];float y=52+n*75;
    Round(failurePane,8,y,1038,68,Color.white,8);
    Label(failurePane,(item.date??"")+" · 리플레이 ID "+item.replay_id,22,y+6,830,26,15,true);
    Label(failurePane,item.processing?"다시 수집하는 중입니다…":item.pending?"재시도 대기 · "+item.reason:item.reason,22,y+34,830,24,14);
    var retry=QuietAction(failurePane,item.processing?"처리 중":item.pending?"대기 중":"다시 시도",()=>RetryFailure(item),868,y+17,112,34,16);
    NativeUI.Set(retry,"touchable",!item.pending);
    var exclude=QuietAction(failurePane,"×",()=>RetryFailure(item,true),990,y+17,40,34,24,"수집 대상에서 제외");
    paints[exclude.Pointer].Destructive=true;Paint(exclude.Pointer,false);NativeUI.Set(exclude,"touchable",!item.processing);
   }
  }
  void RetryFailure(CollectionFailure item,bool exclude=false){
   if(item.processing||item.pending&&!exclude)return;
   SendCollectionRequest(item.replay_id,null,exclude);
  }
  void SendCollectionRequest(string replayId,List<string> targets,bool exclude){
   bool bulk=targets!=null;
   if(bulk&&targets.Count==0)return;
   try{string path=Path.Combine(Plugin.Instance.DataDir,"plugin-retry-request.json");if(File.Exists(path)){CaptureNotice("이전 재시도 요청을 처리하고 있습니다");return;}
    var value=new {schema=1,owner_id=owner,replay_id=replayId,replay_ids=targets,action=(exclude?"exclude":"retry")+(bulk?"_all":""),requested_at=DateTimeOffset.UtcNow.ToUnixTimeSeconds()};string temp=path+".part";File.WriteAllText(temp,JsonSerializer.Serialize(value));File.Move(temp,path);Plugin.Instance.StartWorker();CaptureNotice((bulk?targets.Count+"건 ":"")+(exclude?"수집 제외 요청을 보냈습니다":"다시 시도 요청을 보냈습니다"));
   }catch(Exception error){RuntimeDiagnostics.Error("stats.retry",error);CaptureNotice("재시도를 요청하지 못했습니다");}
  }
  long requestId,revisionValue;bool awaitingSnapshot;float responseDeadline,nextRevisionCheck,refreshDue;
  readonly UiReadJob<UiSnapshotRead> snapshotRead=new UiReadJob<UiSnapshotRead>();
  readonly UiReadJob<StatsSnapshot> cacheRead=new UiReadJob<StatsSnapshot>();
  readonly UiReadJob<UiStatusRead> statusRead=new UiReadJob<UiStatusRead>();
  readonly UiReadJob<DataRevision> revisionRead=new UiReadJob<DataRevision>();
  UiStatusRead lastStatus;
  bool revisionBaseline;
  string pendingCacheKey;
  void DiscardDataReads(){
   snapshotRead.Discard();cacheRead.Discard();statusRead.Discard();revisionRead.Discard();
   lastStatus=null;pendingCacheKey=null;
  }
  void CheckRevision(bool baseline=false){
   if(revisionRead.Busy)return;
   revisionBaseline=baseline;
   string root=Plugin.Instance.DataDir;
   revisionRead.Start(()=>UiStatusRead.Read<DataRevision>(root,"plugin-data-revision.json",4096));
  }
  string CurrentCacheKey()=>UiViewCache.Key(owner,tab,mode,map,hero,difficulty,page,sortColumn,sortDescending);
  void PumpDataReads(float now){
   if(revisionRead.Take("revision_read",out var rev)&&open&&rev.schema==1&&rev.owner_id==owner&&rev.revision!=revisionValue){
    revisionValue=rev.revision;
    if(!revisionBaseline){metricCache.Clear();ClearReplayRounds();refreshDue=now+.35f;}
   }
   if(snapshotRead.Take("snapshot_read",out var reply)&&open&&(awaitingSnapshot||prefetchPlayer>0)){
    if(reply.Request==requestId){
     if(reply.Milliseconds>=20)RuntimeDiagnostics.Event("background_read","screen="+DiagnosticScreen+" ms="+reply.Milliseconds.ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+" alloc_bytes="+reply.Bytes);
     ApplySnapshot(reply);
    }else{nextRead=nextParticipantPoll=0;}
   }
   if(cacheRead.Busy){
    bool loaded=cacheRead.Take("cache_read",out var cached);
    if(!cacheRead.Busy&&pendingCacheKey!=null&&selected<0&&snapshot==null){
     bool same=pendingCacheKey==CurrentCacheKey();pendingCacheKey=null;
     bool restored=same?loaded&&ApplyCachedView(cached):TryRestoreCachedView();
     if(restored&&open){Render();UpdateCacheNotice();}
    }
   }
   if(statusRead.Take("status_read",out var status)&&open){lastStatus=status;ApplyCollectionStatus();}
  }
  bool TryRestoreCachedView(){
   using var timing=RuntimeDiagnostics.Measure("cache_restore");
   // A list cache must not cancel an explicit match/detail navigation.
   if(owner<=0||selected>=0)return false;
   var value=snapshot;
   if(value==null||value.schema!=1||value.cache_format!=UiViewCache.Format||value.owner_id!=owner||value.tab!=tab||value.mode!=mode||value.map!=map||value.hero!=hero||value.difficulty!=difficulty||value.page!=page){
    string root=Plugin.Instance.DataDir,key=CurrentCacheKey();long account=owner;
    value=UiViewCache.Peek(root,account,key);
    if(value==null){
     if(!cacheRead.Busy){
      string fallback=(tab==0||tab==3||(mode==-1&&map==-1&&hero==-1&&difficulty==-1&&page==0))?UiViewCache.Key(account,tab,-1,-1,-1,-1,0,0,true):null;
      pendingCacheKey=key;
      cacheRead.Start(()=>UiViewCache.Read(root,account,key)??(fallback!=null&&fallback!=key?UiViewCache.Read(root,account,fallback):null));
     }
     return false;
    }
   }
   return ApplyCachedView(value);
  }
  bool ApplyCachedView(StatsSnapshot value){
   if(value==null||value.owner_id!=owner||value.tab!=tab)return false;
   snapshot=value;snapshotPresentation=null;modeChoices=value.modes;mapChoices=value.maps;heroChoices=value.heroes;difficultyChoices=value.difficulties;
   if(tab==0&&value.profile_inputs!=null)ApplyCachedProfileFilter();
   else if(tab==3&&value.history_all_entries!=null)ApplyCachedHistoryFilter();
   else if(value.mode!=mode||value.map!=map||value.hero!=hero||value.difficulty!=difficulty||value.page!=page){snapshot=null;return false;}
   return true;
  }
  void UpdateCacheNotice(){
   if(cacheNotice==null)return;
   bool showing=snapshot!=null&&snapshot.owner_id==owner&&snapshot.tab==tab&&snapshot.mode==mode&&snapshot.map==map&&snapshot.hero==hero&&snapshot.difficulty==difficulty&&snapshot.page==page;
   bool stale=showing&&(snapshot.cache_revision!=revisionValue||snapshot.cache_catalog_stamp!=lastStatus?.CatalogStamp||cachePendingWork);
   bool noticeVisible=stale&&(cacheRefreshFailed||cacheRefreshPhase=="refreshing");
   NativeUI.Set(cacheNotice,"visible",noticeVisible);
   if(noticeVisible)SetButtonText(cacheNotice,cacheRefreshFailed?"새 기록을 반영하지 못했어요 · 다시 시도":"새 기록을 반영하고 있어요…");
  }
  void WriteClosedRequest(){try{WriteUiRequest(false);}catch(IOException){}}
  void WriteUiRequest(bool visible,bool detailOnly=false,long backgroundPlayer=0){
   using var timing=RuntimeDiagnostics.Measure("request_write");
   string detailReplay=selected>=0&&snapshot?.details!=null&&selected<snapshot.details.Length?snapshot.details[selected].replay_id:"";long detailPlayer=selectedPlayer>0?selectedPlayer:owner;
   if(selected>=0&&string.IsNullOrEmpty(detailReplay)&&snapshot?.history_entries!=null){
    int index=page*8+selected;
    if(index<snapshot.history_entries.Length)detailReplay=snapshot.history_entries[index].replay_id;
   }
   bool background=backgroundPlayer>0;
   string json=JsonSerializer.Serialize(new {summary_first=!background&&visible&&detailOnly&&metricIndex<0&&!replayView,detail_only=detailOnly,sort_column=sortColumn,sort_descending=sortDescending,detail_replay=detailReplay,detail_player=background?backgroundPlayer:detailPlayer,detail_metric=background?-1:metricIndex,detail_page=background?0:metricPage,owner_id=owner,updated_at=DateTimeOffset.UtcNow.ToUnixTimeSeconds(),request_id=requestId,replay_request=replayView,replay_round=replayFetchRound??replayRound,visible,tab,mode,map,hero,difficulty,page});
   var target=Path.Combine(Plugin.Instance.DataDir,"plugin-ui-request.json");File.WriteAllText(target+".part",json);File.Move(target+".part",target,true);
  }
  void Request(bool detailOnly=false,int? fetchRound=null){
   // A click on the player already being prepared can use that reply.
   if(detailOnly&&!replayView&&metricPage==0&&prefetchPlayer>0&&prefetchPlayer==(selectedPlayer>0?selectedPlayer:owner)&&prefetchReplay==CurrentReplayId()){
    prefetchRequested=true;return;
   }
   CancelParticipantPrefetch();
   summaryPrefetchKey=null;replayFetchRound=fetchRound;if(replayView&&!fetchRound.HasValue)replayLoadingSince=Time.realtimeSinceStartup;cacheRefreshFailed=false;requestId=Math.Max(requestId+1,DateTime.UtcNow.Ticks);WriteUiRequest(true,detailOnly);awaitingSnapshot=true;responseDeadline=Time.realtimeSinceStartup+30;nextRead=0;refreshDue=0;
  }
  long prefetchPlayer;
  string prefetchReplay;
  bool prefetchRequested;
  float nextParticipantPoll,prefetchDeadline;
  void CancelParticipantPrefetch(){
   prefetchPlayer=0;prefetchReplay=null;prefetchRequested=false;
  }
  long NextParticipant(GameDetail game){
   if(game?.participants==null)return 0;
   long wanted=selectedPlayer>0?selectedPlayer:owner,choice=0;
   foreach(var p in game.participants){
    if(p==null||!p.available||p.player_id<=0||CachedMetricDetail(game,p.player_id,0,0)!=null)continue;
    if(p.player_id==wanted)return wanted;
    if(choice==0||p.player_id==owner)choice=p.player_id;
   }
   return choice;
  }
  void PumpParticipantPrefetch(float now){
   if(tab!=3||selected<0||replayView||snapshot?.details==null||selected>=snapshot.details.Length){
    CancelParticipantPrefetch();return;
   }
   if(awaitingSnapshot||refreshDue>0||now<nextParticipantPoll)return;
   var game=snapshot.details[selected];
   if(game?.rows==null)return;
   if(prefetchReplay!=game.replay_id)CancelParticipantPrefetch();
   if(prefetchPlayer>0){
    if(now<prefetchDeadline){
     nextParticipantPoll=now+.25f;
     ReadSnapshot();
     if(prefetchPlayer>0||awaitingSnapshot)return;
    }else{
     bool retry=prefetchRequested;
     CancelParticipantPrefetch();
     if(retry)Request(true);else nextParticipantPoll=now+5;
     return;
    }
   }
   nextParticipantPoll=now+.25f;
   long player=NextParticipant(game);
   if(player==0)return;
   requestId=Math.Max(requestId+1,DateTime.UtcNow.Ticks);
   WriteUiRequest(true,true,player);
   prefetchReplay=game.replay_id;prefetchPlayer=player;prefetchDeadline=now+30;
  }
  void ReceiveParticipant(StatsSnapshot response){
   if(!response.detail_only||response.detail_game?.replay_id!=prefetchReplay||
      CurrentReplayId()!=prefetchReplay||response.metric_first_pages==null||response.metric_first_pages.Length==0)return;
   foreach(var m in response.metric_first_pages)
    if(m==null||m.replay_id!=prefetchReplay||m.player_id!=prefetchPlayer)return;
   if(response.metric_action_pages!=null)foreach(var m in response.metric_action_pages)
    if(m==null||m.replay_id!=prefetchReplay||m.player_id!=prefetchPlayer)return;
   bool display=prefetchRequested&&metricIndex>=0&&prefetchPlayer==(selectedPlayer>0?selectedPlayer:owner);
   CacheMetricDetails(response);
   CancelParticipantPrefetch();
   if(display){Render();PrefetchNextMetricPage();}
  }
  void ReadSnapshot(){
   if(snapshotRead.Busy)return;
   string root=Plugin.Instance.DataDir;
   long request=requestId,ticks=snapshotFileTicks,length=snapshotFileLength;int row=prefetchPlayer>0?-1:selected;
   snapshotRead.Start(()=>UiSnapshotRead.Load(root,request,ticks,length,row));
  }
  void ApplySnapshot(UiSnapshotRead reply){
   using var timing=RuntimeDiagnostics.Measure("snapshot_apply");
   var next=reply.Value;var info=reply.File;
   if(next==null||next.schema!=1||next.request_id!=requestId||next.owner_id!=owner||next.tab!=tab||next.mode!=mode||next.map!=map||next.hero!=hero||next.difficulty!=difficulty||next.page!=page||DateTimeOffset.UtcNow.ToUnixTimeSeconds()-next.generated_at>60)return;if(next.replay_view!=null){snapshotFileTicks=info.LastWriteTimeUtc.Ticks;snapshotFileLength=info.Length;RuntimeDiagnostics.ActionName(replayFetchRound.HasValue?"replay_prefetch":"replay_response");if(replayView&&next.replay_view.replay_id==CurrentReplayId()){ReceiveReplayRound(next.replay_view);}return;}
   if(prefetchPlayer>0){
    RuntimeDiagnostics.ActionName("participant_response");snapshotFileTicks=info.LastWriteTimeUtc.Ticks;snapshotFileLength=info.Length;
    ReceiveParticipant(next);return;
   }
   // A summary and the completed metric cache share the same request ID.
   bool pending=next.detail_only&&next.metrics_pending;
   if(next.detail_only){
    next=MergeDetailResponse(next);
    if(next==null){awaitingSnapshot=false;return;}
   }
   bool finishingSummary=!pending&&summaryPrefetchKey!=null;
   summaryPrefetchKey=pending?MetricCacheKey(next.details[selected].replay_id,selectedPlayer>0?selectedPlayer:owner,-1,0):null;
   awaitingSnapshot=pending;
   cacheRefreshFailed=false;
   if(!pending)CacheMetricDetails(next);
   if(metricIndex>=0&&next.metric_detail!=null&&next.metric_detail.metric==metricIndex&&next.metric_detail.player_id==(selectedPlayer>0?selectedPlayer:owner))metricPage=next.metric_detail.page;if(snapshot!=null&&snapshot.request_id==next.request_id){snapshotFileTicks=info.LastWriteTimeUtc.Ticks;snapshotFileLength=info.Length;
    if(finishingSummary&&metricIndex>=0){Render();PrefetchNextMetricPage();}
    return;
   }
   string nextPresentation=reply.DetailKey;
   bool unchanged=snapshot!=null&&nextPresentation!=null&&snapshotSelection==selected&&snapshotPresentation==nextPresentation;
   snapshot=next;snapshotPresentation=nextPresentation;snapshotSelection=selected;snapshotFileTicks=info.LastWriteTimeUtc.Ticks;snapshotFileLength=info.Length;modeChoices=next.modes;mapChoices=next.maps;heroChoices=next.heroes;difficultyChoices=next.difficulties;if(!unchanged)Render();UpdateCacheNotice();if(pending)return;if(selected>=0&&next.metric_first_pages==null)EnsureMetricPrefetch();else PrefetchNextMetricPage();}
  StatsSnapshot MergeDetailResponse(StatsSnapshot response){
   if(snapshot==null||selected<0||selected>=snapshot.rows.Length||response.detail_game==null)return null;
   string expected=snapshot.details!=null&&selected<snapshot.details.Length?snapshot.details[selected].replay_id:"";
   if(string.IsNullOrEmpty(expected)&&snapshot.history_entries!=null){
    int index=page*8+selected;
    if(index<snapshot.history_entries.Length)expected=snapshot.history_entries[index].replay_id;
   }
   if(response.detail_game.replay_id!=expected)return null;
   return snapshot.WithDetail(response,selected);
  }
  int metricChildren,drawnMetric,drawnPage;
  long drawnPlayer;
  GameDetail drawnGame;
  void ClearBody(int keep=0){
   using var timing=RuntimeDiagnostics.Measure("clear_body");
   if(keep==0){drawnGame=null;metricChildren=0;ResetReplayBoard();}
   replayLoadingTitle=replayRetry=null;if(!replayView)ClearReplayRounds();replayStatusViewport=replayStatusContent=replayStatusThumb=null;HideBuffTooltip();loadingProgress=loadingBar=loadingTrack=loadingHint=null;portraits.Clear();NativeUI.Call(body,"RemoveChildren",keep,-1,true);PruneClicks();}
  IObject PageArrow(string title,string method,float x){
   return QuietAction(pane,title,()=>{if(method=="PreviousPage")PreviousPage();else NextPage();},x,691,36,40,28,
    method=="PreviousPage"?"이전 페이지":"다음 페이지");
  }
  IObject QuietAction(IObject parent,string title,Action action,float x,float y,float width,float height,int size=15,string tooltip=null,[System.Runtime.CompilerServices.CallerMemberName]string operation=null){
   var button=Component(parent,x,y,width,height);
   NativeUI.Set(button,"opaque",true);
   var background=Round(button,0,0,width,height,sectionBackground,5);
   var text=Label(button,title,3,1,width-6,height-2,size);
   var format=NativeUI.Get(text,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(text,"textFormat",format);
   NativeUI.Set(button,"tooltips",tooltip??title);
   paints[button.Pointer]=new ButtonPaint{Background=background,Text=text,Pagination=true};
   Paint(button.Pointer,false);Bind(button,action,operation);
   return button;
  }
  void DetailPager(int current,int pages,Action previous,Action next){
   var previousArrow=QuietAction(body,"‹",previous,862,37,30,32,25,"이전 페이지");
   var counter=Label(body,(current+1)+" / "+pages,898,41,112,26,15);
   var format=NativeUI.Get(counter,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(counter,"textFormat",format);
   var nextArrow=QuietAction(body,"›",next,1018,37,30,32,25,"다음 페이지");
   SetPageArrowEnabled(previousArrow,current>0);
   SetPageArrowEnabled(nextArrow,current+1<pages);
  }
  void SetPageArrowEnabled(IObject button,bool enabled){
   NativeUI.Set(button,"touchable",enabled);
   paints[button.Pointer].Enabled=enabled;
   Paint(button.Pointer,hover==button.Pointer);
  }
  void UpdatePagination(){
   NativeUI.Set(footer,"visible",failurePane==null);
   bool visible=failurePane==null&&snapshot!=null&&snapshot.tab==tab&&snapshot.page==page&&
    snapshot.mode==mode&&snapshot.map==map&&snapshot.hero==hero&&snapshot.difficulty==difficulty&&
    chipSelectionId==0&&(cardView||chipView||(tab!=0&&!diceView&&selected<0&&cardKey==null));
   NativeUI.Set(previousButton,"visible",visible);
   NativeUI.Set(nextButton,"visible",visible);
   NativeUI.Set(pageCounter,"visible",visible);
   if(!visible)return;
   int current=page,pages=snapshot.pages;
   if(cardView){current=cardPage;pages=CardPages(CurrentCards());}
   else if(chipView){
    current=chipPage;int size=selected>=0?6:10;
    pages=Math.Max(1,((CurrentCards()?.chips?.items?.Length??0)+size-1)/size);
   }
   NativeUI.Set(pageCounter,"text",(current+1)+" / "+pages);
   SetPageArrowEnabled(previousButton,current>0);
   SetPageArrowEnabled(nextButton,current+1<pages);
   string note=NativeUI.Text(NativeUI.Get(footer,"text"));
   string prefix=(current+1)+" / "+pages+" 페이지";
   if(note.StartsWith(prefix,StringComparison.Ordinal))
    NativeUI.Set(footer,"text",note.Substring(prefix.Length).TrimStart(' ','·'));
  }
  void Render(){
   using var timing=RuntimeDiagnostics.Measure("render");
   if(!open||body==null)return;
   if(metricChildren>0&&metricPage!=drawnPage&&metricIndex==drawnMetric&&selectedPlayer==drawnPlayer&&
      !replayView&&!cardView&&!chipView&&!diceView&&chipSelectionId==0&&selected>=0&&snapshot?.details!=null&&
      selected<snapshot.details.Length&&ReferenceEquals(snapshot.details[selected],drawnGame)){
    ClearBody(metricChildren);drawnPage=metricPage;DrawMetricDetail(drawnGame,SelectedParticipant(drawnGame));
   }else RenderContent();
   UpdatePagination();UpdateCacheNotice();
  }
  void RenderContent(){if(!open||body==null)return;LayoutContentTabs();bool pages=chipSelectionId==0&&(cardView||chipView||(tab!=0&&!diceView&&selected<0&&cardKey==null));NativeUI.Set(previousButton,"visible",pages);NativeUI.Set(nextButton,"visible",pages);UpdateFilterLabels();LayoutNavigation();ClearBody();if(snapshot==null||snapshot.tab!=tab||snapshot.mode!=mode||snapshot.map!=map||snapshot.hero!=hero||snapshot.difficulty!=difficulty||snapshot.page!=page){Label(body,"통계를 불러오는 중입니다…",15,24,1000,35,22);DrawLoadingProgress(15,66,1000);ReadCollectionStatus();NativeUI.Set(footer,"text","");return;}
   UpdateFilterLabels();NativeUI.Set(status,"text",(snapshot.summary!=null&&snapshot.summary.Length>0?snapshot.summary[0]:"플레이 기록")+" · ID "+owner);NativeUI.Set(pveSummary,"text",(snapshot.pve_summary??"PvE 기록 없음").Replace("PvE ",""));NativeUI.Set(pvpSummary,"text",(snapshot.pvp_summary??"PvP 기록 없음").Replace("PvP ",""));
   if(tab==3&&selected>=0&&replayView){var replayGame=snapshot.details!=null&&selected<snapshot.details.Length?snapshot.details[selected]:null;if(replayGame==null)replayGame=new GameDetail{replay_id=CurrentReplayId(),map_name=selected<snapshot.rows.Length&&snapshot.rows[selected].Length>2?snapshot.rows[selected][2]:""};DrawReplayView(replayGame);return;}
   if(selected>=0&&snapshot.details!=null&&selected<snapshot.details.Length&&snapshot.details[selected].rows!=null){DrawDetail(snapshot.details[selected]);return;}
   if(tab==3&&selected>=0){
    Label(body,"경기 상세를 불러오는 중입니다…",15,24,1000,35,22);
    DrawLoadingProgress(15,66,1000);ReadCollectionStatus();return;
   }
   if(diceView){DrawDice(CurrentCards()?.dice,false);return;}
   if(chipView){DrawChips(CurrentCards()?.chips);return;}
   if(cardView){DrawCards(CurrentCards());return;}
   if(tab==0){DrawProfile(snapshot.profile);return;}
   if(cardKey!=null){DrawGroupBasic(CurrentCards());return;}
   float[] widths=tab==3?new float[]{132,120,170,132,96,100,112,100,68}:new float[]{170,120,50,45,45,70,125,75,115,115};
   Round(body,0,0,1054,36,accent,10);
   float x=12;
   for(int c=0;c<snapshot.columns.Length&&c<widths.Length;c++){
    string title=snapshot.columns[c]+(tab==3&&sortActive&&c==sortColumn?(sortDescending?" ▼":" ▲"):"");
    var heading=Label(body,title,x,7,widths[c]-8,28,tab==3?16:14);
    TextColor(heading,Color.white);
    if(tab==3){
     var target=Component(body,x-6,0,widths[c],36);
     NativeUI.Set(target,"opaque",true);
     int column=c;Bind(target,()=>SortHistory(column));
    }
    x+=widths[c];
   }
   if(snapshot.rows.Length==0){Label(body,"아직 수집된 경기가 없습니다.",16,82,1000,36,23,true);Label(body,"설치 후 플레이한 경기가 분석되면 이곳에 표시됩니다.",16,130,1000,30,18);}
   for(int r=0;r<snapshot.rows.Length&&r<(snapshot.page_size>0?snapshot.page_size:8);r++){
    var row=Component(body,0,StatsLayout.RowTop(r),1054,StatsLayout.RowHeight);NativeUI.Set(row,"name","astral_stats_row_"+r);NativeUI.Set(row,"opaque",true);
    Round(row,0,0,1054,StatsLayout.RowHeight,r%2==0?Color.white:new Color(.94f,.90f,.98f,1),8);
    int selectedRow=r;Bind(row,()=>Select(selectedRow));
    x=12;for(int c=0;c<snapshot.rows[r].Length&&c<widths.Length;c++){var cell=Label(row,snapshot.rows[r][c],x,8,widths[c]-8,28,tab==3?17:14,c==0);if(tab==3&&c==5){string result=snapshot.rows[r][c];if(result.StartsWith("승리"))TextColor(cell,new Color(.12f,.47f,.28f,1));else if(result.StartsWith("패배"))TextColor(cell,pink);}x+=widths[c];}
   }
   if(tab!=3)DrawKillerSummary(snapshot.killers);
   NativeUI.Set(footer,"text",(snapshot.page+1)+" / "+snapshot.pages+" 페이지 · "+snapshot.total_rows+" 항목"+(tab==3?" · 경기를 누르면 상세 합계":" · 항목을 누르면 해당 그룹 상세 통계"));
  }
  MatchAppearance SelectedParticipant(GameDetail d){if(d.participants==null)return null;foreach(var p in d.participants)if(p.player_id==selectedPlayer&&selectedPlayer>0)return p;foreach(var p in d.participants)if(p.own)return p;return null;}
  void ResultBadge(IObject tile,ResultAward award,float x,Action select){
   var badge=Component(tile,x,48,44,40);
   NativeUI.Set(badge,"opaque",true);
   string name=string.IsNullOrWhiteSpace(award.name)?"칭호":award.name;
   buffTooltipNames[badge.Pointer]=name+(string.IsNullOrWhiteSpace(award.description)?"":"\n"+award.description);
   Bind(badge,select);
   if(!StatItemImages.Award(badge,award.image,1,0,34,34))
    Label(badge,name,0,0,44,22,12);
   if(award.value.HasValue){
    string value=award.value.Value.ToString();
    int width=Math.Min(44,10+value.Length*7);
    Round(badge,44-width,23,width,17,Color.white,6);
    TextColor(Label(badge,value,48-width,23,width-5,17,11),Rgb(0xA32B55));
   }
  }
  bool resultView;
  static readonly int[] resultMetrics={2,1,9,10,17};
  static readonly string[] resultLabels={"처치","기절","가한 피해","받은 피해","HP 회복량"};
  static readonly int[] resultColors={0xD44C79,0x198979,0x4273CD,0xAD6218};
  static int ResultValue(MatchAppearance p,int index){
   if(!p.available||p.rows==null||index>=p.rows.Length)return -1;
   var row=p.rows[index];
   return row!=null&&row.Length>1&&int.TryParse(row[1],out int value)&&value>=0?value:-1;
  }
  static string ResultNumber(int value)=>value<0?"–":value.ToString();
  void DrawMatchResult(GameDetail game){
   using var timing=RuntimeDiagnostics.Measure("match_result");
   var players=game.participants;
   var row=snapshot.rows!=null&&selected<snapshot.rows.Length?snapshot.rows[selected]:null;
   string title=game.map_name;
   if(row!=null&&row.Length>=8){
    title=row[5]+"   ·   "+row[2]+"   ·   "+row[3]+(row[4]=="-"?"":"   ·   "+row[4])+(row[7]=="-"?"":"   ·   "+row[7])+"   ·   "+row[6];
   }
   Label(body,title,8,0,755,28,17);
   Label(body,game.played_date,790,2,254,24,13);
   int[] peaks=new int[resultMetrics.Length];
   foreach(var p in players)
    for(int j=0;j<peaks.Length;j++)peaks[j]=Math.Max(peaks[j],ResultValue(p,resultMetrics[j]));
   int count=Math.Min(players.Length,4);
   for(int i=0;i<count;i++){
    var p=players[i];
    var color=Rgb(resultColors[i]);
    var tile=Component(body,(4-count)*133+i*266,32,256,346);
    NativeUI.Set(tile,"opaque",true);
    Round(tile,0,0,256,346,p.own?accent:Color.white,12);
    Round(tile,2,2,252,342,Color.white,10);
    Round(tile,5,5,246,86,Color.Lerp(Color.white,color,.13f),9);
    portraits.Add(tile,p,7,6,83,84);
    bool badges=p.awards!=null&&p.awards.Length>0;
    TextColor(Label(tile,(p.own?"본인 · ":"")+p.hero_name,92,badges?5:10,badges?108:151,21,13),color);
    Label(tile,p.name,92,badges?23:32,138,badges?24:28,badges?16:18);
    if(p.final_stars.HasValue)
     TextColor(Label(tile,"★ "+p.final_stars.Value,badges?201:92,badges?5:61,45,21,14),Rgb(0xA56209));
    TextColor(Label(tile,"›",232,28,18,28,19),color);
    long player=p.player_id;
    Action select=()=>{selectedPlayer=player;EnsureMetricPrefetch();SetContent(0);};
    Bind(tile,select);
    if(badges)for(int a=0;a<Math.Min(3,p.awards.Length);a++)ResultBadge(tile,p.awards[a],92+a*49,select);
    if(!p.available){Label(tile,"경기 분석 준비 중",48,174,180,30,16);continue;}
    for(int j=0;j<peaks.Length;j++){
     int metric=resultMetrics[j],value=ResultValue(p,metric);
     bool best=value>0&&p.best!=null&&metric<p.best.Length&&p.best[metric];
     float y=95+j*33;
     Label(tile,resultLabels[j],14,y,105,23,14);
     if(best)TextColor(Label(tile,"BEST!",121,y+2,53,20,12),Rgb(0xB45807));
     var number=Label(tile,ResultNumber(value),176,y-1,66,24,17);
     var format=NativeUI.Get(number,"textFormat");NativeUI.Set(format,"align",2);NativeUI.Set(number,"textFormat",format);
     Round(tile,14,y+24,228,4,sectionBackground,2);
     if(value>0)Round(tile,14,y+24,Math.Max(4f,228f*value/peaks[j]),4,best?Rgb(0xEF9A24):color,2);
    }
    Round(tile,9,264,238,74,sectionBackground,8);
    var chips=p.cards?.chips?.items;
    if(chips==null||chips.Length==0)Label(tile,chips==null?"칩 정보 없음":"획득 칩 없음",17,287,121,24,13);
    else for(int k=0;k<chips.Length&&k<10;k++){
     float x=14+k%5*26,y=276+k/5*26;
     if(k==9&&chips.Length>10){Label(tile,"+"+(chips.Length-k),x,y,25,22,12);break;}
     var chip=chips[k];
     if(!StatItemImages.Chip(tile,chip.chip_id,x,y,23,23))
      TextColor(Label(tile,chip.name,x,y,24,23,11),ChipRarityColor(chip.rarity));
    }
    if(!BattleStatIcons.Add(tile,"gold",150,274,16))Label(tile,"코인",145,272,29,20,11);
    Label(tile,"획득",175,271,31,22,12);
    Label(tile,ResultNumber(ResultValue(p,14)),207,270,36,23,14);
    Label(tile,"→",150,300,23,23,15);
    Label(tile,"송금",175,300,31,22,12);
    Label(tile,ResultNumber(ResultValue(p,12)),207,299,36,23,14);
   }
  }
  void DrawDetail(GameDetail d){
   if(resultView&&tab==3&&d.participants!=null&&d.participants.Length>0){DrawMatchResult(d);return;}
   using var timing=RuntimeDiagnostics.Measure("match_detail");
   if(replayView){DrawReplayView(d);return;}
   var current=SelectedParticipant(d);string who=current==null?"본인":(current.own?"본인 · ":"")+current.name+" · "+current.hero_name;
   Label(body,who,360,0,680,32,21,true);
   var replayLabel=Label(body,"리플레이 ID  "+d.replay_id,8,9,200,24,12);NativeUI.Set(replayLabel,"tooltips",d.replay_id);
   string matchInfo=(d.played_date??"-")+" · "+(d.map_name??"맵 미확인");
   var matchInfoLabel=Label(body,matchInfo,8,34,336,20,12);
   NativeUI.Set(matchInfoLabel,"tooltips",matchInfo+" (한국 시간)");
   QuietAction(body,"복사",()=>{if(!open||captureFrame>=0||string.IsNullOrEmpty(d.replay_id))return;pendingReplayCopy=d.replay_id;replayCopyDeadline=Time.realtimeSinceStartup+1.5f;nextReplayCopyTry=0;},212,8,54,26,12);
   var download=QuietAction(body,replayDownloading==d.replay_id?"받는 중":"다운로드",()=>DownloadReplay(d.replay_id),272,8,72,26,12);SetPageArrowEnabled(download,replayDownloadAwaiter==null);
   if(d.participants!=null&&d.participants.Length>0){
    for(int i=0;i<d.participants.Length&&i<4;i++){var p=d.participants[i];float x=(i%2)*172,y=58+(i/2)*162;
     var tile=Component(body,x,y,164,156);NativeUI.Set(tile,"opaque",true);bool active=current!=null&&current.player_id==p.player_id;
     Round(tile,0,0,164,156,active?accent:lavender,9);Round(tile,3,3,158,150,active?lavender:Color.white,8);portraits.Add(tile,p,10,4,144,104);
     if(p.final_stars.HasValue&&p.final_stars.Value>0){int stars=Math.Min(p.final_stars.Value,5);var starLabel=Label(tile,new string('★',stars),158-stars*13,5,stars*13,19,13);TextColor(starLabel,new Color(.82f,.57f,.12f,1));NativeUI.Set(starLabel,"tooltips","최종 스타 "+p.final_stars.Value);}
     Label(tile,(p.own?"본인 · ":"")+p.hero_name,8,109,150,22,14);Label(tile,p.name,8,131,150,20,12);
     long player=p.player_id;Bind(tile,()=>SwitchMatchParticipant(player));
    }
   }else Label(body,"외형 정보 없음 · 캐시 자동 보완 대기",10,70,330,100,16);
   if(current!=null&&!current.available){Label(body,"이 참가자의 경기 분석을 준비하고 있습니다.",360,100,680,40,18);return;}
   if(chipSelectionId!=0){DrawChipSelectionDetail(current?.cards?.chips??(current==null?d.cards?.chips:null));return;}
   if(diceView){DrawDice(current?.cards?.dice??(current==null?d.cards?.dice:null),true);return;}
   if(cardView){DrawParticipantCards(current?.cards??(current==null?d.cards:null));return;}
   if(chipView){DrawParticipantChips(current?.cards?.chips??(current==null?d.cards?.chips:null));return;}
   if(metricIndex>=0){
    metricChildren=(int)NativeUI.Long(body,"numChildren");drawnGame=d;drawnPlayer=selectedPlayer;drawnPage=metricPage;drawnMetric=metricIndex;
    DrawMetricDetail(d,current);return;
   }
   var rows=current?.rows??d.rows;
   for(int column=0;column<3;column++)Round(body,352+column*237,44,228,330,Color.white,8);
   for(int i=0;rows!=null&&i<rows.Length&&i<21;i++){
    float x=352+(i/7)*237,y=44+(i%7)*48;var row=Component(body,x,y,228,42);NativeUI.Set(row,"opaque",true);
    var background=Round(row,0,0,228,42,Color.white,4);
    if(i%7<6)Round(body,x+10,y+45,208,1,Rgb(0xE4E0E7),0);
    string label=rows[i][0].Replace("총 피해량 (가한 피해)","가한 피해").Replace("총 받은 피해량","받은 피해").Replace("총 이동 거리 (칸)","총 이동 거리").Replace("이동 주사위 굴림 횟수","이동 주사위").Replace("칩 선택 횟수","칩 선택");
    bool best=current!=null&&current.best!=null&&i<current.best.Length&&current.best[i];
    float textY=best?1:7;
    var metricLabel=Label(row,label,10,textY,145,28,16);
    var metricValue=Label(row,rows[i][1],157,textY,50,28,20,true);
    NativeUI.Set(metricLabel,"tooltips",rows[i][0]);
    NativeUI.Set(metricLabel,"verticalAlign","Middle");
    NativeUI.Set(metricValue,"verticalAlign","Middle");
    ApplyMetricFont(metricLabel);
    TextColor(metricLabel,Rgb(0x514B59));
    NativeUI.Set(metricLabel,"stroke",.12f);
    NativeUI.Set(metricLabel,"strokeColor",Rgb(0x514B59));
    if(best){var badge=Label(row,"BEST!",11,24,95,16,12,true);TextColor(badge,new Color(.78f,.39f,.08f,1));}
    if(i>0){
     var arrow=Label(row,"›",210,8,16,25,19);
     paints[row.Pointer]=new ButtonPaint{Background=background,Text=metricLabel,Arrow=arrow,MetricRow=true};
     Paint(row.Pointer,false);
     int metric=i;Bind(row,()=>{metricIndex=metric;metricPage=0;actionUseRow=-1;shopDetailRow=-1;battleDetailRow=-1;battleCardPage=0;battlePhaseIndex=0;battleBuffPages.Clear();battleChipPages.Clear();ShowMetricPage();});
    }
   }
   NativeUI.Set(footer,"text","");
  }
  readonly Dictionary<string,MetricDetail> metricCache=new Dictionary<string,MetricDetail>();
  string metricCacheReplay,summaryPrefetchKey;
  static string MetricCacheKey(string replay,long player,int metric,int page)=>replay+":"+player+":"+metric+":"+page;
  void CacheMetricDetails(StatsSnapshot value){
   string replay=value.metric_detail?.replay_id;
   if(replay==null&&value.metric_first_pages!=null&&value.metric_first_pages.Length>0)replay=value.metric_first_pages[0].replay_id;
   if(replay!=null&&replay!=metricCacheReplay){metricCache.Clear();metricCacheReplay=replay;}
   if(value.metric_first_pages!=null)foreach(var detail in value.metric_first_pages)
    metricCache[MetricCacheKey(detail.replay_id,detail.player_id,detail.metric,detail.page)]=detail;
   if(value.metric_action_pages!=null)foreach(var detail in value.metric_action_pages)
    if(detail!=null&&detail.replay_id==replay)metricCache[MetricCacheKey(replay,detail.player_id,detail.metric,detail.page)]=detail;
   var current=value.metric_detail;
   if(current!=null)metricCache[MetricCacheKey(current.replay_id,current.player_id,current.metric,current.page)]=current;
   var next=value.metric_next_page;
   if(next!=null)metricCache[MetricCacheKey(next.replay_id,next.player_id,next.metric,next.page)]=next;
  }
  MetricDetail CachedMetricDetail(GameDetail game,long player,int metric,int page){
   return metricCache.TryGetValue(MetricCacheKey(game.replay_id,player,metric,page),out var detail)?detail:null;
  }
  void ShowMetricPage(){
   var game=snapshot?.details!=null&&selected>=0&&selected<snapshot.details.Length?snapshot.details[selected]:null;
   long player=selectedPlayer>0?selectedPlayer:owner;
   if(game!=null&&awaitingSnapshot&&metricPage==0&&summaryPrefetchKey==MetricCacheKey(game.replay_id,player,-1,0)){
    Render();return;
   }
   if(game==null||CachedMetricDetail(game,player,metricIndex,metricPage)==null)Request(true);
   else awaitingSnapshot=false;
   Render();
   PrefetchNextMetricPage();
  }
  void PrefetchNextMetricPage(){
   if(awaitingSnapshot||metricIndex<0||snapshot?.supports_metric_prefetch!=true)return;
   var game=snapshot.details!=null&&selected>=0&&selected<snapshot.details.Length?snapshot.details[selected]:null;
   if(game==null)return;
   long player=selectedPlayer>0?selectedPlayer:owner;
   var current=CachedMetricDetail(game,player,metricIndex,metricPage);
   if(current==null||metricPage+1>=current.pages)return;
   if(CachedMetricDetail(game,player,metricIndex,metricPage+1)==null)Request(true);
  }
  void EnsureMetricPrefetch(){
   var game=snapshot?.details!=null&&selected>=0&&selected<snapshot.details.Length?snapshot.details[selected]:null;
   if(game==null)return;
   var participant=SelectedParticipant(game);
   var rows=participant?.rows??game.rows;
   long player=participant?.player_id??owner;
   if(rows==null)return;
   for(int metric=0;metric<rows.Length;metric++){
    if(CachedMetricDetail(game,player,metric,0)==null){Request(true);return;}
   }
  }
  readonly Dictionary<int,int> battleChipPages=new Dictionary<int,int>();
  readonly Dictionary<int,int> battleBuffPages=new Dictionary<int,int>();
  int battleDetailRow=-1,battleCardPage,battlePhaseIndex;
  int shopDetailRow=-1,actionUseRow=-1,actionTargetPage;
  static string ActionImpact(ReplayCardTarget[] targets){
   int damage=0,healing=0,downs=0;string other="";
   foreach(var t in targets){
    damage+=t.damage;healing+=t.healing;if(t.defeated&&t.result_label=="기절")downs++;
    if(t.gold_before.HasValue)other="코인 "+t.gold_before+" → "+t.gold_after;
    else if(t.buff_changes?.Length>0)other=t.buff_changes[0].name+" "+t.buff_changes[0].before+" → "+t.buff_changes[0].after;
    else if(t.hand_results?.Length>0){
     int added=0,removed=0;
     foreach(var group in t.hand_results)foreach(var card in group.cards){if(group.removed)removed+=card.count;else added+=card.count;}
     other=(added>0?"추가 "+added+"장":"")+(added>0&&removed>0?" · ":"")+(removed>0?"제외 "+removed+"장":"");
    }
    else if(t.notes?.Length>0)other=t.notes[0];
   }
   var parts=new List<string>();
   if(damage>0)parts.Add("피해 "+damage);
   if(healing>0)parts.Add("회복 "+healing);
   if(downs>0)parts.Add("기절 "+downs+"명");
   return parts.Count>0?string.Join(" · ",parts):targets.Length>1&&other.Length>0?"적용 결과":other;
  }
  string HitListBackLabel=>metricIndex==1?"‹ 기절 목록":metricIndex==2?"‹ 처치 목록":metricIndex>=9&&metricIndex<=11?"‹ 피해 목록":"‹ 전투 목록";
  void DrawDamageRow(IObject row,MetricDamage hit,string[] fields,int index){
   bool battle=hit.battle!=null,linked=battle||hit.targets?.Length>0;
   Label(row,fields[0],9,3,62,24,14);
   bool card=hit.card_id>0;
   if(card)StatItemImages.Card(row,hit.card_id,72,2,25,25);
   string source=hit.source??"";
   if(card&&source.StartsWith("카드 · "))source=source.Substring(5);
   bool hasOther=!string.IsNullOrEmpty(hit.other);
   float start=card?103:73;
   var title=Label(row,source,start,2,(hasOther?254:425)-start,25,13,true);
   if(card)TextColor(title,CardTypeColor(hit.card_id));else if(battle)TextColor(title,accent);
   NativeUI.Set(title,"tooltips",fields[1]);
   if(hasOther){
    var name=Label(row,hit.other,255,2,171,25,13);NativeUI.Set(name,"tooltips",fields[1]);
   }
   if(hit.before.HasValue&&hit.after.HasValue){
    BattleStatIcons.Add(row,"hp",428,6,16);
    var hp=Label(row,hit.before+" → "+hit.after,449,2,84,25,12);NativeUI.Set(hp,"tooltips",fields[1]);
   }
   var amount=Label(row,hit.amount.HasValue?"피해 "+hit.amount:"",534,2,72,25,13,true);NativeUI.Set(amount,"tooltips",fields[1]);
   if(!string.IsNullOrEmpty(hit.result_label))TextColor(Label(row,hit.result_label,608,2,66,25,12,true),Rgb(0xC93640));
   if(!linked)return;
   Label(row,"›",678,2,18,25,19);
   Bind(row,()=>{
    if(battle){battleDetailRow=index;battlePhaseIndex=hit.phase;battleCardPage=chipDetailPage=0;battleChipPages.Clear();battleBuffPages.Clear();}
    else{actionUseRow=index;actionTargetPage=0;replayStatusScroll=0;}
    Render();
   });
  }
  void DrawActionUseRow(IObject row,MetricActionUse use,string[] fields,int index,bool skill){
   var targets=use.targets??Array.Empty<ReplayCardTarget>();
   int kills=0;bool killed=false;
   foreach(var t in targets){if(t.result_label=="처치")kills++;else if(t.result_label=="처치당함")killed=true;}
   string outcome=killed?"처치당함":kills>1?"처치 ×"+kills:kills==1?"처치":"";
   bool hasResult=outcome.Length>0;
   string impact=ActionImpact(targets);bool more=hasResult||impact.Length>0||targets.Length>1;
   int split=fields[1].IndexOf(" → ",StringComparison.Ordinal);
   string title=split<0?fields[1]:fields[1].Substring(0,split);
   Label(row,fields[0],10,3,62,24,14);
   if(!skill)StatItemImages.Card(row,use.card_id,75,2,25,25);
   var name=Label(row,title,skill?75:108,2,skill?236:203,25,14,true);TextColor(name,skill?accent:CardTypeColor(use.card_id));NativeUI.Set(name,"tooltips",title);
   string who=targets.Length>0?targets[0].label+(targets.Length>1?" 외 "+(targets.Length-1)+"명":""):split<0?"":fields[1].Substring(split+3);
   if(who.Length>0){var label=Label(row,"→ "+who,314,2,hasResult||impact.Length>0?199:355,25,13);NativeUI.Set(label,"tooltips",who);}
   if(impact.Length>0){var result=Label(row,impact,517,2,hasResult?88:155,25,12,true);NativeUI.Set(result,"tooltips",impact);}
   if(hasResult)TextColor(Label(row,outcome,607,2,69,25,12,true),Rgb(0xC93640));
   if(more){Label(row,"›",678,2,18,25,19);Bind(row,()=>{actionUseRow=index;actionTargetPage=0;replayStatusScroll=0;Render();});}
  }
  void SwitchMatchParticipant(long player){RuntimeDiagnostics.ActionName("participant_switch");
   if((selectedPlayer>0?selectedPlayer:owner)==player)return;
   selectedPlayer=player;
   metricPage=chipPage=cardPage=chipDetailPage=0;
   chipSelectionId=0;
   actionUseRow=-1;shopDetailRow=-1;battleDetailRow=-1;battleCardPage=0;battlePhaseIndex=0;battleBuffPages.Clear();battleChipPages.Clear();
   if(metricIndex>=0)ShowMetricPage();
   else{EnsureMetricPrefetch();Render();}
  }
  void DrawMetricDetail(GameDetail game,MatchAppearance participant){
   using var timing=RuntimeDiagnostics.Measure("metric_detail");
   QuietAction(body,"‹ 합계로",()=>{metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;Render();},352,37,92,32);
   long player=participant?.player_id??owner;
   var detail=CachedMetricDetail(game,player,metricIndex,metricPage)??snapshot.metric_detail;
   if(detail==null||detail.replay_id!=game.replay_id||detail.player_id!=player||detail.metric!=metricIndex||detail.page!=metricPage){Label(body,"상세 기록을 불러오는 중입니다…",465,42,570,28,17);DrawLoadingProgress(465,79,570,16);ReadCollectionStatus();return;}
   var damage=detail.damage_rows;
   if(damage!=null&&battleDetailRow>=0&&battleDetailRow<damage.Length&&damage[battleDetailRow].battle!=null){
    DrawBattleCards(damage[battleDetailRow].battle);return;
   }
   if(damage!=null&&actionUseRow>=0&&actionUseRow<damage.Length&&damage[actionUseRow].targets!=null){
    var hit=damage[actionUseRow];var fields=detail.rows[actionUseRow];
    QuietAction(body,HitListBackLabel,()=>{actionUseRow=-1;Render();},453,37,115,32);
    if(hit.card_id>0)StatItemImages.Card(body,hit.card_id,580,34,36,36);
    var title=Label(body,fields[0]+" · "+hit.source+(hit.amount.HasValue?" · 피해 "+hit.amount:""),hit.card_id>0?625:580,38,hit.card_id>0?420:465,30,16,true);
    TextColor(title,hit.card_id>0?CardTypeColor(hit.card_id):accent);NativeUI.Set(title,"tooltips",fields[1]);
    Round(body,352,75,702,305,Color.white,8);DrawCardTargets(hit.targets,actionTargetPage,page=>actionTargetPage=page);return;
   }
   var uses=detail.skill_uses??detail.card_uses;bool skill=detail.skill_uses!=null;
   if(uses!=null&&actionUseRow>=0&&actionUseRow<uses.Length){
    var use=uses[actionUseRow];var fields=detail.rows[actionUseRow];
    QuietAction(body,"‹ 사용 목록",()=>{actionUseRow=-1;Render();},453,37,115,32);
    if(!skill)StatItemImages.Card(body,use.card_id,580,34,36,36);
    var title=Label(body,fields[0]+" · "+fields[1].Split(new[]{" → "},StringSplitOptions.None)[0],skill?580:625,38,skill?465:420,30,17,true);
    TextColor(title,skill?accent:CardTypeColor(use.card_id));Round(body,352,75,702,305,Color.white,8);
    DrawCardTargets(use.targets,actionTargetPage,page=>actionTargetPage=page);return;
   }
   if(detail.battle_details!=null&&battleDetailRow>=0&&battleDetailRow<detail.battle_details.Length){DrawBattleCards(detail.battle_details[battleDetailRow]);return;}
   if(detail.shop_details!=null&&shopDetailRow>=0&&shopDetailRow<detail.shop_details.Length){
    DrawShopVisit(detail,shopDetailRow);return;
   }
   Label(body,detail.title+" · "+detail.total+(detail.battle_details!=null?"전투":"건"),458,40,395,28,18);
   DetailPager(metricPage,detail.pages,
    ()=>{metricPage--;ShowMetricPage();},
    ()=>{metricPage++;ShowMetricPage();});
   const float stride=31,height=29;
   for(int i=0;detail.rows!=null&&i<detail.rows.Length;i++){
    float y=82+i*stride;var row=Component(body,352,y,702,height);NativeUI.Set(row,"opaque",true);Round(row,0,0,702,height,i%2==0?Color.white:sectionBackground,5);
    if(damage!=null&&i<damage.Length){DrawDamageRow(row,damage[i],detail.rows[i],i);continue;}
    if(uses!=null&&i<uses.Length){DrawActionUseRow(row,uses[i],detail.rows[i],i,skill);continue;}
    if(detail.shop_details!=null&&i<detail.shop_details.Length){
     var visit=detail.rows[i];Label(row,visit[0],10,3,320,24,15);
     if(!string.IsNullOrEmpty(visit[1]))DrawShopBadge(row,visit[1],355,0xE8EFFF,0x1758A6);
     if(!string.IsNullOrEmpty(visit[2]))DrawShopBadge(row,visit[2],469,0xFFF1D6,0x805410);
     Label(row,"›",678,2,18,25,19);int index=i;Bind(row,()=>{shopDetailRow=index;shopCardPage=shopTransferPage=0;Render();});
     continue;
    }
    string battleResult=detail.battle_details!=null&&i<detail.battle_details.Length?detail.battle_details[i].result_label:null;
    Label(row,detail.rows[i][0],10,3,95,24,14);
    string description=detail.rows[i][1];
    bool hpIcon=(detail.metric==17||detail.metric==18)&&description.StartsWith("HP ",StringComparison.Ordinal)&&BattleStatIcons.Add(row,"hp",113,5,16);
    bool coinIcon=detail.metric>=12&&detail.metric<=16&&BattleStatIcons.Add(row,"gold",113,5,16);
    float inset=hpIcon||coinIcon?21:0;
    var eventText=Label(row,hpIcon?description.Substring(3):description,113+inset,1,(string.IsNullOrEmpty(battleResult)?555:440)-inset,27,13);
    if(!string.IsNullOrEmpty(battleResult)){var result=Label(row,battleResult,558,1,112,27,13,true);TextColor(result,new Color(.78f,.16f,.22f,1f));}NativeUI.Set(eventText,"singleLine",false);NativeUI.Set(eventText,"tooltips",detail.rows[i][1]);
    if(detail.battle_details!=null&&i<detail.battle_details.Length){int index=i;Label(row,"›",678,2,18,25,19);Bind(row,()=>{battleDetailRow=index;battleCardPage=0;battlePhaseIndex=0;battleBuffPages.Clear();battleChipPages.Clear();chipDetailPage=0;Render();});}
    if(detail.row_chips!=null&&i<detail.row_chips.Length){
     var chip=detail.row_chips[i];
     if(chip!=null&&chip.rarity>0){
      if(description==chip.name)TextColor(eventText,ChipRarityColor(chip.rarity));
      else ColorReplayNames(eventText,description,new[]{chip});
     }
    }
    if(detail.row_chip_selections!=null&&i<detail.row_chip_selections.Length&&detail.row_chip_selections[i]>0){int selection=detail.row_chip_selections[i];Label(row,"›",678,2,18,25,19);Bind(row,()=>OpenChipSelection(selection));}
   }
   if(detail.title=="아군 지원"){
    var note=Label(body,detail.note??"",360,337,690,42,13);
    NativeUI.Set(note,"singleLine",false);
   }
   NativeUI.Set(footer,"text",string.IsNullOrEmpty(detail.turn_average)?"":"선택 유저 턴당 평균 "+detail.turn_average);
  }
  void DrawBattleCards(BattleCardVisit battle){
   if(battle.phases!=null&&battle.phases.Length>0){DrawBattleEncounter(battle);return;}
   QuietAction(body,replayView&&replayDetail?"‹ 리플레이":HitListBackLabel,()=>{if(replayView&&replayDetail){CloseReplayDetail();return;}battleDetailRow=-1;battleCardPage=0;battlePhaseIndex=0;battleBuffPages.Clear();battleChipPages.Clear();chipDetailPage=0;Render();},453,37,118,32);
   Label(body,battle.turn+" · "+battle.opponent_name,580,40,465,28,17,true);
   Round(body,352,82,702,295,Color.white,8);
   if(battle.hero_id>0)portraits.Add(body,new MatchAppearance{hero_id=battle.hero_id,standing_painting_id=battle.standing_painting_id},368,96,160,204);
   else Label(body,"상대 SD 미확인",368,182,160,28,14);
   var opponentName=Label(body,battle.opponent_name,368,306,160,58,15,true);NativeUI.Set(opponentName,"singleLine",false);
   var cards=battle.cards??new BattleCardDetail[0];int pages=Math.Max(1,(cards.Length+3)/4);battleCardPage=Math.Max(0,Math.Min(battleCardPage,pages-1));
   for(int n=0;n<4&&battleCardPage*4+n<cards.Length;n++){
    var card=cards[battleCardPage*4+n];float x=550+n*121;
    bool image=StatItemImages.Card(body,card.definition_id,x,99,110,150);
    if(!image)Label(body,"이미지 없음",x,152,110,28,13);
    var name=Label(body,card.name,x,258,110,46,14,true);NativeUI.Set(name,"singleLine",false);NativeUI.Set(name,"tooltips",card.name);TextColor(name,CardTypeColor(card.definition_id));
    string bonus=card.bonus.HasValue?(card.bonus.Value>=0?"+":"")+card.bonus.Value:"미확인";
    var effect=Label(body,card.effect_label??("보너스 "+bonus),x,313,110,28,15,true);if(!string.IsNullOrEmpty(card.effect_hint))NativeUI.Set(effect,"tooltips",card.effect_hint);
   }
   if(pages>1){
    QuietAction(body,"‹",()=>{if(battleCardPage>0){battleCardPage--;Render();}},850,344,30,28,22);
    Label(body,(battleCardPage+1)+" / "+pages,893,347,84,24,13);
    QuietAction(body,"›",()=>{if(battleCardPage+1<pages){battleCardPage++;Render();}},1000,344,30,28,22);
   }
   NativeUI.Set(footer,"text","");
  }
  string BattleValue(int? value){return value.HasValue?value.Value.ToString():"?";}
  void DrawBattleBuffs(BattleSide side,float x){
   var buffs=side.buffs??new BattleBuff[0];int key=(int)x;
   if(buffs.Length==0){TextColor(Label(body,side.buffs_known?"보유 버프 없음":"버프 기록 미확인",x+12,210,300,26,12),Rgb(0x716A7A));return;}
   int pages=Math.Max(1,(buffs.Length+21)/22),current=battleBuffPages.TryGetValue(key,out int saved)?Math.Min(saved,pages-1):0;
   for(int n=0;n<22&&current*22+n<buffs.Length;n++){
    var buff=buffs[current*22+n];float left=x+8+(n%11)*26,top=204+(n/11)*24;
    var tile=Component(body,left,top,22,22);NativeUI.Set(tile,"opaque",true);NativeUI.Set(tile,"tooltips",null);buffTooltipNames[tile.Pointer]=buff.name;Bind(tile,()=>{});
    if(!StatItemImages.Buff(tile,buff.definition_id,0,0,22,22)){
     Round(tile,0,0,22,22,sectionBackground,3);Label(tile,string.IsNullOrEmpty(buff.name)?"?":buff.name.Substring(0,Math.Min(2,buff.name.Length)),1,1,20,19,9);
    }
    if(buff.show_count&&buff.progress>0){Round(tile,10,11,12,11,Color.white,2);Label(tile,buff.progress.ToString(),9,10,16,13,9,true);}
   }
   if(pages>1)QuietAction(body,"›",()=>{battleBuffPages[key]=(current+1)%pages;Render();},x+302,209,20,26,20,"버프 다음 페이지");
  }
  void DrawBattleChips(BattleSide side,float x){
   var chips=side.chips??new BattleChip[0];if(chips.Length==0)return;
   int key=(int)x,pages=Math.Max(1,(chips.Length+7)/8),current=battleChipPages.TryGetValue(key,out int saved)?Math.Min(saved,pages-1):0;
   for(int n=0;n<8&&current*8+n<chips.Length;n++){
    var chip=chips[current*8+n];float left=x+264+(n%4)*16,top=151+(n/4)*22;
    var tile=Component(body,left,top,15,15);NativeUI.Set(tile,"opaque",true);buffTooltipNames[tile.Pointer]=chip.name+(chip.count>1?" ×"+chip.count:"");Bind(tile,()=>{});
    if(!StatItemImages.Chip(tile,chip.definition_id,0,0,15,15)){Round(tile,0,0,15,15,sectionBackground,2);Label(tile,"?",1,0,13,15,10);}
    if(chip.count>1){Round(tile,7,7,8,8,Color.white,2);Label(tile,chip.count.ToString(),7,5,10,11,8,true);}
   }
   if(pages>1){Label(body,(current+1)+"/"+pages,x+264,190,36,14,9);QuietAction(body,"›",()=>{battleChipPages[key]=(current+1)%pages;Render();},x+302,190,22,14,13,"칩 다음 페이지");}
  }
  IObject BattleStatValue(string text,float x,float y,float width,int size=13){
   var value=Label(body,text,x,y,width,24,size);NativeUI.Set(value,"verticalAlign","Middle");return value;
  }
  void DrawBattleSide(BattleSide side,float x,bool attacking){
   Round(body,x,118,330,259,Color.white,8);
   TextColor(Label(body,attacking?"공격":side.dodge?"회피":"방어",x+10,121,65,22,13,true),attacking?accent:ink);
   portraits.Add(body,new MatchAppearance{hero_id=side.hero_id,standing_painting_id=side.standing_painting_id},x+8,145,86,69);
   var name=Label(body,side.name,x+100,123,220,28,14,true);NativeUI.Set(name,"tooltips",side.name);
   if(!BattleStatIcons.Add(body,"hp",x+100,153,20))BattleStatValue("HP",x+100,151,26);
   BattleStatValue(BattleValue(side.hp_before)+" / "+BattleValue(side.hp_max),x+128,151,128);
   if(!BattleStatIcons.Add(body,"attack",x+100,180,20))BattleStatValue("공격",x+100,178,27,12);
   BattleStatValue(BattleValue(side.base_attack),x+130,178,48);
   if(!BattleStatIcons.Add(body,"defense",x+190,180,20))BattleStatValue("방어",x+190,178,27,12);
   BattleStatValue(BattleValue(side.base_defense),x+220,178,36);
   Round(body,x+8,334,314,37,sectionBackground,5);
   var formula=Label(body,side.formula??"",x+14,336,302,33,12);NativeUI.Set(formula,"singleLine",false);NativeUI.Set(formula,"tooltips",(side.formula??"")+(side.dodge?"":"\n추가 적용은 확인된 항목 합계와 최종값의 차이입니다."));
   DrawBattleChips(side,x);DrawBattleBuffs(side,x);
   var cards=side.cards??new BattleCardDetail[0];
   if(cards.Length==0)Label(body,"사용한 카드 없음",x+15,260,300,28,14);
   for(int n=0;n<4&&battleCardPage*4+n<cards.Length;n++){
    var card=cards[battleCardPage*4+n];float left=x+8+n*79;
    if(!StatItemImages.Card(body,card.definition_id,left+5,252,64,40))Label(body,"이미지 미확인",left,259,74,26,11);
    var label=Label(body,card.name,left,294,74,22,11,true);NativeUI.Set(label,"singleLine",false);NativeUI.Set(label,"tooltips",card.name);TextColor(label,CardTypeColor(card.definition_id));
    string bonus=card.bonus.HasValue?(card.bonus.Value>=0?"+":"")+card.bonus.Value:"미확인";
    var effect=Label(body,card.effect_label??("보정 "+bonus),left,316,74,17,12,true);
    TextColor(effect,accent);if(!string.IsNullOrEmpty(card.effect_hint))NativeUI.Set(effect,"tooltips",card.effect_hint);
   }
  }
  void DrawBattleEncounter(BattleCardVisit battle){
   using var timing=RuntimeDiagnostics.Measure("battle");
   QuietAction(body,replayView&&replayDetail?"‹ 리플레이":HitListBackLabel,()=>{if(replayView&&replayDetail){CloseReplayDetail();return;}battleDetailRow=-1;battleCardPage=0;battlePhaseIndex=0;battleBuffPages.Clear();battleChipPages.Clear();chipDetailPage=0;Render();},453,37,118,32);
   Label(body,battle.turn+" · "+battle.opponent_name,580,40,460,28,16,true);
   battlePhaseIndex=Math.Max(0,Math.Min(battlePhaseIndex,battle.phases.Length-1));
   for(int i=0;i<battle.phases.Length;i++){
    int index=i;var phase=battle.phases[i];
    var button=QuietAction(body,(phase.counter?"반격":"선공")+(i==battlePhaseIndex?" ✓":""),()=>{battlePhaseIndex=index;battleCardPage=0;battleBuffPages.Clear();battleChipPages.Clear();chipDetailPage=0;Render();},360+i*96,80,90,30,15);
   }
   var selectedPhase=battle.phases[battlePhaseIndex];
   var battleStatus=Label(body,selectedPhase.status??(selectedPhase.attack_rolled?"공격 실행 확인":"공격 실행 미확인"),558,81,374,30,12,selectedPhase.defeated);NativeUI.Set(battleStatus,"tooltips",(selectedPhase.status??"")+"\n보정 차이는 공격−방어와 실제 전투 피해의 차이입니다.");if(selectedPhase.defeated)TextColor(battleStatus,Rgb(0xC74454));
   int pages=Math.Max(1,(Math.Max(selectedPhase.own.cards?.Length??0,selectedPhase.other.cards?.Length??0)+3)/4);battleCardPage=Math.Max(0,Math.Min(battleCardPage,pages-1));
   DrawBattleSide(selectedPhase.own,352,selectedPhase.own_attacker);DrawBattleSide(selectedPhase.other,724,!selectedPhase.own_attacker);
   TextColor(Label(body,selectedPhase.own_attacker?"→":"←",686,160,34,40,27,true),accent);
   if(pages>1){
    QuietAction(body,"‹",()=>{if(battleCardPage>0){battleCardPage--;Render();}},936,80,26,28,22);
    Label(body,(battleCardPage+1)+" / "+pages,967,84,50,24,12);
    QuietAction(body,"›",()=>{if(battleCardPage+1<pages){battleCardPage++;Render();}},1024,80,26,28,22);
   }
   NativeUI.Set(footer,"text","");
  }
  void DrawShopBadge(IObject row,string title,float x,int background,int foreground){
   Round(row,x,3,105,23,Rgb(background),6);
   TextColor(Label(row,title,x+9,3,92,23,14,true),Rgb(foreground));
  }
  int shopCardPage,shopTransferPage;
  void DrawShopVisit(MetricDetail detail,int index){
   using var timing=RuntimeDiagnostics.Measure("shop");
   QuietAction(body,replayView&&replayDetail?"‹ 리플레이":"‹ 방문 목록",()=>{if(replayView&&replayDetail){CloseReplayDetail();return;}shopDetailRow=-1;Render();},453,37,114,32);
   Label(body,detail.rows[index][0],579,40,460,28,19,true);
   Round(body,352,82,702,295,Color.white,8);
   var visual=detail.shop_visuals!=null&&index<detail.shop_visuals.Length?detail.shop_visuals[index]:null;
   if(visual==null){var text=Label(body,string.Join("\n\n",detail.shop_details[index]),368,95,670,266,17);NativeUI.Set(text,"singleLine",false);return;}
   var cards=visual.cards??Array.Empty<ShopCardVisual>();
   Label(body,"상점 카드",368,90,200,24,16,true);
   int cardPages=Math.Max(1,(cards.Length+3)/4);shopCardPage=Math.Min(shopCardPage,cardPages-1);
   if(cardPages>1){QuietAction(body,"‹",()=>{shopCardPage=Math.Max(0,shopCardPage-1);Render();},914,88,28,26);Label(body,(shopCardPage+1)+" / "+cardPages,944,90,55,24,12);QuietAction(body,"›",()=>{shopCardPage=Math.Min(cardPages-1,shopCardPage+1);Render();},1006,88,28,26);}
   for(int i=shopCardPage*4;i<Math.Min(cards.Length,shopCardPage*4+4);i++){
    var card=cards[i];float x=368+(i%4)*168;
    Round(body,x,119,158,119,sectionBackground,6);
    if(!StatItemImages.Card(body,card.definition_id,x+5,126,48,68))Label(body,"이미지 없음",x+5,142,48,30,10);
    var name=Label(body,card.name,x+59,126,94,65,14,true);NativeUI.Set(name,"singleLine",false);NativeUI.Set(name,"tooltips",card.name);TextColor(name,CardTypeColor(card.definition_id));
    var badge=Label(body,card.status,x+8,204,142,25,13,true);TextColor(badge,card.status=="구매"?new Color(.12f,.47f,.28f,1f):ink);
   }
   if(cards.Length==0)Label(body,visual.purchase_summary,368,129,650,50,16);
   var transfers=visual.transfers??Array.Empty<ShopTransferVisual>();
   Label(body,"코인 전달",368,245,160,24,15,true);
   if(transfers.Length==0)Label(body,"전달 없음",368,278,300,26,14);
   else{
    shopTransferPage=Math.Min(shopTransferPage,transfers.Length-1);var transfer=transfers[shopTransferPage];
    DrawShopTransferPerson(transfer.sender,500f,ShopBalanceText(transfer.sender_before,transfer.sender_after),Rgb(0xC93640));
    DrawShopTransferPerson(transfer.recipient,830f,ShopBalanceText(transfer.recipient_before,transfer.recipient_after),Rgb(0x236B45));
    CenteredShopLabel("→",612f,271f,170f,45f,40,true);
    if(transfers.Length>1){QuietAction(body,"‹",()=>{shopTransferPage=Math.Max(0,shopTransferPage-1);Render();},914,245,28,26);Label(body,(shopTransferPage+1)+" / "+transfers.Length,944,247,55,24,12);QuietAction(body,"›",()=>{shopTransferPage=Math.Min(transfers.Length-1,shopTransferPage+1);Render();},1006,245,28,26);}
   }
   NativeUI.Set(footer,"text","");
  }
  static string ShopBalanceText(int? before,int? after){return before.HasValue&&after.HasValue?before+" → "+after:"잔액 미확인";}
  IObject CenteredShopLabel(string text,float x,float y,float width,float height,int size,bool bold){
   var label=Label(body,text,x,y,width,height,size,bold);
   var format=NativeUI.Get(label,"textFormat");NativeUI.Set(format,"align",1);NativeUI.Set(label,"textFormat",format);
   NativeUI.Set(label,"tooltips",text);return label;
  }
  void DrawShopTransferPerson(ShopPersonVisual person,float x,string change,Color color){
   if(person==null)return;
   portraits.Add(body,new MatchAppearance{hero_id=person.hero_id,standing_painting_id=person.standing_painting_id},x,268,65,62);
   // All three elements share the portrait's horizontal centre.
   CenteredShopLabel(person.name,x-37.5f,331f,140f,20f,12,true);
   float center=x+32.5f;
   var delta=CenteredShopLabel(change,center-60f,351f,120f,22f,14,true);TextColor(delta,color);
   float textWidth=NativeUI.Float(delta,"textWidth");
   if(textWidth<=0)textWidth=change.Length*10f;
   float left=center-(Math.Min(textWidth,120f)+20f)/2f;
   if(BattleStatIcons.Add(body,"gold",left,354f,16f))NativeUI.Set(delta,"x",center-50f);
  }
  bool replayView,replayPlaying,replayDetail,replayNeedsStart;long replayTurnPlayer,replayPreferredTurnPlayer;int replayRound=-1,replayStepIndex,replayInternalPage,replayInventoryPage;long replaySelectedEntity;float replayNextStep;ReplayViewData replayData;IObject replayTurnButton;
  string CurrentReplayId(){
   if(snapshot?.details!=null&&selected>=0&&selected<snapshot.details.Length&&!string.IsNullOrEmpty(snapshot.details[selected].replay_id))return snapshot.details[selected].replay_id;
   int index=page*8+selected;return selected>=0&&snapshot?.history_entries!=null&&index>=0&&index<snapshot.history_entries.Length?snapshot.history_entries[index].replay_id:"";
  }
  IObject replayLoadingTitle,replayRetry;float replayLoadingSince;
  void UpdateReplayLoadingUI(){
   if(!open||!replayView||replayLoadingTitle==null)return;
   bool current=replayData!=null&&replayData.replay_id==CurrentReplayId();
   string state=current&&!replayData.ready?replayData.preparation:null;
   NativeUI.Set(replayLoadingTitle,"text",ReplayLoadingText.Title(state,current?replayData.note:null,current&&replayData.ready&&replayData.round!=replayRound,replayRound));
   if(replayRetry!=null)NativeUI.Set(replayRetry,"visible",ReplayLoadingText.ShowRetry(cacheRefreshFailed||state=="failed"||state=="excluded",Time.realtimeSinceStartup-replayLoadingSince));
  }
  readonly Dictionary<int,ReplayViewData> replayRounds=new Dictionary<int,ReplayViewData>();
  string replayCacheMatch;long replayCacheOwner;int? replayFetchRound;
  void ClearReplayRounds(){replayBoundaryDirection=0;replayRounds.Clear();replayCacheMatch=null;replayFetchRound=null;}
  void EnsureReplayRoundCache(){string id=CurrentReplayId();if(replayCacheMatch!=id||replayCacheOwner!=owner){ClearReplayRounds();replayCacheMatch=id;replayCacheOwner=owner;}}
  void RequestReplayView(){
   if(!replayView||string.IsNullOrEmpty(CurrentReplayId()))return;EnsureReplayRoundCache();
   if(replayRounds.TryGetValue(replayRound,out var cached)){
    // Invalidate any in-flight prefetch before switching locally.
    requestId=Math.Max(requestId+1,DateTime.UtcNow.Ticks);awaitingSnapshot=false;replayFetchRound=null;
    ApplyReplayData(cached);PrefetchReplayRound();return;
   }
   Request();
  }
  void ReceiveReplayRound(ReplayViewData value){
   EnsureReplayRoundCache();bool background=replayFetchRound.HasValue;
   if(background&&value.ready&&value.round!=replayFetchRound.Value)return;
   if(!background&&replayRound>=0&&value.ready&&value.round!=replayRound)return;
   replayFetchRound=null;awaitingSnapshot=!background&&!value.ready&&value.preparation!="failed"&&value.preparation!="excluded";
   if(value.ready)replayRounds[value.round]=value;
   if(!background){bool redraw=value.ready||replayData==null||replayData.replay_id!=value.replay_id||replayData.ready;ApplyReplayData(value);if(redraw)Render();else UpdateReplayLoadingUI();}
   if(value.ready)PrefetchReplayRound();
  }
  void PrefetchReplayRound(){
   if(!open||!replayView||awaitingSnapshot||replayData==null||!replayData.ready)return;
   EnsureReplayRoundCache();
   // One low-priority request at a time; explicit navigation supersedes it.
   var rounds=replayData.rounds??Array.Empty<int>();
   for(int i=0;i<rounds.Length;i++){
    int round=rounds[i];if(replayRounds.ContainsKey(round))continue;
    Request(false,round);return;
   }
  }
  int? replayExpandedNode;int replayOccupantPage,replayHpPage,replaySpawnPage,replayHandPage;
  void SetReplayStep(int index){
   replayStatusScroll=0;replayExpandedNode=null;replayOccupantPage=replayHpPage=replaySpawnPage=replayHandPage=replayInternalPage=0;
   replayStepIndex=index;long player=ReplayNavigation.PlayerAt(replayData?.steps,index);
   if(player>0){if(replayTurnPlayer!=player)replayInventoryPage=0;replayPreferredTurnPlayer=replayTurnPlayer=selectedPlayer=player;replaySelectedEntity=player;}
   else{replayTurnPlayer=0;replaySelectedEntity=0;}
  }
  void ApplyReplayData(ReplayViewData value){
   bool start=replayNeedsStart||replayData==null||replayData.replay_id!=value.replay_id||replayData.round!=value.round;
   int frame=replayData?.steps!=null&&replayStepIndex>=0&&replayStepIndex<replayData.steps.Length?replayData.steps[replayStepIndex].frame:-1;
   int sequence=replayData?.steps!=null&&replayStepIndex>=0&&replayStepIndex<replayData.steps.Length?replayData.steps[replayStepIndex].sequence:-1;
   replayData=value;if(!value.ready)return;replayRound=value.round;var steps=value.steps??Array.Empty<ReplayViewStep>();
   int index=start?ReplayNavigation.Start(steps,replayPreferredTurnPlayer):Array.FindLastIndex(steps,s=>s.frame<=frame);
   if(!start&&sequence>=0){int exact=Array.FindIndex(steps,s=>s.sequence==sequence&&s.frame==frame);if(exact>=0)index=exact;}
   replayNeedsStart=false;index=Math.Max(0,index);
   if(replayBoundaryDirection!=0){int direction=replayBoundaryDirection;replayBoundaryDirection=0;SetReplayStep(direction>0?0:Math.Max(0,steps.Length-1));return;}
   // A background refresh of the same record must keep an open occupant
   // panel, inspected character, and its paging intact.
   if(!start&&index<steps.Length&&steps[index].frame==frame)replayStepIndex=index;
   else SetReplayStep(index);
  }
  void UpdateReplayAnimation(float now){
   if(!open||!replayView||!replayPlaying||heldReplayDirection!=0||replayData?.steps==null||now<replayNextStep)return;
   RuntimeDiagnostics.ActionName("replay_playback");replayNextStep=now+1.1f;if(replayStepIndex+1<replayData.steps.Length){SetReplayStep(replayStepIndex+1);RefreshReplayStep();}else{replayPlaying=false;UpdatePlayLabel();}
  }
  void SelectReplayRound(int value){RuntimeDiagnostics.ActionName("replay_turn");
   replayBoundaryDirection=0;
   if(replayData?.rounds==null||Array.IndexOf(replayData.rounds,value)<0)return;CloseDropdown();replayRound=value;replayExpandedNode=null;replayNeedsStart=true;replayPreferredTurnPlayer=replayTurnPlayer>0?replayTurnPlayer:replayPreferredTurnPlayer;replayPlaying=false;replayDetail=false;replayStepIndex=0;RequestReplayView();Render();
  }
  int replayBoundaryDirection;
  void MoveReplayRecord(int direction){
   if(replayData==null||!replayData.ready||replayData.round!=replayRound)return;
   var steps=replayData.steps??Array.Empty<ReplayViewStep>();bool wasPlaying=replayPlaying;replayPlaying=false;
   int index=replayStepIndex+direction;
   if(index>=0&&index<steps.Length){SetReplayStep(index);if(wasPlaying)UpdatePlayLabel();RefreshReplayStep();return;}
   var rounds=replayData.rounds??Array.Empty<int>();int next=Array.IndexOf(rounds,replayRound)+direction;
   if(next<0||next>=rounds.Length){if(wasPlaying)UpdatePlayLabel();return;}
   CloseDropdown();replayBoundaryDirection=direction;replayRound=rounds[next];replayNeedsStart=true;
   replayExpandedNode=null;replayDetail=false;replayStepIndex=0;RequestReplayView();Render();
  }
  void CloseReplayDetail(){replayDetail=false;replayInternalPage=0;Render();}
  void OpenReplayDetail(){RuntimeDiagnostics.ActionName("replay_detail_open");replayPlaying=false;replayDetail=true;replayInternalPage=0;battlePhaseIndex=battleCardPage=shopCardPage=shopTransferPage=0;battleBuffPages.Clear();battleChipPages.Clear();chipDetailPage=0;Render();}
  void JumpReplayCharacter(long player){
   int first=ReplayNavigation.TurnStart(replayData?.steps,player);if(first<0)return;
   CloseDropdown();replayExpandedNode=null;selectedPlayer=player;replayTurnPlayer=player;replaySelectedEntity=player;replayStepIndex=first;replayPlaying=false;replayDetail=false;replayInternalPage=replayInventoryPage=0;UpdatePlayLabel();RefreshReplayStep();
  }
  void DrawReplayCharacters(ReplayViewStep[] steps){
   using var timing=RuntimeDiagnostics.Measure("replay_characters");
   if(steps.Length==0)return;
   var players=new List<ReplayMapEntity>();foreach(var entity in steps[0].entities??Array.Empty<ReplayMapEntity>())if(entity.kind=="player")players.Add(entity);
   Label(body,"차례 이동",557,5,70,23,12);
   for(int i=0;i<players.Count&&i<8;i++){
    var person=players[i];float x=634+i*51;bool available=ReplayNavigation.TurnStart(steps,person.player_id)>=0;
    var tile=Component(body,x,0,45,30);NativeUI.Set(tile,"opaque",true);
    bool chosen=replayTurnPlayer==person.player_id;
    Round(tile,0,0,45,30,chosen?accent:sectionBackground,6);Round(tile,2,2,41,26,chosen?lavender:Color.white,5);
    portraits.Add(tile,new MatchAppearance{hero_id=person.hero_id,standing_painting_id=person.standing_painting_id},3,1,39,28);
    NativeUI.Set(tile,"tooltips",person.label+(available?" · 이 턴의 차례로 이동":" · 이 턴에 차례 기록 없음"));NativeUI.Set(tile,"grayed",!available);
    if(available)Bind(tile,()=>JumpReplayCharacter(person.player_id));
   }
  }
  void ReplayLine(IObject layer,float x,float y,float endX,float endY,Color color,float width,bool dashed=false){
   float dx=endX-x,dy=endY-y;float length=(float)Math.Sqrt(dx*dx+dy*dy);if(length<.1f)return;
   if(dashed){float ux=dx/length,uy=dy/length;for(float offset=0;offset<length;offset+=10f){float end=Math.Min(length,offset+5f);ReplayLine(layer,x+ux*offset,y+uy*offset,x+ux*end,y+uy*end,color,width);}return;}
   var graph=Round(layer,x,y,length,width,color,0);NativeUI.Set(graph,"rotation",(float)(Math.Atan2(dy,dx)*180/Math.PI));NativeUI.Set(graph,"touchable",false);
  }
  IObject board,boardPath,replayPrev,replayNext,replayPlay;
  ReplayViewData drawnReplay;
  ReplayMapNode[] boardNodes;
  int replayChildren;
  readonly Dictionary<int,Tuple<float,float>> boardPositions=new Dictionary<int,Tuple<float,float>>();
  readonly HashSet<string> boardEdges=new HashSet<string>();
  readonly Dictionary<int,IObject> boardTiles=new Dictionary<int,IObject>();
  readonly Dictionary<int,ReplayMapLand> boardLands=new Dictionary<int,ReplayMapLand>(),boardPrevious=new Dictionary<int,ReplayMapLand>();
  void ResetReplayBoard(){
   board=boardPath=replayPrev=replayNext=replayPlay=null;drawnReplay=null;replayChildren=0;boardNodes=null;
   boardPositions.Clear();boardEdges.Clear();boardTiles.Clear();boardPrevious.Clear();boardLands.Clear();
  }
  ReplayMapNode[] NodesFor(ReplayViewData data,ReplayViewStep step){
   if(data.layouts!=null&&step.layout_index>=0&&step.layout_index<data.layouts.Length)
    return data.layouts[step.layout_index]?.nodes??Array.Empty<ReplayMapNode>();
   return data.nodes??Array.Empty<ReplayMapNode>();
  }
  void UpdatePlayLabel(){
   if(replayPlay==null||!paints.TryGetValue(replayPlay.Pointer,out var paint))return;
   string label=replayPlaying?"일시정지":"재생";
   NativeUI.Set(paint.Text,"text",label);NativeUI.Set(replayPlay,"tooltips",label);
  }
  void RefreshReplayStep(){
   if(!open||!replayView||replayDetail||replayChildren<=0||!ReferenceEquals(drawnReplay,replayData)||
      replayData.round!=replayRound||replayData.steps==null||replayStepIndex<0||replayStepIndex>=replayData.steps.Length||
      !ReferenceEquals(boardNodes,NodesFor(replayData,replayData.steps[replayStepIndex]))){Render();return;}
   ClearBody(replayChildren);DrawReplayStep(replayData,replayData.steps);
  }
  void DrawReplayView(GameDetail game){
   using var timing=RuntimeDiagnostics.Measure("replay_controls");
   Label(body,"리플레이 · "+(game.map_name??(snapshot?.rows!=null&&selected>=0&&selected<snapshot.rows.Length?snapshot.rows[selected][2]:"")),8,0,540,30,20,true);
   var data=replayData;
   if(data==null||data.replay_id!=game.replay_id||!data.ready||(replayRound>=0&&data.round!=replayRound)){
    replayLoadingTitle=Label(body,"",14,85,1010,65,19);
    replayRetry=QuietAction(body,"다시 불러오기",RequestReplayView,14,162,160,32,15);UpdateReplayLoadingUI();NativeUI.Set(footer,"text","");return;
   }
   var steps=data.steps??Array.Empty<ReplayViewStep>();replayStepIndex=Math.Max(0,Math.Min(replayStepIndex,steps.Length-1));
   replayTurnButton=QuietAction(body,data.round+"턴  ▾",()=>{replayPlaying=false;ToggleDropdown(5);},4,36,150,30,17);
   if(replayDetail&&steps.Length>0){
    if(steps[replayStepIndex].kind!="battle")DrawReplayCharacters(steps);
    DrawReplayDetail(steps[replayStepIndex]);return;
   }
   replayPrev=QuietAction(body,"‹",()=>MoveReplayRecord(-1),204,36,32,30,22);
   replayPlay=QuietAction(body,replayPlaying?"일시정지":"재생",()=>{replayPlaying=!replayPlaying;replayNextStep=Time.realtimeSinceStartup+1.1f;UpdatePlayLabel();},242,36,90,30,15);
   replayNext=QuietAction(body,"›",()=>MoveReplayRecord(1),338,36,32,30,22);
   Round(body,0,75,654,305,Color.white,10);Round(body,668,75,386,305,Color.white,10);
   if(steps.Length==0){Label(body,"이 턴의 기록이 없습니다.",688,97,346,35,16);return;}
   board=Component(body,0,0,654,380);NativeUI.Set(board,"opaque",false);
   drawnReplay=data;replayChildren=(int)NativeUI.Long(body,"numChildren");
   DrawReplayStep(data,steps);
  }
  void DrawReplayStep(ReplayViewData data,ReplayViewStep[] steps){
   using var timing=RuntimeDiagnostics.Measure("replay_status");
   DrawReplayCharacters(steps);
   Label(body,(steps.Length>0?replayStepIndex+1:0)+" / "+steps.Length+" 기록",388,39,174,25,15);
   if(steps.Length>0){var current=steps[replayStepIndex];string phase=current.phase=="system"?"시스템 처리":current.phase=="round"?"라운드 처리":current.phase=="npc"?"몬스터 차례":current.phase=="setup"?"경기 준비":"캐릭터 차례";Label(body,phase,730,39,310,25,13,true);}
   var step=steps[replayStepIndex];var positions=boardPositions;var edges=boardEdges;
   var nodes=NodesFor(data,step);
   if(nodes.Length==0){var missing=Label(body,data.note,24,160,604,120,17);NativeUI.Set(missing,"singleLine",false);}
   else{
    using(RuntimeDiagnostics.Measure(boardNodes==null?"map_create":"map_update")){
    if(boardNodes==null){
     float minX=float.MaxValue,minY=float.MaxValue,maxX=float.MinValue,maxY=float.MinValue;
    foreach(var n in nodes){minX=Math.Min(minX,n.x);minY=Math.Min(minY,n.y);maxX=Math.Max(maxX,n.x);maxY=Math.Max(maxY,n.y);}
    float scale=Math.Min(582f/Math.Max(1f,maxX-minX),233f/Math.Max(1f,maxY-minY));
    foreach(var n in nodes)positions[n.node_id]=Tuple.Create(327f+(n.x-(minX+maxX)/2)*scale,236f+(n.y-(minY+maxY)/2)*scale);

    foreach(var n in nodes)foreach(int other in n.neighbors??Array.Empty<int>())if(positions.TryGetValue(other,out var end)){
     string key=Math.Min(n.node_id,other)+":"+Math.Max(n.node_id,other);if(!edges.Add(key))continue;var start=positions[n.node_id];ReplayLine(board,start.Item1,start.Item2,end.Item1,end.Item2,lavender,1.5f);
    }
     boardPath=Component(board,0,0,654,380);NativeUI.Set(boardPath,"touchable",false);
     boardNodes=nodes;
    }else NativeUI.Call(boardPath,"RemoveChildren",0,-1,true);
    var path=step.path??Array.Empty<int>();for(int i=1;i<path.Length;i++)if(positions.TryGetValue(path[i-1],out var start)&&positions.TryGetValue(path[i],out var end))ReplayLine(boardPath,start.Item1,start.Item2,end.Item1,end.Item2,accent,3f,!edges.Contains(Math.Min(path[i-1],path[i])+":"+Math.Max(path[i-1],path[i])));
    boardLands.Clear();var lands=boardLands;foreach(var land in step.lands??Array.Empty<ReplayMapLand>())lands[land.node_id]=land;
    foreach(var n in nodes){var point=positions[n.node_id];ReplayMapLand land;lands.TryGetValue(n.node_id,out land);
     if(!boardTiles.TryGetValue(n.node_id,out var tile)){
      tile=Component(board,point.Item1-9,point.Item2-9,18,18);NativeUI.Set(tile,"opaque",true);boardTiles[n.node_id]=tile;
     }else{
      boardPrevious.TryGetValue(n.node_id,out var old);
      if(old?.land_type==land?.land_type&&old?.name==land?.name)continue;
      NativeUI.Call(tile,"RemoveChildren",0,-1,true);NativeUI.Set(tile,"tooltips","");
     }
     boardPrevious[n.node_id]=land;
     Round(tile,0,0,18,18,sectionBackground,5);
     if(land!=null){if(!StatItemImages.Land(tile,land.land_type,0,0,18,18))Label(tile,"?",0,1,18,17,9);NativeUI.Set(tile,"tooltips",land.name);}
     else Label(tile,"?",0,1,18,17,9);
    }
    }
    using var markersTiming=RuntimeDiagnostics.Measure("map_markers");
    var groups=new Dictionary<int,List<ReplayMapEntity>>();foreach(var entity in step.entities??Array.Empty<ReplayMapEntity>())if(positions.ContainsKey(entity.node)){if(!groups.ContainsKey(entity.node))groups[entity.node]=new List<ReplayMapEntity>();groups[entity.node].Add(entity);}
    var occupied=new List<Tuple<float,float>>();var groupNodes=new List<int>(groups.Keys);groupNodes.Sort();
    foreach(int node in groupNodes){
     var people=groups[node];people.Sort((a,b)=>a.player_id.CompareTo(b.player_id));
     var person=people.Find(p=>p.player_id==replaySelectedEntity)??people.Find(p=>p.player_id==replayTurnPlayer)??people[0];
     var point=positions[node];var placed=ReplayMapMarkers.Place(node,positions,occupied);float x=placed.Item1,y=placed.Item2;
     bool chosen=people.Exists(p=>p.player_id==(replaySelectedEntity>0?replaySelectedEntity:replayTurnPlayer));
     ReplayLine(body,point.Item1,point.Item2,x+9,y+11,chosen?accent:lavender,1f);
     var unit=Component(body,x,y,18,22);NativeUI.Set(unit,"opaque",true);
     Round(unit,0,0,18,22,chosen?accent:person.kind=="npc"?Rgb(0xFAE4E6):sectionBackground,4);
     if(chosen)Round(unit,1,1,16,20,Color.white,3);
     portraits.Add(unit,new MatchAppearance{hero_id=person.hero_id,standing_painting_id=person.standing_painting_id},2,1,14,20);
     if(people.Count>1){Round(unit,3,13,15,9,Color.white,2);Label(unit,"+"+(people.Count-1),3,12,15,11,7,true);}
     NativeUI.Set(unit,"tooltips",person.label+(people.Count>1?" 외 "+(people.Count-1)+"명":"")+" · 클릭하여 확인");
     int groupNode=node;Bind(unit,()=>{replayExpandedNode=replayExpandedNode==groupNode?(int?)null:groupNode;replayOccupantPage=0;replayPlaying=false;UpdatePlayLabel();RefreshReplayStep();});
    }

   }
   if(replayExpandedNode.HasValue){DrawReplayOccupants(step,replayExpandedNode.Value);NativeUI.Set(footer,"text","");return;}
   string titleText=step.mission_starts?.Length>0?"미션 시작":step.kind=="change"?"상태·능력치 변화":step.kind=="mission"&&step.mission_detail!=null?step.mission_detail.status+" · "+step.mission_detail.title:ReplayNavigation.ActionTitle(step);
   if(step.kind=="card"&&!string.IsNullOrEmpty(step.action_name))titleText="카드 사용 · "+step.action_name;
   if(step.kind=="skill"&&!string.IsNullOrEmpty(step.action_name))titleText="스킬 사용 · "+step.action_name;
   if(step.kind=="star")titleText="스타 획득";
   if(!string.IsNullOrEmpty(step.origin_title))titleText=step.origin_title;
   if(!string.IsNullOrEmpty(step.buff_change_title))titleText=step.buff_change_title;
   if(step.movement_kills?.Length>0)titleText="이동 중 공격";
   var title=Label(body,titleText,684,87,352,43,14,true);NativeUI.Set(title,"singleLine",false);NativeUI.Set(title,"tooltips",step.text);
   if((step.kind=="event"||step.kind=="system_effect")&&StatItemImages.EventArt(body,step.event_image,684f,85f,53f,42f)){
    NativeUI.Set(title,"x",744f);NativeUI.Set(title,"width",292f);
   }
   ColorReplayNames(title,titleText,step.named_items);
   if(step.mission_starts?.Length>0)TextColor(title,accent);
   else if(step.mission_detail!=null)TextColor(title,step.mission_detail.state==2?Rgb(0x236B45):step.mission_detail.state==3?Rgb(0xC93640):accent);
   if(step.mission_starts!=null&&step.mission_starts.Length>0){
    var missions=step.mission_starts;int pages=Math.Max(1,(missions.Length+5)/6);replayInternalPage=Math.Max(0,Math.Min(replayInternalPage,pages-1));var lines=new List<string>();
    for(int i=replayInternalPage*6;i<Math.Min(missions.Length,replayInternalPage*6+6);i++)lines.Add("· "+missions[i].title);
    var list=Label(body,string.Join("\n",lines),684,140,348,220,15,true);NativeUI.Set(list,"singleLine",false);NativeUI.Set(list,"tooltips",string.Join("\n",lines));
    if(pages>1)QuietAction(body,"›",()=>{replayInternalPage=(replayInternalPage+1)%pages;RefreshReplayStep();},1008,87,26,26,20,"시작 미션 다음 페이지");
    NativeUI.Set(footer,"text","");return;
   }
   if(step.kind=="mission"&&step.mission_detail!=null){var progress=Label(body,string.Join("\n",step.mission_detail.lines??Array.Empty<string>()),684,146,348,220,15,true);NativeUI.Set(progress,"singleLine",false);NativeUI.Set(footer,"text","");return;}
   if(step.kind=="star"){DrawReplayStars(step.star_changes);NativeUI.Set(footer,"text","");return;}
   if(step.kind=="shop"&&step.shop_detail?.rows?.Length>0){var row=step.shop_detail.rows[0];var badges=Component(body,804,84,240,27);if(row.Length>1&&!string.IsNullOrEmpty(row[1]))DrawShopBadge(badges,row[1],0,0xE7F3E9,0x24603A);if(row.Length>2&&!string.IsNullOrEmpty(row[2]))DrawShopBadge(badges,row[2],115,0xFFF1D6,0x805410);}
   if(step.kind=="spawn"||(step.kind=="event"&&step.spawned_entities?.Length>0)){DrawReplaySpawns(step.spawned_entities);NativeUI.Set(footer,"text","");return;}

   ReplayMapEntity subject=null;long identity=(step.kind=="round_bonus"||step.phase=="system")?0:(step.kind=="chip"||step.kind=="event")&&step.subject>0?step.subject:step.kind=="hand"&&step.hand_changes?.Length>0?step.hand_changes[0].player_id:replaySelectedEntity>0?replaySelectedEntity:step.subject>0?step.subject:step.actor;
   foreach(var entity in step.entities??Array.Empty<ReplayMapEntity>())if(entity.player_id==identity){subject=entity;break;}
   bool hasDetail=ReplayDetailPolicy.HasAdditionalInformation(step,subject?.player_id??0);
   if(!hasDetail&&step.kind=="card"&&StatItemImages.Card(body,step.card_id,684f,87f,26f,36f)){
    NativeUI.Set(title,"x",720f);NativeUI.Set(title,"width",316f);
   }
   if(hasDetail)QuietAction(body,"세부 기록  ›",OpenReplayDetail,684,128,348,27,14);
   int statusStart=(int)NativeUI.Long(body,"numChildren");replayStatusNextY=157;
   var hpChanges=ReplayHpSummary.ReadAll(step);
   hpChanges.RemoveAll(c=>c.before==c.after);
   var handChange=subject!=null&&step.hand_changes!=null?Array.Find(step.hand_changes,c=>c.player_id==subject.player_id):null;
   Action changes=()=>DrawReplayChanges(hpChanges.FindAll(c=>subject==null||c.player_id!=subject.player_id||c.stat=="hp_max"),step,subject?.player_id??0);
   if(subject!=null)DrawReplayInventory(subject,hpChanges,handChange,changes);else changes();
   float statusOffset=hasDetail?0f:27f;
   if(statusOffset>0){int last=(int)NativeUI.Long(body,"numChildren");for(int i=statusStart;i<last;i++){var child=NativeUI.Call(body,"GetChildAt",i);NativeUI.Set(child,"y",NativeUI.Float(child,"y")-statusOffset);}}
   WrapReplayStatus(statusStart,replayStatusNextY-statusOffset,678f,155f-statusOffset,366f,220f+statusOffset);

   NativeUI.Set(footer,"text","");
  }
  void DrawReplayInventory(ReplayMapEntity person,List<ReplayStatChange> changes,ReplayHandChange handChange,Action preview){
   using var timing=RuntimeDiagnostics.Measure("replay_inventory");
   bool stars=person.kind=="player"&&person.star.HasValue;
   if(stars)TextColor(Label(body,"★ "+person.star.Value,961,157,73,22,13,true),Rgb(0xAF7200));
   var who=Label(body,person.label,684,157,stars?273:350,22,12,true);NativeUI.Set(who,"tooltips",person.label);
   foreach(var item in new[]{Tuple.Create("hp",684f,178f,person.hp.ToString()+" / "+person.hp_max),Tuple.Create("gold",822f,178f,person.gold.ToString()),Tuple.Create("attack",684f,203f,person.attack.HasValue?person.attack.ToString():"?"),Tuple.Create("defense",802f,203f,person.defense.HasValue?person.defense.ToString():"?"),Tuple.Create("movement",920f,203f,person.movement.HasValue?ReplayStatNumber("movement",person.movement.Value):"?")}){
    BattleStatIcons.Add(body,item.Item1,item.Item2,item.Item3+3,17);var change=changes.Find(c=>c.player_id==person.player_id&&c.stat==item.Item1);
    string value=change!=null?ReplayStatNumber(item.Item1,change.before)+" → "+ReplayStatNumber(item.Item1,change.after)+(item.Item1=="hp"?" / "+person.hp_max:""):item.Item4;
    var label=BattleStatValue(value,item.Item2+23,item.Item3,item.Item1=="gold"?180:item.Item1=="hp"?110:92,12);
    if(change!=null)TextColor(label,change.after<change.before?Rgb(0xC93640):change.after>change.before?Rgb(0x236B45):ink);
   }
   int[] counts={(person.buffs??Array.Empty<BattleBuff>()).Length,(person.chips??Array.Empty<BattleChip>()).Length,(person.cards??Array.Empty<BattleCardDetail>()).Length};string[] labels={"상태","칩",person.cards_known?"손패":"손패*"};replayStatusNextY=229;preview();float y=replayStatusNextY;
   var added=new Dictionary<int,int>();foreach(var card in handChange?.added??Array.Empty<ReplayHandCard>())added[card.definition_id]=card.count;
   for(int row=0;row<3;row++){
    Label(body,labels[row],684,y+4,42,22,11,true);if(counts[row]==0)Label(body,"없음",732,y+4,120,22,11);
    for(int i=0;i<counts[row];i++){
     var tile=Component(body,732+(i%8)*33,y+(i/8)*30,28,28);NativeUI.Set(tile,"opaque",true);string name;int count=0;
     if(row==0){var item=person.buffs[i];name=item.name;count=item.show_count?item.progress:0;if(!StatItemImages.Buff(tile,item.definition_id,0,0,25,25)){Round(tile,0,0,25,25,sectionBackground,3);Label(tile,"?",7,3,18,20,12);}}
     else if(row==1){var item=person.chips[i];name=item.name;count=item.count>1?item.count:0;if(!StatItemImages.Chip(tile,item.definition_id,0,0,25,25))Label(tile,"?",7,3,18,20,12);itemTooltipColors[tile.Pointer]=ChipRarityColor(item.rarity);}
     else{var item=person.cards[i];bool isAdded=added.TryGetValue(item.definition_id,out int remaining)&&remaining>0;if(isAdded){added[item.definition_id]=remaining-1;Round(tile,0,0,26,28,Rgb(0x3D9959),3);}name=(isAdded?"추가 · ":"")+item.name+(person.cards_known?"":" · 마지막 확인 손패");if(!StatItemImages.Card(tile,item.definition_id,1,1,23,26))Label(tile,"?",7,3,18,20,12);itemTooltipColors[tile.Pointer]=CardTypeColor(item.definition_id);}
     buffTooltipNames[tile.Pointer]=name;Bind(tile,()=>{});if(count>0){Round(tile,14,15,14,12,Color.white,2);Label(tile,count.ToString(),14,14,18,15,9,true);}
    }
    y+=Math.Max(1,(counts[row]+7)/8)*30+4;
   }
   var removed=handChange?.removed??Array.Empty<ReplayHandCard>();
   if(removed.Length>0){TextColor(Label(body,"제외",684,y+4,42,22,11,true),Rgb(0xC93640));for(int i=0;i<removed.Length;i++){
    var card=removed[i];var tile=Component(body,732+(i%8)*33,y+(i/8)*30,28,28);NativeUI.Set(tile,"opaque",true);Round(tile,0,0,26,28,Rgb(0xC93640),3);StatItemImages.Card(tile,card.definition_id,1,1,23,26);buffTooltipNames[tile.Pointer]="제외 · "+card.name+(card.count>1?" ×"+card.count:"");itemTooltipColors[tile.Pointer]=CardTypeColor(card.definition_id);Bind(tile,()=>{});if(card.count>1)Label(tile,card.count.ToString(),14,14,18,15,9,true);
   }y+=((removed.Length+7)/8)*30+4;}
   replayStatusNextY=y+5;
  }
  IObject replayStatusViewport,replayStatusContent,replayStatusThumb;float replayStatusScroll,replayStatusMax,replayStatusNextY;
  void WrapReplayStatus(int first,float bottom,float originX=678f,float originY=155f,float width=366f,float visibleHeight=220f){
   int count=(int)NativeUI.Long(body,"numChildren")-first;if(count<=0)return;var children=new List<IObject>();for(int i=0;i<count;i++)children.Add(NativeUI.Call(body,"GetChildAt",first+i));
   float height=Math.Max(visibleHeight,bottom-originY+8f);replayStatusMax=Math.Max(0f,height-visibleHeight);replayStatusScroll=Math.Max(0f,Math.Min(replayStatusScroll,replayStatusMax));
   replayStatusViewport=Component(body,originX,originY,width,visibleHeight);NativeUI.Set(replayStatusViewport,"opaque",true);
   NativeUI.Call(replayStatusViewport,"SetupOverflow",Il2CppSystem.Enum.Parse(NativeUI.Type("FairyGUI.OverflowType"),"Hidden"));
   replayStatusContent=Component(replayStatusViewport,0,-replayStatusScroll,width,height);
   foreach(var child in children){float x=NativeUI.Float(child,"x")-originX,y=NativeUI.Float(child,"y")-originY;NativeUI.Call(replayStatusContent,"AddChild",child);NativeUI.Call(child,"SetXY",x,y);}
   replayStatusThumb=null;if(replayStatusMax>0){float thumb=Math.Max(20f,visibleHeight*visibleHeight/height);Round(body,originX+width+1,originY,3,visibleHeight,sectionBackground,1);replayStatusThumb=Round(body,originX+width+1,originY+replayStatusScroll/replayStatusMax*(visibleHeight-thumb),3,thumb,accent,1);QuietAction(body,"⌃",()=>ScrollReplayStatus(-40f),originX+width-16,originY,15,20,15,"위로 스크롤");QuietAction(body,"⌄",()=>ScrollReplayStatus(40f),originX+width-16,originY+visibleHeight-20,15,20,15,"아래로 스크롤");}
  }
  void ScrollReplayStatus(float amount){
   if(replayStatusContent==null)return;replayStatusScroll=Math.Max(0f,Math.Min(replayStatusScroll+amount,replayStatusMax));NativeUI.Set(replayStatusContent,"y",-replayStatusScroll);
   if(replayStatusThumb!=null&&replayStatusMax>0)NativeUI.Set(replayStatusThumb,"y",NativeUI.Float(replayStatusViewport,"y")+replayStatusScroll/replayStatusMax*(NativeUI.Float(replayStatusViewport,"height")-NativeUI.Float(replayStatusThumb,"height")));HideBuffTooltip();
  }
  void PollReplayStatusScroll(){
   if(!open||!replayView||dropdown!=null||replayStatusViewport==null||replayStatusMax<=0)return;float wheel=Input.mouseScrollDelta.y;if(Math.Abs(wheel)<.001f)return;
   if(Within(NativeUI.Get(NativeUI.Static("FairyGUI.GRoot","inst"),"touchTarget"),replayStatusViewport))ScrollReplayStatus(-wheel*36f);
  }
  static string ReplayStatNumber(string stat,int value)=>stat=="movement"?value.ToString("+0;-0;0"):value.ToString();
  static string ReplayStatValue(List<ReplayStatChange> changes,long player,string stat,int? current){var change=changes.Find(c=>c.player_id==player&&c.stat==stat);return change!=null?change.before+" → "+change.after:current.HasValue?current.Value.ToString():"?";}
  void DrawReplayStars(ReplayStarChange[] changes){
   var stars=changes??Array.Empty<ReplayStarChange>();if(stars.Length==0)return;
   replayHpPage=Math.Max(0,Math.Min(replayHpPage,stars.Length-1));var change=stars[replayHpPage];Label(body,change.label+" · ★"+change.before+" → ★"+change.after,684,150,348,28,14,true);
   var stats=change.stats??Array.Empty<ReplayStatChange>();
   for(int i=0;i<stats.Length&&i<6;i++){
    var stat=stats[i];float top=188+i*(stats.Length>5?24:29);
    string name=stat.stat=="gold"?"코인":stat.stat=="hp"?"HP":stat.stat=="hp_max"?"최대 HP":stat.stat=="attack"?"공격력":stat.stat=="movement"?"이동력":"방어력";
    BattleStatIcons.Add(body,stat.stat=="hp_max"?"hp":stat.stat,684,top+3,18);Label(body,name,712,top,115,25,13,true);BattleStatValue(ReplayStatNumber(stat.stat,stat.before)+" → "+ReplayStatNumber(stat.stat,stat.after),845,top,185,13);
   }
   if(stars.Length>1){QuietAction(body,"‹",()=>{replayHpPage=Math.Max(0,replayHpPage-1);RefreshReplayStep();},684,342,30,28,20);Label(body,(replayHpPage+1)+" / "+stars.Length,826,346,80,24,12);QuietAction(body,"›",()=>{replayHpPage=Math.Min(stars.Length-1,replayHpPage+1);RefreshReplayStep();},1008,342,30,28,20);}
  }
  static string ReplayEscape(string text){return (text??"").Replace("&","&amp;").Replace("<","&lt;").Replace(">","&gt;").Replace("\"","&quot;");}
  void ColorReplayNames(IObject label,string text,ReplayNamedItem[] items){
   if(string.IsNullOrEmpty(text)||items==null||items.Length==0)return;
   var html=new System.Text.StringBuilder();int offset=0;
   while(offset<text.Length){
    ReplayNamedItem found=null;int at=text.Length;
    foreach(var item in items){if(string.IsNullOrEmpty(item.name))continue;int index=text.IndexOf(item.name,offset,StringComparison.Ordinal);if(index>=0&&(index<at||index==at&&(found==null||item.name.Length>found.name.Length))){at=index;found=item;}}
    if(found==null){html.Append(ReplayEscape(text.Substring(offset)));break;}
    html.Append(ReplayEscape(text.Substring(offset,at-offset)));var color=found.kind=="chip"?ChipRarityColor(found.rarity):CardTypeColor(found.definition_id);
    string hex=((int)Math.Round(color.r*255)).ToString("X2")+((int)Math.Round(color.g*255)).ToString("X2")+((int)Math.Round(color.b*255)).ToString("X2");
    html.Append("<font color=\"#"+hex+"\">").Append(ReplayEscape(found.name)).Append("</font>");offset=at+found.name.Length;
   }
   var field=NativeUI.Get(label,"_textField");if(field!=null)NativeUI.Set(field,"htmlText",html.ToString());
  }
  void DrawReplaySpawns(ReplayMapEntity[] spawned){
   var people=spawned??Array.Empty<ReplayMapEntity>();int pages=Math.Max(1,(people.Length+5)/6);replaySpawnPage=Math.Max(0,Math.Min(replaySpawnPage,pages-1));
   for(int n=0;n<6&&replaySpawnPage*6+n<people.Length;n++){
    var person=people[replaySpawnPage*6+n];float left=682+(n%3)*120,top=146+(n/3)*105;
    portraits.Add(body,new MatchAppearance{hero_id=person.hero_id,standing_painting_id=person.standing_painting_id},left+27,top,62,64);
    var label=Label(body,person.label,left+3,top+65,112,34,11,true);NativeUI.Set(label,"singleLine",false);NativeUI.Set(label,"tooltips",person.label);
   }
   if(pages>1){QuietAction(body,"‹",()=>{replaySpawnPage=Math.Max(0,replaySpawnPage-1);RefreshReplayStep();},684,342,30,28,20);Label(body,(replaySpawnPage+1)+" / "+pages,826,346,80,24,12);QuietAction(body,"›",()=>{replaySpawnPage=Math.Min(pages-1,replaySpawnPage+1);RefreshReplayStep();},1008,342,30,28,20);}
  }
  void DrawReplayChanges(List<ReplayStatChange> stats,ReplayViewStep step,long shownPerson){
   var groups=new Dictionary<long,List<ReplayChangeDescription>>();
   void Add(ReplayChangeDescription value){if(!groups.ContainsKey(value.player_id))groups[value.player_id]=new List<ReplayChangeDescription>();groups[value.player_id].Add(value);}
   foreach(var change in stats)Add(new ReplayChangeDescription{player_id=change.player_id,label=change.label,stat=change.stat,text=ReplayStatNumber(change.stat,change.before)+" → "+ReplayStatNumber(change.stat,change.after)});
   var descriptions=new List<ReplayChangeDescription>();if(step.internal_events!=null){foreach(var e in step.internal_events)descriptions.AddRange(e.change_descriptions??Array.Empty<ReplayChangeDescription>());}else descriptions.AddRange(step.change_descriptions??Array.Empty<ReplayChangeDescription>());
   var seen=new HashSet<string>();foreach(var d in descriptions){
    bool iconBuff=d.stat=="buff"&&Array.Exists(step.effect_buff_changes??Array.Empty<ReplayBuffChange>(),b=>b.player_id==d.player_id&&d.text.StartsWith(b.name+" ",StringComparison.Ordinal));
    if(!iconBuff&&((step.phase=="system"&&d.stat=="cards")||d.stat=="buff"||d.stat=="node"||d.stat=="chip"||d.stat=="appearance")&&seen.Add(d.player_id+":"+d.text))Add(d);
   }
   float y=replayStatusNextY;
   foreach(var pair in groups){if(pair.Key!=shownPerson){bool killed=Array.IndexOf(step.movement_kills??Array.Empty<long>(),pair.Key)>=0||Array.Exists(step.card_effect?.targets??Array.Empty<ReplayCardTarget>(),t=>t.player_id==pair.Key&&t.defeated);var name=Label(body,pair.Value[0].label,684,y,killed?270:345,23,12,true);NativeUI.Set(name,"tooltips",pair.Value[0].label);if(killed)TextColor(Label(body,"처치",966,y,65,23,12,true),Rgb(0xC93640));y+=25;}
    foreach(var value in pair.Value){if(value.stat=="hp"||value.stat=="gold"||value.stat=="attack"||value.stat=="defense"||value.stat=="hp_max"||value.stat=="movement"){
     BattleStatIcons.Add(body,value.stat=="hp_max"?"hp":value.stat,690,y+3,17);if(value.stat=="hp_max")Label(body,"최대 HP",718,y,105,24,12);Label(body,value.text,845,y,180,24,12,true);y+=26;
    }else{var text=Label(body,value.text,690,y,336,40,12,true);NativeUI.Set(text,"singleLine",false);NativeUI.Set(text,"tooltips",value.text);ColorReplayNames(text,value.text,step.named_items);y+=42;}}
   }
   var shownNames=new HashSet<long>(groups.Keys);shownNames.Add(shownPerson);
   foreach(var buff in step.effect_buff_changes??Array.Empty<ReplayBuffChange>()){
    if(shownNames.Add(buff.player_id)){Label(body,buff.label,684,y,345,23,12,true);y+=25;}
    var tile=Component(body,690,y,26,26);NativeUI.Set(tile,"opaque",true);buffTooltipNames[tile.Pointer]=buff.name;Bind(tile,()=>{});
    if(!StatItemImages.Buff(tile,buff.definition_id,0,0,25,25))Label(tile,"?",7,3,18,20,12);
    Label(body,buff.before+" → "+buff.after,735,y,220,26,12,true);y+=30;
   }
   replayStatusNextY=y+5;
  }
  void DrawReplayOccupants(ReplayViewStep step,int node){
   var people=new List<ReplayMapEntity>();foreach(var person in step.entities??Array.Empty<ReplayMapEntity>())if(person.node==node)people.Add(person);
   people.Sort((a,b)=>a.player_id.CompareTo(b.player_id));
   Label(body,"이 발판의 캐릭터 · "+people.Count+"명",684,87,310,27,15,true);
   QuietAction(body,"×",()=>{replayExpandedNode=null;RefreshReplayStep();},1008,85,30,28,20);
   int pages=Math.Max(1,(people.Count+3)/4);replayOccupantPage=Math.Min(replayOccupantPage,pages-1);
   for(int n=0;n<4&&replayOccupantPage*4+n<people.Count;n++){
    var person=people[replayOccupantPage*4+n];float top=126+n*49;
    Round(body,680,top,360,44,person.player_id==replaySelectedEntity?lavender:sectionBackground,5);
    portraits.Add(body,new MatchAppearance{hero_id=person.hero_id,standing_painting_id=person.standing_painting_id},686,top+1,39,42);
    var name=Label(body,person.label,735,top+3,294,23,12,true);NativeUI.Set(name,"tooltips",person.label);
    BattleStatIcons.Add(body,"hp",735,top+25,14);Label(body,person.hp+" / "+person.hp_max,755,top+22,110,21,11);
    BattleStatIcons.Add(body,"gold",876,top+25,14);Label(body,person.gold.ToString(),896,top+22,110,21,11);
    var target=Component(body,680,top,360,44);NativeUI.Set(target,"opaque",true);Bind(target,()=>{replaySelectedEntity=person.player_id;replayInventoryPage=0;replayExpandedNode=null;RefreshReplayStep();});
   }
   if(pages>1){QuietAction(body,"‹",()=>{replayOccupantPage=Math.Max(0,replayOccupantPage-1);RefreshReplayStep();},684,342,30,28,20);Label(body,(replayOccupantPage+1)+" / "+pages,826,346,80,24,12);QuietAction(body,"›",()=>{replayOccupantPage=Math.Min(pages-1,replayOccupantPage+1);RefreshReplayStep();},1008,342,30,28,20);}
  }

  void DrawReplayDetail(ReplayViewStep step){
   using var timing=RuntimeDiagnostics.Measure("replay_detail");
   if(step.chip_detail!=null&&!step.chip_detail.acquisition_only){
    int first=(int)NativeUI.Long(body,"numChildren");DrawChipSelectionDetail(null,step.chip_detail);int last=(int)NativeUI.Long(body,"numChildren");
    for(int i=first;i<last;i++){var child=NativeUI.Call(body,"GetChildAt",i);NativeUI.Set(child,"x",NativeUI.Float(child,"x")-176f);}return;
   }
   if(step.kind=="battle"){
    if(step.battle_detail==null){QuietAction(body,"‹ 리플레이",CloseReplayDetail,453,37,118,32);Label(body,"전투 상세 정보를 확인할 수 없습니다.",200,145,650,40,17);return;}
    int first=(int)NativeUI.Long(body,"numChildren");DrawBattleCards(step.battle_detail);int last=(int)NativeUI.Long(body,"numChildren");
    for(int i=first;i<last;i++){var child=NativeUI.Call(body,"GetChildAt",i);NativeUI.Set(child,"x",NativeUI.Float(child,"x")-176f);}return;
   }
   if(step.mission_detail!=null){DrawReplayMission(step.mission_detail);return;}
   if(step.card_effect!=null){DrawReplayCardEffect(step);return;}
   if(step.shop_detail!=null){
    int first=(int)NativeUI.Long(body,"numChildren");DrawShopVisit(step.shop_detail,0);int last=(int)NativeUI.Long(body,"numChildren");
    for(int i=first;i<last;i++){var child=NativeUI.Call(body,"GetChildAt",i);NativeUI.Set(child,"x",NativeUI.Float(child,"x")-176f);}return;
   }
   QuietAction(body,"‹ 리플레이",CloseReplayDetail,453,37,118,32);
   Label(body,"상세 정보를 확인할 수 없습니다.",200,145,650,40,17);
  }
  void DrawReplayCardEffect(ReplayViewStep step){
   QuietAction(body,"‹ 리플레이",CloseReplayDetail,453,37,118,32);
   Round(body,0,75,336,305,Color.white,8);Round(body,352,75,702,305,Color.white,8);
   Label(body,step.kind=="skill"?"스킬 사용":"효과 카드 사용",16,87,300,27,17,true);
   if(step.kind!="skill")StatItemImages.Card(body,step.card_id,24,125,108,150);
   var effect=step.card_effect;var caster=effect.caster;
   if(caster!=null){portraits.Add(body,new MatchAppearance{hero_id=caster.hero_id,standing_painting_id=caster.standing_painting_id},step.kind=="skill"?70:160,132,step.kind=="skill"?170:95,100);var name=Label(body,caster.label,146,239,174,48,13,true);NativeUI.Set(name,"singleLine",false);}
   var summary=Label(body,step.text,20,299,300,66,14,true);NativeUI.Set(summary,"singleLine",false);NativeUI.Set(summary,"tooltips",step.text);
   ColorReplayNames(summary,step.text,step.named_items);
   DrawCardTargets(effect.targets,replayInternalPage,page=>replayInternalPage=page);
  }
  static string TargetNotes(ReplayCardTarget target){
   var lines=new List<string>(target.notes??Array.Empty<string>());
   foreach(var group in target.hand_results??Array.Empty<ReplayHandResult>())lines.Remove(group.note);
   // Keep actual maximum-HP changes and damage that the HP endpoints cannot explain.
   lines.RemoveAll(line=>line!=null&&line.StartsWith("최대 HP ",StringComparison.Ordinal)&&int.TryParse(line.Substring(6),out _));
   if(target.damage>0&&target.hp_before-target.hp_after!=target.damage)lines.Insert(0,"피해 "+target.damage);
   if(target.healing>0)lines.Insert(0,"회복 "+target.healing);
   if(!string.IsNullOrEmpty(target.event_choice)){
    lines.RemoveAll(line=>line!=null&&line.StartsWith("직후 이벤트",StringComparison.Ordinal));
    return target.event_choice+(lines.Count>0?"\n"+string.Join(" · ",lines):"");
   }
   return string.Join(" · ",lines);
  }
  static float NoteHeight(string notes){
   if(string.IsNullOrEmpty(notes))return 0;
   int rows=1;foreach(char c in notes)if(c=='\n')rows++;
   return rows*22f;
  }
  static float HandHeight(ReplayHandResult group,bool wide){
   int perLine=wide?10:6;
   return ((group.cards.Length+perLine-1)/perLine)*(wide?48:30)+(wide?22:0);
  }
  void DrawTargetHand(ReplayHandResult group,float x,float y,bool wide){
   var color=group.removed?Rgb(0xBD3142):Rgb(0x19714D);
   int perLine=wide?10:6;float size=wide?43:26,stride=wide?48:30;
   TextColor(Label(body,group.title,x+60,y,wide?105:88,size,wide?14:11,true),color);
   for(int i=0;i<group.cards.Length;i++){
    var card=group.cards[i];float left=x+(wide?168:149)+(i%perLine)*stride;
    var tile=Component(body,left,y+(i/perLine)*stride,size,size);NativeUI.Set(tile,"opaque",true);
    Round(tile,0,0,size,size,color,4);
    if(!StatItemImages.Card(tile,card.definition_id,2,2,size-4,size-4))TextColor(Label(tile,"?",4,1,size-5,size-2,12,true),Color.white);
    string text=group.title+" · "+card.name+(card.count>1?" ×"+card.count:"");
    buffTooltipNames[tile.Pointer]=text;itemTooltipColors[tile.Pointer]=CardTypeColor(card.definition_id);Bind(tile,()=>{});
    if(card.count>1){Round(tile,size-15,size-15,15,15,Color.white,4);Label(tile,card.count.ToString(),size-14,size-16,15,16,10,true);}
   }
   if(wide){
    var label=Label(body,group.names,x+60,y+HandHeight(group,true)-24,605,21,12);
    NativeUI.Set(label,"tooltips",group.names);
   }
  }
  void DrawCardTargets(ReplayCardTarget[] values,int targetPage,Action<int> selectPage){
   using var timing=RuntimeDiagnostics.Measure("target_results");
   Label(body,"대상별 적용 결과",370,87,480,27,17,true);
   const int perPage=4;
   var targets=values??Array.Empty<ReplayCardTarget>();int pages=Math.Max(1,(targets.Length+perPage-1)/perPage);targetPage=Math.Max(0,Math.Min(targetPage,pages-1));
   int start=targetPage*perPage,count=Math.Min(perPage,targets.Length-start);
   int columns=count>1?2:1,buffsAcross=columns==2?4:8;
   float width=columns==2?333:674;
   int firstTarget=(int)NativeUI.Long(body,"numChildren");float top=122;
   if(count==0)Label(body,"직접 연결된 수치 변화 기록이 없습니다.",374,146,650,40,16);
   for(int row=0;row<count;row+=columns){
    int end=Math.Min(row+columns,count);bool wide=columns==1;
    float height=count>2?116:78;
    for(int n=row;n<end;n++){
     var t=targets[start+n];
     float needed=t.hp_before.HasValue||t.gold_before.HasValue?45:24;
     needed+=NoteHeight(TargetNotes(t));
     foreach(var group in t.hand_results??Array.Empty<ReplayHandResult>())needed+=HandHeight(group,wide);
     height=Math.Max(height,Math.Max(66,needed)+4+(((t.buff_changes?.Length??0)+buffsAcross-1)/buffsAcross)*24);
    }
    for(int n=row;n<end;n++){
     var target=targets[start+n];float x=366+(n-row)*(width+8);
     var buffs=target.buff_changes??Array.Empty<ReplayBuffChange>();
     Round(body,x,top,width,height,sectionBackground,6);
     portraits.Add(body,new MatchAppearance{hero_id=target.hero_id,standing_painting_id=target.standing_painting_id},x+5,top+3,50,60);
     bool outcome=target.defeated||!string.IsNullOrEmpty(target.result_label);
     var name=Label(body,target.label,x+60,top+1,width-(outcome?131:68),22,13,true);NativeUI.Set(name,"tooltips",target.label);
     if(outcome)TextColor(Label(body,target.result_label??"기절",x+width-67,top+1,64,22,13,true),Rgb(0xC93640));
     float left=x+60;
     if(target.hp_before.HasValue){BattleStatIcons.Add(body,"hp",left,top+26,17);Label(body,target.hp_before+" → "+target.hp_after,left+21,top+23,112,22,13);left+=134;}
     if(target.gold_before.HasValue){BattleStatIcons.Add(body,"gold",left,top+26,17);Label(body,target.gold_before+" → "+target.gold_after,left+21,top+23,112,22,13);}
     string notes=TargetNotes(target);
     float noteY=target.hp_before.HasValue||target.gold_before.HasValue?45:24;
     var hands=target.hand_results??Array.Empty<ReplayHandResult>();
     if(notes.Length>0){
      float space=hands.Length>0?NoteHeight(notes):height-noteY-4-((buffs.Length+buffsAcross-1)/buffsAcross)*24;
      var detail=Label(body,notes,x+60,top+noteY,width-68,space,12);NativeUI.Set(detail,"singleLine",hands.Length>0&&notes.IndexOf('\n')<0);NativeUI.Set(detail,"tooltips",notes);
      noteY+=space;
     }
     foreach(var group in hands){DrawTargetHand(group,x,top+noteY,wide);noteY+=HandHeight(group,wide);}
     float buffTop=top+height-2-((buffs.Length+buffsAcross-1)/buffsAcross)*24;
     for(int b=0;b<buffs.Length;b++){
      var buff=buffs[b];float bx=x+6+(b%buffsAcross)*80,by=buffTop+(b/buffsAcross)*24;
      var tile=Component(body,bx,by,22,22);NativeUI.Set(tile,"opaque",true);buffTooltipNames[tile.Pointer]=buff.name;Bind(tile,()=>{});
      if(!StatItemImages.Buff(tile,buff.definition_id,0,0,22,22))Label(tile,"?",4,1,18,20,12);
      Label(body,buff.before+" → "+buff.after,bx+23,by,56,22,11,true);
     }
    }
    top+=height+6;
   }
   WrapReplayStatus(firstTarget,top-6,360f,122f,684f,250f);
   if(pages>1){QuietAction(body,"‹",()=>{selectPage(Math.Max(0,targetPage-1));replayStatusScroll=0;Render();},920,87,28,28,20);Label(body,(targetPage+1)+" / "+pages,952,90,50,24,12);QuietAction(body,"›",()=>{selectPage(Math.Min(pages-1,targetPage+1));replayStatusScroll=0;Render();},1008,87,28,28,20);}
   NativeUI.Set(footer,"text","");
  }
  void DrawReplayMission(ReplayMissionDetail mission){
   QuietAction(body,"‹ 리플레이",CloseReplayDetail,453,37,118,32);
   Round(body,0,75,1054,305,Color.white,8);
   TextColor(Label(body,mission.status,20,89,1008,28,18,true),mission.state==2?Rgb(0x236B45):mission.state==3?Rgb(0xC93640):accent);
   var title=Label(body,mission.title,20,125,1008,65,20,true);NativeUI.Set(title,"singleLine",false);NativeUI.Set(title,"tooltips",mission.title);
   var lines=mission.lines??Array.Empty<string>();int pages=Math.Max(1,(lines.Length+4)/5);replayInternalPage=Math.Max(0,Math.Min(replayInternalPage,pages-1));
   for(int n=0;n<5&&replayInternalPage*5+n<lines.Length;n++){var label=Label(body,lines[replayInternalPage*5+n],24,198+n*32,992,30,15);NativeUI.Set(label,"tooltips",lines[replayInternalPage*5+n]);}
   if(pages>1){QuietAction(body,"‹",()=>{replayInternalPage=Math.Max(0,replayInternalPage-1);Render();},920,88,28,28,20);Label(body,(replayInternalPage+1)+" / "+pages,952,91,50,24,12);QuietAction(body,"›",()=>{replayInternalPage=Math.Min(pages-1,replayInternalPage+1);Render();},1008,88,28,28,20);}
   NativeUI.Set(footer,"text","");
  }
  void DrawProfile(OverallProfile profile){
   using var timing=RuntimeDiagnostics.Measure("summary");
   NativeUI.Set(footer,"text","");
   if(profile==null){Label(body,"프로필 통계를 불러올 수 없습니다.",16,30,1000,35,20);return;}
   var favorites=profile.favorites??Array.Empty<ProfileCharacter>();
   Round(body,0,0,1054,384,Color.white,16);
   Round(body,8,8,270,368,sectionBackground,12);
   Round(body,25,23,236,220,lavender,10);
   if(favorites.Length>0)portraits.Add(body,new MatchAppearance{hero_id=favorites[0].hero_id,standing_painting_id=favorites[0].standing_painting_id},30,29,226,208);
   else Label(body,"캐릭터 기록 없음",44,112,196,28,17);
   var name=Label(body,string.IsNullOrWhiteSpace(profile.nickname)?"내 프로필":profile.nickname,26,251,234,42,29,true);
   NativeUI.Set(name,"tooltips",profile.nickname??"");
   if(favorites.Length>0){
    Label(body,"가장 많이 플레이한 캐릭터",26,303,234,25,14);
    var favorite=Label(body,favorites[0].hero_name,26,329,234,27,18,true);
    NativeUI.Set(favorite,"tooltips",favorites[0].hero_name);
   }
   string[] labels={"총 경기 수","승률"};
   string[] values={profile.matches.ToString(),profile.win_rates!=null&&profile.win_rates.Length>0?profile.win_rates[0]:"-"};
   for(int i=0;i<labels.Length;i++){
    float x=i==0?300:448,width=i==0?130:180;
    Label(body,labels[i],x,22,width,25,16);
    var value=Label(body,values[i],x,51,width,37,i==1?23:32,true);
    TextColor(value,accent);
    if(i==1&&profile.win_rates!=null&&profile.win_rates.Length>1)Label(body,profile.win_rates[1],x,89,width,25,19,true);
   }
   Label(body,"평균 클리어",636,22,150,25,16);
   string clear=profile.records!=null&&profile.records.Length>0?profile.records[0][1]:"-";
   var clearValue=Label(body,clear,636,51,150,37,29,true);
   TextColor(clearValue,accent);
   NativeUI.Set(clearValue,"tooltips","PvE 승리 경기의 최종 턴 기준");
   DrawProfilePicks(profile.pick_counts);
   Round(body,300,129,730,1,line,0);
   DrawProfileRanking("자주 플레이한 맵",300,profile.favorite_maps,profile.matches);
   var characters=Array.ConvertAll(favorites,item=>new ProfileActivity{name=item.hero_name,matches=item.matches});
   DrawProfileRanking("자주 쓰는 캐릭터",448,characters,profile.matches);
   var encounters=Array.ConvertAll(profile.encounters??Array.Empty<EncounterCharacter>(),item=>new ProfileActivity{name=item.name,matches=item.count});
   DrawProfileRanking("자주 만난 캐릭터",596,encounters,profile.matches);
   DrawProfileChoices(CurrentCards());
   if(profile.records!=null){
    Round(body,294,310,744,62,sectionBackground,8);
    for(int i=1;i<profile.records.Length&&i<5;i++){
     float x=304+(i-1)*183;
     bool linked=profile.record_positions!=null&&i<profile.record_positions.Length&&profile.record_positions[i]>=0;
     Label(body,profile.records[i][0]+(linked?"  ›":""),x,315,176,21,14);
     var record=Label(body,profile.records[i][1],x,337,176,28,21,true);
     TextColor(record,accent);
     if(linked){
      int position=profile.record_positions[i];
      var target=Component(body,x,313,176,56);
      NativeUI.Set(target,"opaque",true);
      NativeUI.Set(target,"tooltips","기록 경기 보기");
      Bind(target,()=>OpenRecordMatch(position));
      NativeUI.Set(record,"tooltips","클릭하여 기록 경기 보기");
     }
     if(i<2)NativeUI.Set(record,"tooltips","PvE 승리 경기의 최종 턴 기준");
    }
   }
  }
  IObject SecondaryLabel(IObject parent,string text,float x,float y,float width,float height){
   var label=Label(parent,text,x,y,width,height,13);
   ApplyMetricFont(label,true);
   TextColor(label,Rgb(0x514B59));
   return label;
  }
  void DrawProfileRanking(string title,float x,ProfileActivity[] items,int total){
   const float width=138;
   Label(body,title,x,146,width,28,15,true);
   if(items==null||items.Length==0){
    Label(body,"현재 필터에 기록이 없습니다.",x,192,width,28,15);
    return;
   }
   for(int i=0;i<items.Length&&i<3;i++){
    var item=items[i];
    float y=176+i*43;
    var label=Label(body,item.name,x,y,width,24,15,true);
    NativeUI.Set(label,"tooltips",item.name);
    float share=total>0?(float)item.matches/total:0;
    SecondaryLabel(body,item.matches+"경기 · "+share.ToString("P0"),x,y+23,width,20);
    Round(body,x,y+40,width,3,sectionBackground,2);
    if(share>0)Round(body,x,y+40,width*share,3,accent,2);
   }
  }
  Color CardTypeColor(int id){
   switch(RuntimeGameCatalog.CardType(id)){
    case 1:return Rgb(0xC93640); // Attack
    case 2:return Rgb(0x2467B7); // Defend
    case 3:return Rgb(0x659C23); // Effect: readable light green on white
    case 4:return Rgb(0xBC641E); // Counter
    case 5:return Rgb(0x147F86); // Event
    case 6:return Rgb(0xA37B12); // Luck
    case 7:return Rgb(0x6A6275); // Jinx
    case 8:return Rgb(0x8145B5); // Curse
    default:return ink;
   }
  }
  void DrawProfileChoices(CardPanel data){
   const float width=138;
   Label(body,"자주 쓰는 카드",744,146,width,28,15,true);
   Label(body,"자주 고르는 칩",892,146,width,28,15,true);
   for(int column=0;column<2;column++){
    float x=744+column*148;
    int length=column==0?(data?.effect_used?.Length??0):(data?.chips?.items?.Length??0);
    if(length==0){Label(body,"기록 없음",x,192,width,28,15);continue;}
    for(int i=0;i<length&&i<3;i++){
     float y=176+i*43;
     string name=column==0?data.effect_used[i].name:data.chips.items[i].name;
     int count=column==0?data.effect_used[i].count:data.chips.items[i].count;
     int total=column==0?data.analyzed:data.chips.analyzed;
     var label=Label(body,name,x,y,width,24,15,true);
     NativeUI.Set(label,"tooltips",name);
     if(column==1)TextColor(label,ChipRarityColor(data.chips.items[i].rarity));else TextColor(label,CardTypeColor(data.effect_used[i].card_id));
     SecondaryLabel(body,column==0?count+"회 · 경기당 "+(total>0?((float)count/total).ToString("0.##"):"-")+"회":count+"회",x,y+23,width,20);
    }
   }
  }
  void DrawProfilePicks(int[] counts){
   const float x=806;
   Label(body,"즐겨하는 픽",x,22,224,25,16,true);
   int total=0,highest=0;
   if(counts!=null)foreach(int count in counts){total+=count;highest=Math.Max(highest,count);}
   if(total==0){Label(body,"순번 기록 없음",x,51,224,26,15);return;}
   for(int i=0;i<counts.Length&&i<4;i++){
    int count=counts[i];
    float left=x+(i%2)*112,top=47+(i/2)*40;
    var label=Label(body,(i+1)+"픽 · "+count+"경기",left,top,108,20,14,count==highest);
    var percentage=SecondaryLabel(body,((float)count/total).ToString("P0"),left,top+21,108,17);
    if(count==highest)TextColor(percentage,accent);
    if(count==highest)TextColor(label,accent);
   }
  }
  void DrawGroupBasic(CardPanel data){
   if(data==null){Label(body,"통계를 불러오는 중입니다…",16,30,1000,35,20);return;}
   DrawAggregateRows((data.title??"통계").Replace(" 카드 순위",""),data.basic_rows);
  }
  void DrawAggregateRows(string title,string[][] rows){
   Label(body,title,16,6,1000,30,21,true);
   Label(body,"지표",24,53,440,28,16);Label(body,"합계 / 최고 기록",480,53,270,28,16);Label(body,"경기당 평균",800,53,230,28,16);
   for(int i=0;rows!=null&&i<rows.Length&&i<8;i++){float y=94+i*43;Round(body,0,y,1054,38,i%2==0?Color.white:sectionBackground,8);Label(body,rows[i][0],24,y+6,440,27,17);Label(body,rows[i][1],480,y+6,300,27,17);Label(body,rows[i][2],800,y+6,230,27,17);}
   NativeUI.Set(footer,"text","");
  }
  void DrawParticipantCards(CardPanel data){
   using var timing=RuntimeDiagnostics.Measure("card_list");
   if(data==null){Label(body,"선택한 참가자의 카드 기록을 준비하고 있습니다.",360,80,680,35,18);return;}
   int pages=CardPages(data);cardPage=Math.Min(cardPage,pages-1);
   string[] titles={"배틀 카드 사용","그 외 카드 사용","구매"};CardTopItem[][] lists={data.battle_used,data.effect_used,data.bought};
   for(int col=0;col<3;col++){float x=352+238*col;Round(body,x,44,226,342,Color.white,10);Label(body,titles[col],x+10,55,206,28,14);
    Round(body,x+10,86,206,1,line,0);
    var list=lists[col];int start=cardPage*CardsPerPage;
    if(list==null||start>=list.Length){Label(body,"이 페이지에 기록 없음",x+10,115,206,26,13);continue;}
    for(int i=0;i<CardsPerPage&&start+i<list.Length;i++){
     var item=list[start+i];float y=90+i*48;
     bool image=StatItemImages.Card(body,item.card_id,x+10,y+5,28,38);
     var title=Label(body,item.name,x+(image?48:13),y+11,image?113:148,27,15);
     ApplyMetricFont(title,true);NativeUI.Set(title,"tooltips",item.name);TextColor(title,CardTypeColor(item.card_id));
     var count=Label(body,item.count+"회",x+165,y+10,48,28,18,true);
     var format=NativeUI.Get(count,"textFormat");NativeUI.Set(format,"align",2);NativeUI.Set(count,"textFormat",format);
     if(i+1<CardsPerPage&&start+i+1<list.Length)Round(body,x+10,y+47,206,1,line,0);
    }
   }
   NativeUI.Set(footer,"text",(cardPage+1)+" / "+pages+" 페이지 · 선택한 참가자의 해당 경기 카드");
  }
  void DrawParticipantChips(ChipPanel data){
   using var timing=RuntimeDiagnostics.Measure("chip_list");
   if(data==null){Label(body,"선택한 참가자의 칩 기록을 준비하고 있습니다.",360,80,680,35,18);return;}
   int n=data.items?.Length??0,pages=Math.Max(1,(n+5)/6);chipPage=Math.Min(chipPage,pages-1);
   Label(body,"칩 획득 "+data.selections+"건",360,39,680,24,14);
   if(n==0)Label(body,"확인된 칩 획득 기록이 없습니다.",360,110,680,35,19);
   for(int i=0;i<6&&chipPage*6+i<n;i++){int rank=chipPage*6+i;var item=data.items[rank];float y=70+i*48;
    var row=Component(body,352,y,702,43);NativeUI.Set(row,"opaque",true);Round(row,0,0,702,43,line,8);Round(row,1,1,700,41,Color.white,7);Round(row,10,7,32,29,sectionBackground,6);
    bool reward=!string.IsNullOrEmpty(item.acquisition_label);Label(row,(rank+1).ToString(),16,12,28,23,14);
    bool image=StatItemImages.Chip(row,item.chip_id,54,6,30,30);
    float nameLeft=image?94:54,nameWidth=image?440:480;
    var title=Label(row,item.name,nameLeft,reward?2:9,nameWidth,reward?23:27,16);
    TextColor(title,ChipRarityColor(item.rarity));NativeUI.Set(title,"tooltips",item.name);
    var turn=Label(row,string.IsNullOrEmpty(item.turn_label)?"턴 미확인":item.turn_label,548,11,116,25,16);
    var turnFormat=NativeUI.Get(turn,"textFormat");NativeUI.Set(turnFormat,"align",2);NativeUI.Set(turn,"textFormat",turnFormat);
    if(!item.acquisition_only)TextColor(Label(row,"›",678,9,16,25,19),Rgb(0xB2AAB9));
    if(reward)Label(row,item.acquisition_label,nameLeft,25,nameWidth,17,12);
    if(!item.acquisition_only){int selection=ChipSelectionKey(item);Bind(row,()=>OpenChipSelection(selection));}
   }
   NativeUI.Set(footer,"text",(chipPage+1)+" / "+pages+" 페이지 · 선택한 참가자의 해당 경기 칩");
  }
  static int ChipSelectionKey(ChipItem item)=>item.selection_id>0?item.selection_id:-item.chip_id;
  void OpenChipSelection(int selection){chipSelectionId=selection;chipDetailPage=0;Render();}
  void DrawChipSelectionDetail(ChipPanel data,ChipItem replayItem=null){
   using var timing=RuntimeDiagnostics.Measure("chip_choice");
   QuietAction(body,replayItem!=null?"‹ 리플레이":chipView?"‹ 칩 목록":"‹ 선택 목록",()=>{if(replayItem!=null){CloseReplayDetail();return;}chipSelectionId=0;chipDetailPage=0;Render();},352,37,92,32);
   ChipItem item=replayItem;if(item==null&&data?.items!=null)foreach(var candidate in data.items)if(ChipSelectionKey(candidate)==chipSelectionId){item=candidate;break;}
   if(item==null){Label(body,"칩 선택 기록을 불러오는 중입니다…",460,42,580,28,17);return;}
   if(item.acquisition_only){chipSelectionId=0;chipDetailPage=0;Render();return;}
   var heading=Label(body,(item.turn_label??"턴 미확인")+" · "+item.name,458,40,390,28,17);NativeUI.Set(heading,"tooltips",item.name);TextColor(heading,ChipRarityColor(item.rarity));
   var rows=item.detail_rows??new[]{new[]{"최초 후보","확인 불가 · 후보 기록 재분석이 필요합니다."},new[]{"최종 선택",item.name}};
   int pages=Math.Max(1,(rows.Length+3)/4);chipDetailPage=Math.Min(chipDetailPage,pages-1);
   DetailPager(chipDetailPage,pages,
    ()=>{chipDetailPage--;Render();},
    ()=>{chipDetailPage++;Render();});
   for(int i=0;i<4&&chipDetailPage*4+i<rows.Length;i++){
    var row=rows[chipDetailPage*4+i];float y=82+i*58;Round(body,352,y,702,54,i%2==0?Color.white:sectionBackground,7);Label(body,row[0],362,y+15,104,26,16);
    int rowIndex=chipDetailPage*4+i;var options=item.detail_options!=null&&rowIndex<item.detail_options.Length?item.detail_options[rowIndex]:null;
    if(options!=null&&options.Length>0){
     float columnWidth=565f/options.Length;
     for(int j=0;j<options.Length;j++){var option=options[j];var text=Label(body,option.name,475+j*columnWidth,y+3,columnWidth-10,48,16);NativeUI.Set(text,"singleLine",false);NativeUI.Set(text,"tooltips",option.name);TextColor(text,ChipRarityColor(option.rarity));if(j+1<options.Length)Label(body,"/",475+(j+1)*columnWidth-9,y+16,9,22,13);}
    }else{var text=Label(body,row[1],475,y+3,565,48,16);NativeUI.Set(text,"singleLine",false);NativeUI.Set(text,"tooltips",row[1]);if(row[0]=="최종 선택")TextColor(text,ChipRarityColor(item.rarity));}
   }
   NativeUI.Set(footer,"text","");
  }
  public void ShowMatchResult(){SetContent(5);}
  int ContentIndex=>tab==3&&selected>=0&&resultView?5:replayView?4:diceView?3:chipView?2:cardView?1:0;
  void SetContent(int index){replayBoundaryDirection=0;metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;CloseDropdown();if(tab==3&&selected<0&&index!=0)return;resultView=index==5;bool wasReplay=replayView;replayPlaying=false;replayDetail=false;replaySelectedEntity=0;replayInventoryPage=0;replayView=index==4;cardView=index==1;chipView=index==2;diceView=index==3;chipPage=cardPage=0;if(replayView){replayExpandedNode=null;replayNeedsStart=true;replayPreferredTurnPlayer=replayTurnPlayer=0;replayStepIndex=0;replayRound=-1;RequestReplayView();}else if(wasReplay&&tab==3&&selected>=0)Request(true);Render();}
  public void ShowReplay(){RuntimeDiagnostics.ActionName("replay_enter");SetContent(4);}
  public void ShowDice(){SetContent(3);}
  public void ShowBasic(){SetContent(0);}
  void LayoutContentTabs(){
   bool match=tab==3&&selected>=0,history=tab==3&&!match;
   NativeUI.Set(contentTabGroup,"visible",!match&&!history&&(tab!=0||ContentIndex!=0));
   NativeUI.Set(matchTabGroup,"visible",match);
   for(int i=0;i<4;i++){var b=contentTabs[i];NativeUI.Set(b,"visible",!match&&!history&&(tab!=0||ContentIndex!=0));SetButtonText(b,i==0?(tab==0?"프로필":"기본 통계"):i==1?"카드":i==2?"칩":"주사위");SetButtonSelected(b,i==ContentIndex);}
   for(int i=0;i<matchContentTabs.Length;i++){NativeUI.Set(matchContentTabs[i],"visible",match);SetButtonSelected(matchContentTabs[i],i==ContentIndex);}
   SetButtonText(matchBack,recordMatch?"‹ 요약으로":"‹ 경기목록으로");
   NativeUI.Set(matchBack,"visible",match);bool grouped=cardKey!=null;NativeUI.Set(contextBack,"visible",!match&&grouped);
  }
  void DrawKillerSummary(KillerPanel data){
   if(data?.items==null||data.items.Length==0)return;
   Round(body,0,267,1054,1,line,0);Label(body,"나를 많이 쓰러뜨린 적",12,274,400,25,17);
   var filter=Label(body,(data.filter_label??"")+" · 분석 "+data.analyzed+" / "+data.total+"경기",440,276,602,23,12);NativeUI.Set(filter,"tooltips",data.filter_label??"");
   for(int i=0;i<data.items.Length&&i<3;i++){var item=data.items[i];float x=i*356;
    Round(body,x,306,342,78,RankOutline(i),10);Round(body,x+2,308,338,74,Color.white,8);
    portraits.Add(body,new MatchAppearance{hero_id=item.hero_id},x+7,310,72,70);
    var name=Label(body,(i+1)+". "+item.hero_name,x+90,315,240,25,15);NativeUI.Set(name,"tooltips",item.hero_name);
    Label(body,item.count+"회",x+90,347,240,25,17);
   }
  }
  public void ShowCards(){SetContent(1);}
  public void BackFromCards(){SetContent(0);}
  CardPanel CurrentCards(){if(selected>=0&&tab==3&&snapshot.details!=null&&selected<snapshot.details.Length)return SelectedParticipant(snapshot.details[selected]) is MatchAppearance participant?participant.cards:snapshot.details[selected].cards;if(cardKey!=null&&snapshot.row_cards!=null)foreach(var group in snapshot.row_cards)if(group.key==cardKey)return group;return snapshot.card_overview;}
  int CardPages(CardPanel data){int n=Math.Max(data?.battle_used?.Length??0,Math.Max(data?.effect_used?.Length??0,data?.bought?.Length??0));return Math.Max(1,(n+CardsPerPage-1)/CardsPerPage);}
  public void PreviousCards(){if(cardPage>0){cardPage--;Render();}}
  public void NextCards(){if(cardPage+1<CardPages(CurrentCards())){cardPage++;Render();}}
  void DrawCards(CardPanel data){
   if(data==null){Label(body,"카드 통계를 준비하고 있습니다.",14,30,1000,35,23);return;}
   int pages=CardPages(data);cardPage=Math.Min(cardPage,pages-1);
   Label(body,data.title??"카드 순위",12,0,1020,32,21);
   Label(body,"카드 분석 "+data.analyzed+" / "+data.total+"경기",12,34,1025,25,14);
   CardColumn("배틀 카드 사용",data.battle_used,0,0,data);CardColumn("그 외 카드 사용",data.effect_used,356,1,data);CardColumn("구매",data.bought,712,2,data);
   NativeUI.Set(footer,"text",(cardPage+1)+" / "+pages+" 페이지"+(data.unresolved_use+data.unresolved_purchase>0?" · 분석 미완료: 사용 "+data.unresolved_use+"회 / 구매 "+data.unresolved_purchase+"회":""));
  }
  void CardColumn(string title,CardTopItem[] list,float x,int kind,CardPanel data){
   Round(body,x,66,342,320,kind==2?sectionBackground:lavender,12);Label(body,title,x+14,72,314,22,17);
   int start=cardPage*CardsPerPage;
   if(list==null||start>=list.Length){string empty=data.analyzed==0?"분석된 원본이 없습니다":start>0?"이 페이지에 기록 없음":"확인된 기록이 없습니다";Label(body,empty,x+14,133,314,28,16);return;}
   for(int i=0;i<CardsPerPage&&start+i<list.Length;i++){
    var item=list[start+i];float y=98+i*58;
    Round(body,x+8,y,326,48,Color.white,8);
    bool image=StatItemImages.Card(body,item.card_id,x+14,y+4,28,40);
    float left=image?52:17,width=image?272:308;
    var name=Label(body,item.name,x+left,y+4,width,22,16);
    ApplyMetricFont(name,true);NativeUI.Set(name,"tooltips",item.name);TextColor(name,CardTypeColor(item.card_id));
    Label(body,item.count+"회 · 경기당 "+item.average+"회",x+left,y+28,width,18,13);
   }
  }
  static Color Rgb(int rgb){return new Color(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,1);}
  static Color RankOutline(int rank){return Rgb(rank==0?0xBA862B:rank==1?0x8B739E:0xAC7957);}
  static Color RankBadge(int rank){return Rgb(rank==0?0xF6D478:rank==1?0xE5DAED:0xEDC7AA);}
  Color ChipRarityColor(int rarity){switch(rarity){case 1:return Rgb(0x1758A6);case 2:return Rgb(0x7040B8);case 3:return Rgb(0x927019);default:return ink;}}
  public void ShowChips(){SetContent(2);}
  public void BackFromChips(){SetContent(0);}
  public void PreviousChips(){if(chipPage>0){chipPage--;Render();}}
  public void NextChips(){var data=CurrentCards()?.chips;if(data?.items!=null&&(chipPage+1)*(selected>=0?6:10)<data.items.Length){chipPage++;Render();}}
  void DrawChips(ChipPanel data){

   if(data==null){Label(body,"칩 선택 기록을 준비하고 있습니다.",12,70,1000,35,21);return;}
   Label(body,data.title??"선택한 칩",12,0,650,32,21);
   Label(body,"분석 "+data.analyzed+" / "+data.total+"경기 · 선택 확정 "+data.selections+"회",12,38,1020,25,15);
   int n=data.items?.Length??0,pages=Math.Max(1,(n+9)/10);chipPage=Math.Min(chipPage,pages-1);
   if(n==0)Label(body,data.analyzed==0?"분석된 리플레이가 없습니다.":"확인된 칩 선택 기록이 없습니다.",16,130,1000,36,22);
   for(int i=0;i<10&&chipPage*10+i<n;i++){int rank=chipPage*10+i;var item=data.items[rank];float x=(i%2)*534,y=77+(i/2)*55;
    Round(body,x,y,520,49,rank<3?RankOutline(rank):line,9);Round(body,x+2,y+2,516,45,Color.white,7);Round(body,x+10,y+9,32,30,rank<3?RankBadge(rank):paper,6);Label(body,(rank+1).ToString(),x+16,y+14,28,23,15);bool image=StatItemImages.Chip(body,item.chip_id,x+54,y+7,34,34);
    float nameLeft=image?98:54,nameWidth=image?410:454;
    var chipName=Label(body,item.name,x+nameLeft,y+3,nameWidth,24,16);
    NativeUI.Set(chipName,"tooltips",item.name);TextColor(chipName,ChipRarityColor(item.rarity));
    Label(body,item.count+"회 선택",x+nameLeft,y+27,nameWidth,20,13);
   }

   NativeUI.Set(footer,"text",(chipPage+1)+" / "+pages+" 페이지");
  }
  void DrawDice(DicePanel data,bool match){
   using var timing=RuntimeDiagnostics.Measure("dice");
   float left=match?352:0,width=match?226:342,stride=match?238:356;
   if(data==null){Label(body,"전투 주사위 기록을 분석하고 있습니다.",left+12,80,match?680:1020,35,19);return;}
   if(!match)Label(body,(CurrentCards()?.title??"전투 주사위").Replace("카드 순위","전투 주사위"),12,0,1020,32,21);
   Label(body,"분석 "+data.analyzed+" / "+data.total+"경기 · 주사위 결과 눈 (최종 전투 수치와 별도)",left+10,match?39:36,match?680:1020,25,14);
   DiceRole[] roles={data.attack,data.defense,data.dodge};string[] titles={"공격 주사위","방어 주사위","회피 주사위"};Color[] colors={pink,accent,Rgb(0x1758A6)};
   for(int col=0;col<3;col++){float x=left+col*stride;Round(body,x,70,width,300,line,11);Round(body,x+2,72,width-4,296,Color.white,9);Label(body,titles[col],x+12,80,width-24,28,17);
    var role=roles[col];int count=role?.count??0;Label(body,count+"회 · 평균 "+(role?.average??"-")+"눈",x+12,115,width-24,26,15);
    for(int i=0;i<6;i++){int n=role?.faces!=null&&i<role.faces.Length?role.faces[i]:0;float y=158+i*31;Label(body,(i+1)+"눈",x+12,y,width-24,22,14);float barWidth=width-146;Round(body,x+50,y+5,barWidth,12,paper,5);if(n>0&&count>0)Round(body,x+50,y+5,Math.Max(2,barWidth*n/count),12,colors[col],5);Label(body,n+"회"+(count>0?" · "+(100f*n/count).ToString("0")+"%":""),x+width-87,y,80,23,12);}
   }
   NativeUI.Set(footer,"text","");
  }
  string ChoiceLabel(Choice[] choices,int id,string fallback){if(choices!=null)foreach(var c in choices)if(c.id==id)return c.label;return fallback;}
  bool DifficultyEnabled{get{if(modeChoices!=null)foreach(var choice in modeChoices)if(choice.id==mode)return !choice.is_pvp;return true;}}
  void UpdateFilterLabels(){
   if(modeButton!=null){
    SetButtonText(modeButton,ChoiceLabel(modeChoices,mode,"전체 모드"));
    SetButtonSelected(modeButton,mode!=-1);
   }
   if(mapButton!=null){
    SetButtonText(mapButton,ChoiceLabel(mapChoices,map,"전체 맵"));
    SetButtonSelected(mapButton,map!=-1);
   }
   if(heroButton!=null){
    SetButtonText(heroButton,ChoiceLabel(heroChoices,hero,"전체 캐릭터"));
    SetButtonSelected(heroButton,hero!=-1);
   }
   if(difficultyButton!=null){
    bool enabled=DifficultyEnabled;
    SetButtonSelected(difficultyButton,enabled&&difficulty!=-1);
    SetButtonText(difficultyButton,enabled?ChoiceLabel(difficultyChoices,difficulty,"전체 난이도"):"난이도 해당 없음");
    NativeUI.Set(difficultyButton,"grayed",!enabled);
    NativeUI.Set(difficultyButton,"touchable",enabled);
   }
  }
  bool Within(IObject child,IObject ancestor){if(child==null||ancestor==null)return false;for(int i=0;child!=null&&i<24;i++,child=NativeUI.Get(child,"parent"))if(NativeUI.Same(child,ancestor))return true;return false;}
  void CloseDropdown(){if(dropdown!=null){try{NativeUI.Call(dropdown,"Dispose");}catch{}dropdown=null;PruneClicks();}dropdownKind=0;dropdownModel=null;}
  void ToggleDropdown(int kind){if(kind==4&&!DifficultyEnabled)return;if(dropdown!=null&&dropdownKind==kind){CloseDropdown();return;}CloseDropdown();var choices=kind==5?Array.ConvertAll(replayData?.rounds??Array.Empty<int>(),r=>new Choice{id=r,label=r+"턴"}):kind==1?modeChoices:kind==2?mapChoices:kind==3?heroChoices:difficultyChoices;if(choices==null||choices.Length==0)return;dropdownKind=kind;dropdownModel=new DropdownModel(choices,kind==5?replayRound:kind==1?mode:kind==2?map:kind==3?hero:difficulty);DrawDropdown();}
  IObject ActionButton(IObject parent,string text,Action action,float x,float y,float w,float h){var b=NewButton(parent,text,null,x,y,w,h);Bind(b,action);return b;}
  IObject DropdownItem(string title,Action action,float x,float y,float width,float height){
   var item=Component(dropdown,x,y,width,height);
   NativeUI.Set(item,"opaque",true);
   var background=Round(item,0,0,width,height,Color.white,2);
   var text=Label(item,title,10,3,width>80?width-39:width-20,height-6,15);
   NativeUI.Set(text,"tooltips",title);
   var check=Label(item,"✓",width-26,3,21,height-6,15);
   TextColor(check,accent);
   paints[item.Pointer]=new ButtonPaint{Background=background,Text=text,Check=check,Dropdown=true};
   Paint(item.Pointer,false);Bind(item,action);
   return item;
  }
  void DrawDropdown(){
   using var timing=RuntimeDiagnostics.Measure("dropdown");
   if(dropdownModel==null)return;
   if(dropdown!=null){NativeUI.Call(dropdown,"Dispose");dropdown=null;PruneClicks();}
   var anchor=dropdownKind==5?replayTurnButton:dropdownKind==1?modeButton:dropdownKind==2?mapButton:dropdownKind==3?heroButton:difficultyButton;float w=NativeUI.Float(anchor,"width");int count=dropdownModel.VisibleCount;float h=12+count*40+(dropdownModel.Count>DropdownModel.Limit?42:0);
   float anchorX=NativeUI.Float(anchor,"x"),anchorY=NativeUI.Float(anchor,"y");if(dropdownKind==5){anchorX+=NativeUI.Float(body,"x");anchorY+=NativeUI.Float(body,"y");}
   dropdown=Component(pane,anchorX,anchorY+NativeUI.Float(anchor,"height")+4,w,h);NativeUI.Set(dropdown,"name","astral_filter_dropdown");NativeUI.Set(dropdown,"sortingOrder",100);NativeUI.Set(dropdown,"opaque",true);Round(dropdown,0,0,w,h,line,4);Round(dropdown,1,1,w-2,h-2,Color.white,3);
   for(int row=0;row<count;row++){
    int index=dropdownModel.Offset+row;var option=dropdownModel.At(index);bool chosen=option.id==dropdownModel.SelectedId;
    var b=DropdownItem(option.label,()=>SelectDropdown(index),5,6+row*40,w-10,37);SetButtonSelected(b,chosen);
   }
   if(dropdownModel.Count>DropdownModel.Limit){
    float y=8+count*40;
    Round(dropdown,6,y-3,w-12,1,line,0);
    DropdownItem("▲",()=>ScrollDropdown(-1),5,y,52,32);
    DropdownItem("▼",()=>ScrollDropdown(1),w-57,y,52,32);
   }
  }
  void SelectDropdown(int index){var option=dropdownModel?.At(index);if(option==null)return;if(dropdownKind==5){SelectReplayRound(option.id);return;}if(dropdownKind==1){mode=option.id;if(option.is_pvp)difficulty=-1;}else if(dropdownKind==2)map=option.id;else if(dropdownKind==3)hero=option.id;else if(dropdownKind==4)difficulty=option.id;page=0;if(!ApplyCachedProfileFilter()&&!ApplyCachedHistoryFilter())Change(true);}
  bool ApplyCachedProfileFilter(){
   if(tab!=0||snapshot?.profile_inputs==null)return false;
   var rows=ProfileCache.Filter(snapshot.profile_inputs,mode,map,hero,difficulty);
   snapshot.profile=ProfileCache.Build(rows);snapshot.card_overview=ProfileCache.Cards(rows);
   snapshot.mode=mode;snapshot.map=map;snapshot.hero=hero;snapshot.difficulty=difficulty;snapshot.page=0;
   snapshot.difficulty_enabled=DifficultyEnabled;snapshot.summary=new[]{rows.Length+" 경기"};
   snapshot.pve_summary=ProfileCache.FamilySummary(rows,"pve","PvE");snapshot.pvp_summary=ProfileCache.FamilySummary(rows,"pvp","PvP");
   CloseDropdown();selected=-1;cardKey=null;replayView=replayPlaying=false;cardView=chipView=diceView=false;awaitingSnapshot=false;snapshotPresentation=null;Render();return true;
  }
  static bool MatchesHistoryFilter(HistoryEntry entry,int mode,int map,int hero,int difficulty){
   return (mode==-1||entry.mode==mode)&&(map==-1||entry.map==map)&&(hero==-1||entry.hero==hero)&&
    (difficulty==-1||(entry.family=="pve"&&(entry.difficulty??-2)==difficulty));
  }
  static string HistoryFamilySummary(HistoryEntry[] entries,string family,string label){
   int count=0,wins=0,losses=0;
   foreach(var entry in entries)if(entry.family==family){count++;if(entry.outcome=="win")wins++;else if(entry.outcome=="loss")losses++;}
   if(count==0)return label+" 기록 없음";
   if(wins+losses==0)return label+" "+count+"경기 · 결과 미확인";
   int unknown=count-wins-losses;
   return label+" "+wins+"승 "+losses+"패 · "+(100.0*wins/(wins+losses)).ToString("F1",System.Globalization.CultureInfo.InvariantCulture)+"%"+(unknown>0?" (미확인 "+unknown+")":"");
  }
  bool ApplyCachedHistoryFilter(){
   if(tab!=3||snapshot?.history_all_entries==null)return false;
   metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;chipPage=cardPage=0;
   replayView=replayPlaying=false;diceView=chipView=cardView=false;selectedPlayer=0;selected=-1;cardKey=null;CloseDropdown();
   snapshot.history_entries=Array.FindAll(snapshot.history_all_entries,entry=>MatchesHistoryFilter(entry,mode,map,hero,difficulty));
   Array.Sort(snapshot.history_entries,CompareHistoryEntries);
   snapshot.mode=mode;snapshot.map=map;snapshot.hero=hero;snapshot.difficulty=difficulty;
   snapshot.difficulty_enabled=DifficultyEnabled;snapshot.total_rows=snapshot.history_entries.Length;
   snapshot.pages=Math.Max(1,(snapshot.total_rows+7)/8);page=Math.Min(page,snapshot.pages-1);snapshot.page_size=8;
   snapshot.summary=new[]{snapshot.total_rows+" 경기"};
   snapshot.pve_summary=HistoryFamilySummary(snapshot.history_entries,"pve","PvE");
   snapshot.pvp_summary=HistoryFamilySummary(snapshot.history_entries,"pvp","PvP");
   return ShowCachedHistoryPage();
  }
  void ScrollDropdown(int delta){if(dropdownModel!=null&&dropdownModel.Scroll(delta))DrawDropdown();}
  void PollDropdownScroll(){if(!open||dropdown==null)return;float wheel=Input.mouseScrollDelta.y;if(Math.Abs(wheel)<.001f)return;var root=NativeUI.Static("FairyGUI.GRoot","inst");if(Within(NativeUI.Get(root,"touchTarget"),dropdown))ScrollDropdown(wheel>0?-1:1);}
  void Change(bool preserveView=false){metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;if(!preserveView||tab==3){diceView=false;chipView=false;cardView=false;}chipPage=cardPage=0;selectedPlayer=0;CloseDropdown();selected=-1;cardKey=null;snapshot=null;TryRestoreCachedView();Request();Render();nextRead=0;}
  void SetTab(int v){
   CloseFailures();
   if(v!=3&&v!=0)lastStatisticsTab=v;
   if(recordMatch){sortColumn=savedSortColumn;sortDescending=savedSortDescending;sortActive=savedSortActive;}
   recordMatch=false;replayView=replayPlaying=false;cardView=false;tab=v;page=0;Change();
  }
  public void TabStatistics(){SetTab(lastStatisticsTab);}
  public void TabAll(){SetTab(0);}public void TabOverall(){SetTab(4);}public void TabMaps(){SetTab(1);}public void TabHeroes(){SetTab(2);}public void TabHistory(){SetTab(3);}
  public void NextDifficulty(){ToggleDropdown(4);}public void NextMode(){ToggleDropdown(1);}public void NextMap(){ToggleDropdown(2);}public void NextHero(){ToggleDropdown(3);}
  public void PreviousPage(){if(cardView){PreviousCards();return;}if(chipView){PreviousChips();return;}if(page>0){page--;if(!ShowCachedHistoryPage())Change();}}
  public void NextPage(){if(cardView){NextCards();return;}if(chipView){NextChips();return;}if(snapshot!=null&&page+1<snapshot.pages){page++;if(!ShowCachedHistoryPage())Change();}}
  int sortColumn,savedSortColumn;bool sortDescending=true,savedSortDescending,sortActive,savedSortActive;
  void SortHistory(int column){
   bool firstDirection=column==0;
   if(!sortActive||column!=sortColumn){
    sortActive=true;sortColumn=column;sortDescending=firstDirection;
   }else if(sortDescending==firstDirection){
    sortDescending=!firstDirection;
   }else{
    sortActive=false;sortColumn=0;sortDescending=true;
   }
   page=0;
   if(snapshot?.history_entries==null){Change();return;}
   Array.Sort(snapshot.history_entries,CompareHistoryEntries);
   ShowCachedHistoryPage();
  }
  static int CompareHistoryValue(JsonElement first,JsonElement second){
   bool firstMissing=first.ValueKind==JsonValueKind.Null||first.ValueKind==JsonValueKind.Undefined;
   bool secondMissing=second.ValueKind==JsonValueKind.Null||second.ValueKind==JsonValueKind.Undefined;
   if(firstMissing||secondMissing)return firstMissing==secondMissing?0:firstMissing?1:-1;
   if(first.ValueKind==JsonValueKind.Number)return first.GetDouble().CompareTo(second.GetDouble());
   return string.Compare(first.GetString(),second.GetString(),StringComparison.Ordinal);
  }
  int CompareHistoryEntries(HistoryEntry first,HistoryEntry second){
   var a=first.sort_values[sortColumn];var b=second.sort_values[sortColumn];
   int comparison=CompareHistoryValue(a,b);
   bool missing=a.ValueKind==JsonValueKind.Null||b.ValueKind==JsonValueKind.Null;
   if(comparison!=0)return sortDescending&&!missing?-comparison:comparison;
   comparison=CompareHistoryValue(first.sort_values[0],second.sort_values[0]);
   bool dateMissing=first.sort_values[0].ValueKind==JsonValueKind.Null||second.sort_values[0].ValueKind==JsonValueKind.Null;
   if(comparison!=0)return dateMissing?comparison:-comparison;
   return string.Compare(second.replay_id,first.replay_id,StringComparison.Ordinal);
  }
  bool ShowCachedHistoryPage(){
   if(tab!=3||selected>=0||snapshot?.history_entries==null)return false;
   var entries=snapshot.history_entries;
   int start=page*8,count=Math.Min(8,Math.Max(0,entries.Length-start));
   snapshot.rows=new string[count][];
   for(int i=0;i<count;i++)snapshot.rows[i]=entries[start+i].row;
   snapshot.page=page;snapshot.details=null;snapshotPresentation=null;
   awaitingSnapshot=false;
   Render();return true;
  }
  bool recordMatch;
  void OpenRecordMatch(int position){
   savedSortColumn=sortColumn;savedSortDescending=sortDescending;savedSortActive=sortActive;
   sortColumn=0;sortDescending=true;sortActive=false;
   resultView=false;recordMatch=true;tab=3;page=position/8;selected=position%8;selectedPlayer=0;
   metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;actionUseRow=-1;shopDetailRow=-1;battleDetailRow=-1;battleCardPage=0;battlePhaseIndex=0;battleBuffPages.Clear();battleChipPages.Clear();
   cardPage=chipPage=0;replayView=replayPlaying=false;cardView=chipView=diceView=false;cardKey=null;
   snapshot=null;Request();Render();
  }
  public void RefreshStats(){metricCache.Clear();RuntimeGameCatalog.Invalidate();CloseDropdown();Request();nextRead=0;}public void BackToList(){CancelParticipantPrefetch();metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;cardPage=0;replayView=replayPlaying=false;diceView=false;chipView=false;selectedPlayer=0;cardView=false;cardKey=null;selected=-1;if(recordMatch){recordMatch=false;sortColumn=savedSortColumn;sortDescending=savedSortDescending;sortActive=savedSortActive;tab=0;page=0;snapshot=null;Request();}Render();}
  void Select(int r){RuntimeDiagnostics.ActionName(tab==3?"match_open":"group_open");CancelParticipantPrefetch();metricIndex=-1;metricPage=0;chipSelectionId=0;chipDetailPage=0;cardPage=0;replayView=replayPlaying=false;diceView=false;chipView=false;if(snapshot==null)return;if(tab==3){if(r<0||r>=snapshot.rows.Length)return;selected=r;selectedPlayer=0;resultView=true;cardView=false;if(snapshot.details==null||r>=snapshot.details.Length||snapshot.details[r].rows==null)Request(true);else EnsureMetricPrefetch();}else{if(snapshot.row_cards==null||r>=snapshot.row_cards.Length)return;cardKey=snapshot.row_cards[r].key;selected=-1;cardView=false;}Render();}
  public void Row0(){Select(0);}public void Row1(){Select(1);}public void Row2(){Select(2);}public void Row3(){Select(3);}public void Row4(){Select(4);}public void Row5(){Select(5);}public void Row6(){Select(6);}public void Row7(){Select(7);}
 }
}

