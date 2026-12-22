using System;
using System.Linq;
using System.Globalization;
namespace AstralPersonalMod {
 public sealed class ProfileMatchInput {
  public string replay_id{get;set;}public int? mode{get;set;}public int? map{get;set;}public int? hero{get;set;}public int? difficulty{get;set;}
  public string family{get;set;}public string outcome{get;set;}public string hero_name{get;set;}public string map_name{get;set;}public string nickname{get;set;}
  public int? skin_hero{get;set;}public int? skin{get;set;}public int pick{get;set;}
  public EncounterCharacter[] encounters{get;set;}public double? clear_round{get;set;}public double? max_battle_damage{get;set;}public double? damage_dealt{get;set;}public double? movement_distance{get;set;}
  public bool cards_analyzed{get;set;}public bool chips_analyzed{get;set;}public CardTopItem[] cards{get;set;}public ChipItem[] chips{get;set;}
 }
 public static class ProfileCache {
  static string Number(double? value){return value.HasValue?value.Value.ToString("0.##",CultureInfo.InvariantCulture):"-";}
  static string Rate(ProfileMatchInput[] rows,string family){
   int wins=rows.Count(r=>r.family==family&&r.outcome=="win"),losses=rows.Count(r=>r.family==family&&r.outcome=="loss");
   return wins+losses>0?(100.0*wins/(wins+losses)).ToString("F1",CultureInfo.InvariantCulture)+"%":"-";
  }
  public static string FamilySummary(ProfileMatchInput[] rows,string family,string label){
   int count=rows.Count(r=>r.family==family),wins=rows.Count(r=>r.family==family&&r.outcome=="win"),losses=rows.Count(r=>r.family==family&&r.outcome=="loss");
   if(count==0)return label+" 기록 없음";
   if(wins+losses==0)return label+" "+count+"경기 · 결과 미확인";
   return label+" "+wins+"승 "+losses+"패 · "+Rate(rows,family)+(count>wins+losses?" (미확인 "+(count-wins-losses)+")":"");
  }
  public static ProfileMatchInput[] Filter(ProfileMatchInput[] all,int mode,int map,int hero,int difficulty){
   return all.Where(r=>(mode==-1||r.mode==mode)&&(map==-1||r.map==map)&&(hero==-1||r.hero==hero)&&
    (difficulty==-1||(r.family=="pve"&&(r.difficulty??-2)==difficulty))).ToArray();
  }
  public static OverallProfile Build(ProfileMatchInput[] rows){
   var favorites=rows.Where(r=>r.hero.HasValue&&r.hero>0).GroupBy(r=>r.hero.Value).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Take(3).Select(g=>new ProfileCharacter{
    hero_id=g.Key,hero_name=g.First().hero_name,matches=g.Count(),
    standing_painting_id=rows.Where(r=>r.skin_hero==g.Key&&r.skin>0).GroupBy(r=>r.skin.Value).OrderByDescending(s=>s.Count()).Select(s=>s.Key).FirstOrDefault()
   }).ToArray();
   double?[] values=new double?[5];int[] positions={-1,-1,-1,-1,-1};
   for(int j=0;j<rows.Length;j++){
    var r=rows[j];double?[] v={null,r.clear_round,r.max_battle_damage,r.damage_dealt,r.movement_distance};
    for(int i=1;i<5;i++)if(v[i].HasValue&&(!values[i].HasValue||(i==1?v[i]<values[i]:v[i]>values[i]))){values[i]=v[i];positions[i]=j;}
   }
   var clears=rows.Where(r=>r.clear_round.HasValue).Select(r=>r.clear_round.Value).ToArray();
   string[] labels={"평균 클리어","최단 클리어","최고 전투 피해","최고 총 피해","최대 이동"};
   string[][] records=new string[5][];
   for(int i=0;i<5;i++){double? value=i==0?(clears.Length>0?(double?)clears.Average():null):values[i];records[i]=new[]{labels[i],Number(value)+(value.HasValue?(i<2?"턴":i==4?"칸":""):"")};}
   return new OverallProfile{nickname=rows.Select(r=>r.nickname).FirstOrDefault(n=>!string.IsNullOrEmpty(n))??"",matches=rows.Length,
    favorites=favorites,win_rates=new[]{"PvE "+Rate(rows,"pve"),"PvP "+Rate(rows,"pvp")},records=records,record_positions=positions,
    pick_counts=Enumerable.Range(0,4).Select(i=>rows.Count(r=>r.pick==i)).ToArray(),
    favorite_maps=rows.Where(r=>r.map.HasValue).GroupBy(r=>r.map.Value).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Take(3).Select(g=>new ProfileActivity{name=g.First().map_name,matches=g.Count()}).ToArray(),
    encounters=rows.SelectMany(r=>r.encounters??Array.Empty<EncounterCharacter>()).GroupBy(e=>e.hero_id).OrderByDescending(g=>g.Count()).ThenBy(g=>g.Key).Take(3).Select(g=>new EncounterCharacter{hero_id=g.Key,name=g.First().name,count=g.Count()}).ToArray()};
  }
  public static CardPanel Cards(ProfileMatchInput[] rows){
   int analyzed=rows.Count(r=>r.cards_analyzed);
   return new CardPanel{analyzed=analyzed,total=rows.Length,
    effect_used=rows.SelectMany(r=>r.cards??Array.Empty<CardTopItem>()).GroupBy(c=>c.card_id).Select(g=>new CardTopItem{card_id=g.Key,name=g.First().name,count=g.Sum(c=>c.count)}).OrderByDescending(c=>c.count).ThenBy(c=>c.card_id).Take(3).ToArray(),
    chips=new ChipPanel{analyzed=rows.Count(r=>r.chips_analyzed),total=rows.Length,items=rows.SelectMany(r=>r.chips??Array.Empty<ChipItem>()).GroupBy(c=>c.chip_id).Select(g=>new ChipItem{chip_id=g.Key,name=g.First().name,rarity=g.First().rarity,count=g.Sum(c=>c.count)}).OrderByDescending(c=>c.count).ThenBy(c=>c.chip_id).Take(3).ToArray()}};
  }
 }
}
