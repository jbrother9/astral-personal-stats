using System;
namespace AstralPersonalMod {
 internal static class ReplayNavigation {
  internal static string ActionTitle(ReplayViewStep step){
   string text=step?.text??"";
   foreach(var entity in step?.entities??Array.Empty<ReplayMapEntity>()){
    if(entity.player_id!=step.subject||string.IsNullOrEmpty(entity.label))continue;
    foreach(string separator in new[]{" · "," → "," "}){
     string prefix=entity.label+separator;
     if(text.StartsWith(prefix,StringComparison.Ordinal))return text.Substring(prefix.Length);
    }
   }
   return text;
  }
  internal static int TurnStart(ReplayViewStep[] steps,long player){
   if(steps==null||player<=0)return -1;
   return Array.FindIndex(steps,s=>s!=null&&s.kind=="turn"&&s.actor==player);
  }
  internal static long PlayerAt(ReplayViewStep[] steps,int index){
   if(steps==null||index<0||index>=steps.Length||steps[index]==null)return 0;
   var step=steps[index];if(step.phase=="round"||step.phase=="npc"||step.phase=="setup")return 0;foreach(var entity in step.entities??Array.Empty<ReplayMapEntity>())if(entity.player_id==step.actor&&entity.kind=="player")return step.actor;
   return 0;
  }
  internal static int Start(ReplayViewStep[] steps,long preferred){
   int chosen=TurnStart(steps,preferred);if(chosen>=0)return chosen;
   if(steps!=null)for(int i=0;i<steps.Length;i++)if(steps[i]?.kind=="turn"&&steps[i].actor>0&&PlayerAt(steps,i)==steps[i].actor)return i;
   return 0;
  }
 }
 public sealed class ReplayMapNode {public int node_id{get;set;}public float x{get;set;}public float y{get;set;}public int[] neighbors{get;set;}}
 public sealed class ReplayMapLand {public int node_id{get;set;}public int land_type{get;set;}public string name{get;set;}}
 public sealed class ReplayMapEntity {public long player_id{get;set;}public int hero_id{get;set;}public int standing_painting_id{get;set;}public int node{get;set;}public int hp{get;set;}public int hp_max{get;set;}public int gold{get;set;}public string kind{get;set;}public string label{get;set;}public bool alive{get;set;}public int? attack{get;set;}public int? defense{get;set;}public int? movement{get;set;}public int? star{get;set;}public BattleBuff[] buffs{get;set;}public BattleChip[] chips{get;set;}public BattleCardDetail[] cards{get;set;}public bool cards_known{get;set;}}
 public sealed class ReplayStatChange {public long player_id{get;set;}public string label{get;set;}public string stat{get;set;}public int before{get;set;}public int after{get;set;}}
 public sealed class ReplayInternalEvent {public int frame{get;set;}public string text{get;set;}public ReplayChangeDescription[] change_descriptions{get;set;}public ReplayNamedItem[] named_items{get;set;}public string kind{get;set;}public int card_id{get;set;}public int chip_id{get;set;}public ReplayStatChange[] stat_changes{get;set;}}
 public sealed class ReplayHandResult {public string title{get;set;}public bool removed{get;set;}public ReplayHandCard[] cards{get;set;}public string note{get;set;}public string names{get;set;}}
 public sealed class ReplayCardTarget {public string event_choice{get;set;}public ReplayHandResult[] hand_results{get;set;}public ReplayBuffChange[] buff_changes{get;set;}public long player_id{get;set;}public int hero_id{get;set;}public int standing_painting_id{get;set;}public string label{get;set;}public int? hp_before{get;set;}public int? hp_after{get;set;}public int? gold_before{get;set;}public int? gold_after{get;set;}public int damage{get;set;}public int healing{get;set;}public bool defeated{get;set;}public string result_label{get;set;}public string[] notes{get;set;}}
 public sealed class ReplayCardEffect {public ReplayMapEntity caster{get;set;}public ReplayCardTarget[] targets{get;set;}public int damage{get;set;}public int healing{get;set;}public int defeated{get;set;}}
 public sealed class ReplayMissionDetail {public string title{get;set;}public string status{get;set;}public int state{get;set;}public bool observed{get;set;}public string[] lines{get;set;}}
 public sealed class ReplayBuffChange {public long player_id{get;set;}public string label{get;set;}public int definition_id{get;set;}public string name{get;set;}public int before{get;set;}public int after{get;set;}}
 public sealed class ReplayHandCard {public int definition_id{get;set;}public string name{get;set;}public int count{get;set;}}
 public sealed class ReplayHandChange {public long player_id{get;set;}public string label{get;set;}public ReplayHandCard[] added{get;set;}public ReplayHandCard[] removed{get;set;}}
 public sealed class ReplayNamedItem {public string kind{get;set;}public int definition_id{get;set;}public string name{get;set;}public int rarity{get;set;}}
 public sealed class ReplayStarChange {public long player_id{get;set;}public string label{get;set;}public int before{get;set;}public int after{get;set;}public ReplayStatChange[] stats{get;set;}}
 public sealed class ReplayChangeDescription {public long player_id{get;set;}public string label{get;set;}public string stat{get;set;}public string text{get;set;}}
 public sealed class ReplayViewStep {public int layout_index{get;set;}public string event_image{get;set;}public int sequence{get;set;}=-1;public long[] movement_kills{get;set;}public int frame{get;set;}public int round{get;set;}public long actor{get;set;}public string phase{get;set;}public string action_name{get;set;}public string buff_change_title{get;set;}public string origin_title{get;set;}public ChipItem chip_detail{get;set;}public ReplayBuffChange[] effect_buff_changes{get;set;}public long subject{get;set;}public string text{get;set;}public ReplayChangeDescription[] change_descriptions{get;set;}public ReplayNamedItem[] named_items{get;set;}public string kind{get;set;}public int card_id{get;set;}public int chip_id{get;set;}public int[] path{get;set;}public ReplayMapEntity[] entities{get;set;}public ReplayMapEntity[] spawned_entities{get;set;}public ReplayHandChange[] hand_changes{get;set;}public ReplayStarChange[] star_changes{get;set;}public ReplayMapLand[] lands{get;set;}public ReplayStatChange[] stat_changes{get;set;}public ReplayInternalEvent[] internal_events{get;set;}public ReplayInternalEvent[] battle_log{get;set;}public ReplayMissionDetail mission_detail{get;set;}public ReplayMissionDetail[] mission_starts{get;set;}public ReplayCardEffect card_effect{get;set;}public BattleCardVisit battle_detail{get;set;}public MetricDetail shop_detail{get;set;}}
 public sealed class ReplayLayout {public ReplayMapNode[] nodes{get;set;}}
 public sealed class ReplayViewData {public ReplayLayout[] layouts{get;set;}public string preparation{get;set;}public string replay_id{get;set;}public bool ready{get;set;}public int round{get;set;}public int[] rounds{get;set;}public ReplayMapNode[] nodes{get;set;}public ReplayViewStep[] steps{get;set;}public string note{get;set;}}
}
