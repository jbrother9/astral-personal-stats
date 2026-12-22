using System;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using System.Collections.Generic;
namespace AstralPersonalMod {
 // Generated observations only. Names and icons always come from the local live catalogue.
 internal static class PropertyBindingSeed {
  internal static Dictionary<int,string> Validate(string json,string gameVersion,IEnumerable<KeyValuePair<int,int>> definitions,IDictionary<int,string> observed){
   var empty=new Dictionary<int,string>();
   try{
    using var doc=JsonDocument.Parse(json);var root=doc.RootElement;
    if(root.GetProperty("schema").GetInt32()!=1||root.GetProperty("source").GetString()!="runtime_observed_property_bindings"||!root.GetProperty("complete").GetBoolean()||root.GetProperty("game_version").GetString()!=gameVersion)return empty;
    if(root.GetProperty("validation").GetString()!="exact_game_version_and_buff_definition_fingerprint")return empty;
    string provenance=root.GetProperty("source_catalog_sha256").GetString();if(provenance==null||provenance.Length!=64)return empty;
    foreach(char c in provenance)if(!Uri.IsHexDigit(c))return empty;
    var sorted=new SortedDictionary<int,int>();foreach(var pair in definitions)sorted.Add(pair.Key,pair.Value);
    var text=new StringBuilder();foreach(var pair in sorted)text.Append(pair.Key).Append(':').Append(pair.Value).Append('\n');
    string fingerprint=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    if(!string.Equals(fingerprint,root.GetProperty("buff_definition_sha256").GetString(),StringComparison.OrdinalIgnoreCase))return empty;
    var allowed=new HashSet<string>{"CureCount","SalaryCount","MarkCount","CounterCount","ModifyNum","UniqueNum","CrimeNum","EnergyNum"};
    var seen=new HashSet<string>();var result=new Dictionary<int,string>();
    foreach(var row in root.GetProperty("bindings").EnumerateArray()){
     int id=row.GetProperty("id").GetInt32();string key=row.GetProperty("property_key").GetString();
     if(id<=0||!sorted.ContainsKey(id)||key==null||!allowed.Contains(key)||!seen.Add(key)||result.ContainsKey(id))return empty;
     result.Add(id,key);
    }
    if(result.Count!=allowed.Count)return empty;
    // A live observation overrides the corresponding seed entry, even if its ID changed.
    var overrides=new HashSet<string>();if(observed!=null)foreach(var pair in observed)overrides.Add(pair.Value);
    var selected=new Dictionary<int,string>();foreach(var pair in result)if(!overrides.Contains(pair.Value)&&(observed==null||!observed.ContainsKey(pair.Key)))selected.Add(pair.Key,pair.Value);
    return selected;
   }catch(Exception){return empty;}
  }
 }
}
