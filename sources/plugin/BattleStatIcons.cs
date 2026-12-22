using System;
using IObject=Il2CppSystem.Object;
namespace AstralPersonalMod {
 internal static class BattleStatIcons {
  internal static bool Add(IObject parent,string kind,float x,float y,float size){
   string type=kind=="attack"?"UI.UICom_Icon_Atk":kind=="defense"?"UI.UICom_Icon_Def":kind=="hp"?"UI.UICom_Icon_Hp":kind=="gold"?"UI.UICom_Icon_Gold":kind=="movement"?"UI.UICom_Icon_Mov":null;
   if(type==null)return false;
   IObject icon=null;
   try{
    icon=NativeUI.CallStatic(type,"CreateInstance");
    // Generated wrappers can include empty space around their actual GImage.
    var graphic=NativeUI.Get(icon,kind=="attack"?"atk":kind=="defense"?"def":kind=="gold"?"gold":kind=="movement"?"move":"hp")??icon;
    float width=NativeUI.Float(graphic,"width"),height=NativeUI.Float(graphic,"height");
    if(width<=0||height<=0)throw new InvalidOperationException("Invalid native stat icon bounds");
    float scale=Math.Min(size/width,size/height);
    NativeUI.Call(graphic,"SetScale",scale,scale);
    NativeUI.Call(graphic,"SetXY",x+(size-width*scale)/2f,y+(size-height*scale)/2f);
    NativeUI.Set(graphic,"touchable",false);NativeUI.Set(graphic,"tooltips",null);
    NativeUI.Call(parent,"AddChild",graphic);
    if(graphic.Pointer!=icon.Pointer)NativeUI.Call(icon,"Dispose");return true;
   }catch(Exception error){
    if(icon!=null)try{NativeUI.Call(icon,"Dispose");}catch{}
    RuntimeDiagnostics.Error("stats.battle_stat_icon",error);return false;
   }
  }
 }
}
