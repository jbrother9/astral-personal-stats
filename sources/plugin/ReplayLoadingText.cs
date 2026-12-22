namespace AstralPersonalMod {
 internal static class ReplayLoadingText {
  internal static string Title(string preparation,string note,bool changingRound,int round){
   if((preparation=="failed"||preparation=="excluded")&&!string.IsNullOrEmpty(note))return note;
   if(preparation=="updating")return "업데이트된 리플레이 정보를 반영하고 있습니다…";
   if(changingRound&&round>=0)return round+"턴 기록을 불러오고 있습니다…";
   return "리플레이를 준비하고 있습니다…";
  }
  internal static bool ShowRetry(bool failed,float elapsed){return failed||elapsed>=8f;}
 }
}
