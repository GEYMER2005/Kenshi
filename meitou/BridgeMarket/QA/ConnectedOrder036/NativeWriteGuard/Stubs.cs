global using System; global using System.IO; global using System.Collections.Generic; global using System.Linq;
namespace Meitou.Modding { public interface IModSaveData {void Read(Stream s);void Write(Stream s);} }
namespace Meitou.Simulation.Saving { public enum CharacterSaveRecord { Stats } }
namespace Meitou.Simulation {
 using Meitou.Simulation.Saving;
 public record struct CharacterId(ulong Value){public static CharacterId None=>new(0);public bool IsNone=>Value==0;}
 public record struct NativeId(ulong Value);
 public sealed class World {
  public Context Settings {get;}=new(); public SeatsCtx Players {get;}=new();
  public StartCtx Start {get;}=new(); public Ids LastingIds {get;}=new(); public Characters Characters {get;}=new();
  public Fields SaveFields {get;}=new();
 }
 public sealed class Context {public object? Server=>null;}
 public sealed class SeatsCtx {public List<int> Seats {get;}=[0];}
 public sealed class StartCtx {public string SaveFolder {get;set;}="";}
 public sealed class Ids {public CharacterId Find(NativeId n)=>new(n.Value);}
 public sealed class Characters {
  public bool TryResolveNext(CharacterId a,out int i){i=1;return !a.IsNone;}
  public bool IsAlive(CharacterId a)=>!a.IsNone;
  public Actor Cold(int i)=>new();
 }
 public sealed class Actor {public bool IsPlayer=>true;public Medical Medical{get;}=new();public NativeId LastingId=>new(7);}
 public sealed class Medical {public bool Dead=>false;public bool HasStatsObject=>true;}
 public sealed class Fields {
  public string? Native;
  public Func<string,bool>? OnSet;
  public Func<string?,string?>? OnGet;
  public int SetCalls;
  public string? String(CharacterId a,CharacterSaveRecord r,string k)=>OnGet is {} f?f(Native):Native;
  public void SetString(CharacterId a,CharacterSaveRecord r,string k,string v){SetCalls++;if(OnSet?.Invoke(v)!=false)Native=v;}
 }
}
