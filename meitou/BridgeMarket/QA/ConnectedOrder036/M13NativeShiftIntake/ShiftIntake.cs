using System;
using System.Collections.Generic;

internal sealed record Binding(object World,object Cold,object Home,object Site,object Recipe,object OutputGrid,object DestinationGrid,string Actor,string Hand,string HomeKey,string SiteKey,string RecipeKey,
  string InputVariant,string OutputVariant,int InputsPerOutput);
internal sealed record Scope(Binding Bound,long Tick,bool Active,bool NaturallyAssigned,bool Forced,bool Competitor);
internal sealed record Flow(string InputVariant,int InputsBefore,int InputsAfter,string OutputVariant,int OutputBefore,int OutputAfter,object OutputGrid,object Lot);
internal sealed record Handoff(string Variant,object Lot,object Source,object Destination,int SourceBefore,int SourceAfter,int DestinationBefore,int DestinationAfter);
internal sealed class ShiftIntake(Binding expected)
{
  enum Stage{Ready,Bed,Awake,Working,Produced,Closed}
  Stage state;
  long last=-1,bed=-1;
  object? lot;
  readonly HashSet<object> credited=new(ReferenceEqualityComparer.Instance);
  public int IndependentlyCompleted{get;private set;}
  public bool Closed=>state==Stage.Closed;
  public bool ReadyForThree=>!Closed&&IndependentlyCompleted>=3;
  static bool R(object a,object b)=>ReferenceEquals(a,b);
  bool Same(Binding a)=>R(expected.World,a.World)&&R(expected.Cold,a.Cold)&&R(expected.Home,a.Home)&&R(expected.Site,a.Site)&&R(expected.Recipe,a.Recipe)&&R(expected.OutputGrid,a.OutputGrid)&&R(expected.DestinationGrid,a.DestinationGrid)
    &&expected.Actor==a.Actor&&expected.Hand==a.Hand&&expected.HomeKey==a.HomeKey&&expected.SiteKey==a.SiteKey&&expected.RecipeKey==a.RecipeKey
    &&expected.InputVariant==a.InputVariant&&expected.OutputVariant==a.OutputVariant&&expected.InputsPerOutput==a.InputsPerOutput;
  bool Valid()=>expected.World is not null&&expected.Cold is not null&&expected.Home is not null&&expected.Site is not null&&expected.Recipe is not null&&expected.OutputGrid is not null&&expected.DestinationGrid is not null&&!R(expected.OutputGrid,expected.DestinationGrid)&&expected.InputsPerOutput>0
    &&!string.IsNullOrWhiteSpace(expected.Actor)&&!string.IsNullOrWhiteSpace(expected.Hand)&&!string.IsNullOrWhiteSpace(expected.HomeKey)&&!string.IsNullOrWhiteSpace(expected.SiteKey)
    &&!string.IsNullOrWhiteSpace(expected.RecipeKey)&&!string.IsNullOrWhiteSpace(expected.InputVariant)&&!string.IsNullOrWhiteSpace(expected.OutputVariant);
  public bool Close(){state=Stage.Closed;lot=null;return false;}
  bool Accept(Scope s)=>!Closed&&s.Tick>last&&s.Active&&s.NaturallyAssigned&&!s.Forced&&!s.Competitor&&Valid()&&Same(s.Bound);
  bool Advance(Scope s,Stage to){last=s.Tick;state=to;return true;}
  // External native adapter must feed scope observations, not only its hand-picked transitions.
  public bool Monitor(Scope s)=>Accept(s)?Advance(s,state):Close();
  public bool Bed(Scope s,bool exactBed,bool nativeAsleep)=>Accept(s)&&state==Stage.Ready&&exactBed&&nativeAsleep
    ?Begin(s):Close();
  bool Begin(Scope s){bed=s.Tick;return Advance(s,Stage.Bed);}
  public bool Awake(Scope s,bool nativeAwake,bool leftExactBed)=>Accept(s)&&state==Stage.Bed&&s.Tick>bed&&nativeAwake&&leftExactBed
    ?Advance(s,Stage.Awake):Close();
  public bool Work(Scope s,bool nativeOperating,bool exactSiteAndRecipe,bool exactSingleOperator)=>Accept(s)&&state is (Stage.Awake or Stage.Working)
    &&nativeOperating&&exactSiteAndRecipe&&exactSingleOperator?Advance(s,Stage.Working):Close();
  // This guard only joins observations. It assumes consecutive pre/post native snapshots
  // with no actor/recipe/stock substitution and a genuine lot reference, as implemented by a future adapter.
  public bool Output(Scope s,Scope before,Flow f,bool nativeOperateThroughout,bool uniqueExactLot)=>Accept(s)&&state is Stage.Working&&
    before.Tick==last&&s.Tick==before.Tick+1&&before.Active&&before.NaturallyAssigned&&!before.Forced&&!before.Competitor&&Same(before.Bound)
    &&R(expected.OutputGrid,f.OutputGrid)&&nativeOperateThroughout&&uniqueExactLot&&f.Lot is not null&&!credited.Contains(f.Lot)&&f.InputVariant==expected.InputVariant&&f.OutputVariant==expected.OutputVariant
    &&f.InputsBefore>=0&&f.InputsAfter>=0&&(long)f.InputsBefore-f.InputsAfter==expected.InputsPerOutput&&
    f.OutputBefore>=0&&f.OutputAfter>=0&&(long)f.OutputAfter-f.OutputBefore==1&&f.OutputBefore==0
    ?Produced(s,f.Lot):Close();
  bool Produced(Scope s,object output){lot=output;return Advance(s,Stage.Produced);}
  public bool Deliver(Scope s,Scope before,Handoff f,bool exactTransferAndUniqueLot)=>
    Accept(s)&&state==Stage.Produced&&before.Tick==last&&s.Tick==before.Tick+1&&before.Active&&before.NaturallyAssigned&&!before.Forced&&!before.Competitor&&Same(before.Bound)&&
    exactTransferAndUniqueLot&&lot is not null&&R(lot,f.Lot)&&f.Variant==expected.OutputVariant&&
    f.Source is not null&&f.Destination is not null&&R(f.Source,expected.OutputGrid)&&R(f.Destination,expected.DestinationGrid)&&!R(f.Source,f.Destination)
    &&f.SourceBefore==1&&f.SourceAfter==0&&f.DestinationBefore==0&&f.DestinationAfter==1
    ?Complete(s,lot):Close();
  bool Complete(Scope s,object output){if(!credited.Add(output))return Close();IndependentlyCompleted++;lot=null;return Advance(s,Stage.Ready);}
}
