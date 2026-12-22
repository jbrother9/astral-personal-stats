using System;
using System.Collections.Generic;
namespace AstralPersonalMod {
 internal static class ReplayDetailPolicy {
  internal static bool HasAdditionalInformation(ReplayViewStep step,long shownPerson){
   if(step==null)return false;
   if(step.kind=="battle")return step.battle_detail!=null&&((step.battle_detail.phases?.Length??0)>0||(step.battle_detail.cards?.Length??0)>0);
   if(step.kind=="shop"){
    var detail=step.shop_detail;if(detail==null)return false;
    if(detail.shop_visuals?.Length>0){foreach(var visit in detail.shop_visuals)if(visit!=null&&((visit.cards?.Length??0)>0||(visit.transfers?.Length??0)>0))return true;return false;}
    foreach(var row in detail.shop_details??Array.Empty<string[]>())foreach(var text in row??Array.Empty<string>())if(!string.IsNullOrWhiteSpace(text))return true;
    return false;
   }
   if(step.kind=="chip"){
    var chip=step.chip_detail;if(chip==null||chip.acquisition_only)return false;
    if(chip.detail_options!=null){for(int i=0;i<chip.detail_options.Length-1;i++)if(chip.detail_options[i]?.Length>0)return true;return false;}
    foreach(var row in chip.detail_rows??Array.Empty<string[]>())if(row?.Length>1&&row[0]!="최종 선택"&&!string.IsNullOrWhiteSpace(row[1])&&!row[1].Contains("확인 불가"))return true;
    return false;
   }
   if(step.kind!="card"&&step.kind!="skill")return false;
   var changes=ReplayHpSummary.ReadAll(step);var descriptions=new List<ReplayChangeDescription>();
   if(step.internal_events!=null){foreach(var record in step.internal_events)descriptions.AddRange(record.change_descriptions??Array.Empty<ReplayChangeDescription>());}else descriptions.AddRange(step.change_descriptions??Array.Empty<ReplayChangeDescription>());
   foreach(var target in step.card_effect?.targets??Array.Empty<ReplayCardTarget>()){
    bool represented=target.player_id==shownPerson||changes.Exists(c=>c.player_id==target.player_id)||Array.Exists(step.effect_buff_changes??Array.Empty<ReplayBuffChange>(),b=>b.player_id==target.player_id)||descriptions.Exists(d=>d.player_id==target.player_id&&(d.stat=="buff"||d.stat=="node"||d.stat=="chip"||d.stat=="appearance"));
    if(!represented)return true; // A declared target with no visible change.
    if(target.hp_before.HasValue&&target.hp_after.HasValue&&!changes.Exists(c=>c.player_id==target.player_id&&c.stat=="hp"&&c.before==target.hp_before.Value&&c.after==target.hp_after.Value))return true;
    if(target.gold_before.HasValue&&target.gold_after.HasValue&&!changes.Exists(c=>c.player_id==target.player_id&&c.stat=="gold"&&c.before==target.gold_before.Value&&c.after==target.gold_after.Value))return true;
    if(target.defeated&&!changes.Exists(c=>c.player_id==target.player_id&&c.stat=="hp"))return true;
    foreach(var note in target.notes??Array.Empty<string>()){
     bool covered=descriptions.Exists(d=>d.player_id==target.player_id&&d.text==note&&(d.stat=="buff"||d.stat=="node"||d.stat=="chip"||d.stat=="appearance"));
     foreach(var c in changes)if(c.player_id==target.player_id){string label=c.stat=="attack"?"공격력":c.stat=="defense"?"방어력":c.stat=="hp_max"?"최대 HP":c.stat=="hp"?"HP":c.stat=="gold"?"코인":c.stat=="movement"?"이동력":null;if(label!=null&&note==label+" "+c.before+" → "+c.after)covered=true;}
     if(!covered)return true;
    }
    foreach(var buff in target.buff_changes??Array.Empty<ReplayBuffChange>())if(!Array.Exists(step.effect_buff_changes??Array.Empty<ReplayBuffChange>(),b=>b.player_id==buff.player_id&&b.definition_id==buff.definition_id&&b.before==buff.before&&b.after==buff.after))return true;
    if(target.hp_before.HasValue&&target.hp_after.HasValue){
     int delta=target.hp_before.Value-target.hp_after.Value;
     if(target.damage!=Math.Max(0,delta)||target.healing!=Math.Max(0,-delta))return true;
    }else if(target.damage>0||target.healing>0)return true;
   }
   return false;
  }
 }
}
