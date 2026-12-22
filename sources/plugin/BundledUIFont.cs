using System;
using System.IO;
using System.Runtime.InteropServices;
using UnityEngine;
using IObject=Il2CppSystem.Object;

namespace AstralPersonalMod {
 internal static class BundledUIFont {
  const string FontKey="AstralPersonalStats.NanumSquareRound";
  static bool attempted;
  static string loaded;
  static Font nativeFont;
  static IObject dynamicFont;
  static IntPtr privateFont;
  const string Probe="플레이어 턴 기절 효과 카드 사용 전투 스킬 칩 선택 이동 주사위 총 거리 가한 피해 받은 최대 코인 송금 지원받은 획득 소모 변동 증가량 감소량 아군 상점 방문";
  [DllImport("gdi32.dll",ExactSpelling=true)]
  static extern IntPtr AddFontMemResourceEx(byte[] data,uint length,IntPtr reserved,out uint count);
  [DllImport("gdi32.dll",ExactSpelling=true)]
  static extern bool RemoveFontMemResourceEx(IntPtr handle);

  static Font Open(string path,bool byFamily){
   string route=byFamily?"private":"file",stage="create";
   Font candidate=null;
   try{
    candidate=byFamily?Font.CreateDynamicFontFromOSFont("NanumSquareRound Regular",16):new Font(path.Replace('\\','/'));
    stage="dynamic";
    if(candidate==null||!candidate.dynamic)throw new InvalidOperationException();
    stage="texture";
    candidate.RequestCharactersInTexture(Probe,16);
    stage="glyph";
    foreach(char c in Probe){
     CharacterInfo info;
     if(!char.IsWhiteSpace(c)&&!candidate.HasCharacter((int)c)&&!candidate.GetCharacterInfo(c,out info,16)){
      stage+=".U+"+((int)c).ToString("X4");
      throw new InvalidOperationException();
     }
    }
    return candidate;
   }catch(Exception error){
    RuntimeDiagnostics.Error("stats.bundled_font."+route+"."+stage,error);
    if(candidate!=null)UnityEngine.Object.Destroy(candidate);
    return null;
   }
  }

  internal static string Load(){
   if(attempted)return loaded;
   attempted=true;
   string path=null,stage="path";
   bool registered=false;
   try{
    string folder=Path.GetDirectoryName(typeof(BundledUIFont).Assembly.Location);
    path=Path.Combine(folder,"fonts","NanumSquareRoundR.ttf");
    if(!File.Exists(path))throw new FileNotFoundException();
    nativeFont=Open(path,false);
    if(nativeFont==null){
     // Keep the private family available for Unity atlas rebuilds until process exit.
     stage="private.add";
     byte[] data=File.ReadAllBytes(path);
     uint count;
     privateFont=AddFontMemResourceEx(data,(uint)data.Length,IntPtr.Zero,out count);
     registered=privateFont!=IntPtr.Zero;
     if(!registered)throw new InvalidOperationException();
     nativeFont=Open(path,true);
     if(nativeFont==null)return null;
    }
    stage="renderer";
    nativeFont.hideFlags=HideFlags.DontUnloadUnusedAsset;
    dynamicFont=NativeUI.New("FairyGUI.DynamicFont");
    NativeUI.Set(dynamicFont,"name",FontKey);
    NativeUI.Set(dynamicFont,"nativeFont",new IObject(nativeFont.Pointer));
    stage="register";
    NativeUI.CallStatic("FairyGUI.FontManager","RegisterFont",dynamicFont,FontKey);
    loaded=FontKey;
    RuntimeDiagnostics.Event("bundled_ui_font_registered",registered?"private":"file");
   }catch(Exception error){RuntimeDiagnostics.Error("stats.bundled_font."+stage,error);}
   finally{
    if(registered&&loaded==null){RemoveFontMemResourceEx(privateFont);privateFont=IntPtr.Zero;}
   }
   return loaded;
  }
 }
}
