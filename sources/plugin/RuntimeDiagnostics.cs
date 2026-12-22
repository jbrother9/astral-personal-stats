using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Globalization;
using System.Collections.Generic;
namespace AstralPersonalMod {
 // Own-operation diagnostics only: no account IDs, names, replay data or exception messages.
 internal static class RuntimeDiagnostics {
  const long Limit=1048576;
  static string file;
  static readonly List<string> pending=new List<string>();
  static readonly string[] tasks={"watcher","catalog","profile_ui","pointer"};
  static readonly long[] total=new long[4],maximum=new long[4];
  // Main-thread pump only. Fixed storage and constant labels keep the fast path allocation-free.
  static readonly string[] workNames=new string[32];
  static readonly long[] workTicks=new long[32];
  static int workCount;
  static long segmentStart,taskBytes;
  // Process-wide CLR collection counts during the measured interval, not pause durations.
  readonly struct Collections {
   readonly int gen0,gen1,gen2;
   internal Collections(int a,int b,int c){gen0=a;gen1=b;gen2=c;}
   internal static Collections Read()=>new Collections(GC.CollectionCount(0),GC.CollectionCount(1),GC.CollectionCount(2));
   internal string Delta(){
    var end=Read();
    return " gc0_delta="+(end.gen0-gen0)+" gc1_delta="+(end.gen1-gen1)+" gc2_delta="+(end.gen2-gen2);
   }
  }
  static Collections frameGc,taskGc;
  static string screen,action,segment;
  static string frameScreen,frameAction,frameWork;
  static long frameLongest;
  static bool loggedTask;
  static readonly long[] frameTasks=new long[4];
  internal static void ActionName(string name){action=name;}
  static void Switch(string next,long now){
   if(segment!=null){
    int i=0;while(i<workCount&&workNames[i]!=segment)i++;
    if(i<workNames.Length){
     if(i==workCount){workNames[i]=segment;workTicks[i]=0;workCount++;}
     workTicks[i]+=now-segmentStart;
    }
   }
   segment=next;segmentStart=now;
  }
  internal readonly struct Work : IDisposable {
   readonly string parent;
   internal Work(string name){parent=segment;Switch(name,Clock());}
   public void Dispose(){Switch(parent,Clock());}
  }
  internal static Work Measure(string name)=>new Work(name);
  static readonly Dictionary<string,long> errors=new Dictionary<string,long>();
  static long nextFlush,nextSummary,frames,frameTotal,frameMax;
  static bool open;static long searches,searchTicks,searchMax,searchNodes,searchNodesMax,searchBytes,searchCacheHits;
  internal static long Clock()=>Stopwatch.GetTimestamp();
  static string Number(double value)=>value.ToString("0.###",CultureInfo.InvariantCulture);
  internal static void Initialize(string directory,string version){
   file=Path.Combine(directory,"plugin-runtime.log");long now=Clock();nextSummary=now+30*Stopwatch.Frequency;
   Event("loaded","version="+version+" diagnostics_schema=2",true);
   AppDomain.CurrentDomain.ProcessExit+=(_,__)=>Event("process_exit","",true);
   AppDomain.CurrentDomain.UnhandledException+=(_,e)=>{Error("unhandled",e.ExceptionObject as Exception);Flush(true);};
  }
  internal static void Event(string kind,string detail="",bool immediate=false){
   if(file==null)return;if(pending.Count>=128)Flush(true);
   string text=DateTime.UtcNow.ToString("o",CultureInfo.InvariantCulture)+" "+kind+" "+detail;
   text=text.Replace('\r',' ').Replace('\n',' ');pending.Add(text.Length>1500?text.Substring(0,1500):text);
   if(immediate)Flush(true);
  }
  internal static void Error(string phase,Exception error){
   long now=Clock();if(errors.TryGetValue(phase,out long last)&&now-last<5*Stopwatch.Frequency)return;errors[phase]=now;
   if(error==null){Event("error","phase="+phase+" type=unknown",true);return;}
   string detail="phase="+phase+" type="+error.GetType().Name+" hresult="+error.HResult.ToString("X8",CultureInfo.InvariantCulture);
   try{var trace=new StackTrace(error,false);var items=trace.GetFrames();if(items!=null)for(int i=0;i<items.Length&&i<6;i++){var method=items[i].GetMethod();if(method!=null)detail+=" at="+(method.DeclaringType?.FullName??"?")+"."+method.Name;}
    if(error.InnerException!=null)detail+=" inner="+error.InnerException.GetType().Name;
   }catch{}
   Event("error",detail,true);
  }
  internal static long Mark(int task,long started,string currentScreen){
   long now=Clock(),elapsed=Math.Max(0,now-started);total[task]+=elapsed;maximum[task]=Math.Max(maximum[task],elapsed);
   Switch(null,now);
   frameTasks[task]=elapsed;
   if(action!=null)frameAction=action;
   for(int i=0;i<workCount;i++)if(workTicks[i]>frameLongest){frameLongest=workTicks[i];frameWork=workNames[i];}
   if(elapsed*1000.0/Stopwatch.Frequency>=20){
    loggedTask=true;
    long bytes=GC.GetAllocatedBytesForCurrentThread()-taskBytes;
    string collections=taskGc.Delta();
    int largest=0;
    for(int i=1;i<workCount;i++)if(workTicks[i]>workTicks[largest])largest=i;
    string detail="task="+tasks[task]+" ms="+Number(elapsed*1000.0/Stopwatch.Frequency)
     +" from="+screen+" screen="+currentScreen+" action="+(action??tasks[task])
     +" work="+(workCount>0?workNames[largest]:tasks[task])+" alloc_bytes="+bytes;
    for(int i=0;i<workCount;i++)if(i==largest||workTicks[i]*1000.0>=Stopwatch.Frequency||workNames[i].StartsWith("lobby_",StringComparison.Ordinal))
     detail+=" "+workNames[i]+"_ms="+Number(workTicks[i]*1000.0/Stopwatch.Frequency);
    Event("slow_task",detail+collections);
    now=Clock();
   }
   workCount=0;screen=currentScreen;action=null;segmentStart=now;
   segment=task+1<tasks.Length?tasks[task+1]:null;
   if(task+1<tasks.Length)taskGc=Collections.Read();
   taskBytes=GC.GetAllocatedBytesForCurrentThread();
   return now;
  }
  internal static void Search(int nodes,long started,long allocated,bool cached=false){
   long elapsed=Math.Max(0,Clock()-started);searches++;if(cached)searchCacheHits++;searchTicks+=elapsed;searchMax=Math.Max(searchMax,elapsed);searchNodes+=nodes;searchNodesMax=Math.Max(searchNodesMax,nodes);searchBytes+=Math.Max(0,allocated);
  }
  internal static void View(bool visible){if(open==visible)return;open=visible;Event(visible?"stats_open":"stats_close","",true);}
  static long allocatedStart,allocatedBytes;
  internal static long BeginFrame(string currentScreen){
   frameScreen=currentScreen;frameAction=frameWork=null;frameLongest=0;loggedTask=false;
   Array.Clear(frameTasks,0,frameTasks.Length);
   workCount=0;screen=currentScreen;action=null;segment=tasks[0];
   frameGc=taskGc=Collections.Read();
   allocatedStart=taskBytes=GC.GetAllocatedBytesForCurrentThread();return segmentStart=Clock();
  }
  internal static void CompleteFrame(long started){
   allocatedBytes+=Math.Max(0,GC.GetAllocatedBytesForCurrentThread()-allocatedStart);
   long now=Clock(),elapsed=Math.Max(0,now-started);frames++;frameTotal+=elapsed;frameMax=Math.Max(frameMax,elapsed);
   // Report combined work only when none of the individual tasks crossed the threshold.
   if(!loggedTask&&elapsed*1000.0/Stopwatch.Frequency>=20){
    string collections=frameGc.Delta();
    string detail="task=frame ms="+Number(elapsed*1000.0/Stopwatch.Frequency)+" from="+frameScreen+" screen="+screen+
     " action="+(frameAction??"update")+" work="+(frameWork??"update")+" alloc_bytes="+(GC.GetAllocatedBytesForCurrentThread()-allocatedStart);
    for(int i=0;i<tasks.Length;i++)detail+=" "+tasks[i]+"_ms="+Number(frameTasks[i]*1000.0/Stopwatch.Frequency);
    Event("slow_task",detail+collections);
   }
   if(now>=nextSummary){
    string data="samples="+frames+" own_avg_ms="+Number(frameTotal*1000.0/Stopwatch.Frequency/Math.Max(1,frames))+" own_max_ms="+Number(frameMax*1000.0/Stopwatch.Frequency)+" stats_open="+open+" own_clr_bytes_per_frame="+Number(allocatedBytes/(double)Math.Max(1,frames));allocatedBytes=0;
    for(int i=0;i<tasks.Length;i++){data+=" "+tasks[i]+"_avg_ms="+Number(total[i]*1000.0/Stopwatch.Frequency/Math.Max(1,frames))+" "+tasks[i]+"_max_ms="+Number(maximum[i]*1000.0/Stopwatch.Frequency);total[i]=maximum[i]=0;}
    try{data+=" clr_managed_mb="+Number(GC.GetTotalMemory(false)/1048576.0)+" gc0="+GC.CollectionCount(0)+" gc1="+GC.CollectionCount(1)+" gc2="+GC.CollectionCount(2);using(var process=Process.GetCurrentProcess()){data+=" game_private_mb="+Number(process.PrivateMemorySize64/1048576.0);}}catch{}
    data+=" profile_scans="+searches+" scan_avg_ms="+Number(searchTicks*1000.0/Stopwatch.Frequency/Math.Max(1,searches))+" scan_max_ms="+Number(searchMax*1000.0/Stopwatch.Frequency)+" scan_nodes_avg="+Number(searchNodes/(double)Math.Max(1,searches))+" scan_nodes_max="+searchNodesMax+" scan_clr_bytes="+searchBytes+" scan_cache_hits="+searchCacheHits;
    searches=searchTicks=searchMax=searchNodes=searchNodesMax=searchBytes=searchCacheHits=0;
    Event("performance",data);frames=frameTotal=frameMax=0;nextSummary=now+30*Stopwatch.Frequency;
   }
   Flush(false);
  }
  internal static void Flush(bool force){
   long now=Clock();if(file==null||pending.Count==0||!force&&now<nextFlush)return;nextFlush=now+5*Stopwatch.Frequency;
   string text=string.Join(Environment.NewLine,pending)+Environment.NewLine;pending.Clear();
   try{
    if(File.Exists(file)&&new FileInfo(file).Length+Encoding.UTF8.GetByteCount(text)>Limit){
     if(File.Exists(file+".2"))File.Delete(file+".2");if(File.Exists(file+".1"))File.Move(file+".1",file+".2");File.Move(file,file+".1");
    }
    File.AppendAllText(file,text,new UTF8Encoding(false));
   }catch{} // Diagnostics must never interrupt the game.
  }
 }
}
