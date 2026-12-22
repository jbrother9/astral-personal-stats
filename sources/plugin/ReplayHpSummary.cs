using System;
using System.Collections.Generic;
namespace AstralPersonalMod {
 internal sealed class ReplayHpChange {internal long player_id;internal string label;internal int before,after;}
 internal static class ReplayHpSummary {
  internal static List<ReplayStatChange> ReadAll(ReplayViewStep step){
   var result=new List<ReplayStatChange>();if(step==null)return result;
   void Add(ReplayStatChange[] changes){foreach(var change in changes??Array.Empty<ReplayStatChange>()){
    if(change.before==change.after)continue;var item=result.Find(v=>v.player_id==change.player_id&&v.stat==change.stat);
    if(item==null){item=new ReplayStatChange{player_id=change.player_id,stat=change.stat,label=change.label,before=change.before};result.Add(item);}item.after=change.after;
   }}
   if(step.internal_events!=null&&step.internal_events.Length>0){foreach(var record in step.internal_events)Add(record.stat_changes);}else Add(step.stat_changes);
   foreach(var item in result)if(string.IsNullOrEmpty(item.label))foreach(var person in step.entities??Array.Empty<ReplayMapEntity>())if(person.player_id==item.player_id){item.label=person.label;break;}
   return result;
  }
  internal static List<ReplayHpChange> Read(ReplayViewStep step){
   var result=new List<ReplayHpChange>();if(step==null)return result;
   void Add(ReplayStatChange[] changes){foreach(var change in changes??Array.Empty<ReplayStatChange>()){
    if(change.stat!="hp"||change.before==change.after)continue;
    var item=result.Find(v=>v.player_id==change.player_id);
    if(item==null){item=new ReplayHpChange{player_id=change.player_id,label=change.label,before=change.before};result.Add(item);}
    item.after=change.after;
   }}
   if(step.internal_events!=null&&step.internal_events.Length>0){foreach(var record in step.internal_events)Add(record.stat_changes);}else Add(step.stat_changes);
   foreach(var item in result)if(string.IsNullOrEmpty(item.label)){
    foreach(var person in step.entities??Array.Empty<ReplayMapEntity>())if(person.player_id==item.player_id){item.label=person.label;break;}
    if(string.IsNullOrEmpty(item.label))item.label="대상 #"+item.player_id;
   }
   return result;
  }
 }
}
