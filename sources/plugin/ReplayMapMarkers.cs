using System;
using System.Collections.Generic;
namespace AstralPersonalMod {
 internal static class ReplayMapMarkers {
  internal static Tuple<float,float> Place(int node,Dictionary<int,Tuple<float,float>> nodes,List<Tuple<float,float>> used){
   var point=nodes[node];float best=float.MaxValue,bx=0,by=0;
   float[,] offsets={{0,-23},{17,-13},{-17,-13},{17,13},{-17,13},{0,23},{0,-12},{0,0}};
   for(int i=0;i<offsets.GetLength(0);i++){
    float x=Math.Max(2,Math.Min(634,point.Item1+offsets[i,0]-9)),y=Math.Max(77,Math.Min(356,point.Item2+offsets[i,1]-11));
    float cost=i*.01f+(Math.Abs(x+9-point.Item1)+Math.Abs(y+11-point.Item2))*.015f;
    foreach(var other in nodes){float area=Overlap(x,y,18,22,other.Value.Item1-9,other.Value.Item2-9,18,18);cost+=area*(other.Key==node?1:10);}
    foreach(var other in used)cost+=Overlap(x,y,18,22,other.Item1,other.Item2,18,22)*12;
    if(cost<best){best=cost;bx=x;by=y;}
   }
   var result=Tuple.Create(bx,by);used.Add(result);return result;
  }
  static float Overlap(float x,float y,float w,float h,float a,float b,float c,float d){return Math.Max(0,Math.Min(x+w,a+c)-Math.Max(x,a))*Math.Max(0,Math.Min(y+h,b+d)-Math.Max(y,b));}
 }
}
