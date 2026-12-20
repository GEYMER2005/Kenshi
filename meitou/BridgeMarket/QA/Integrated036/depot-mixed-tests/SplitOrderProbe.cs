using System;
using System.IO;
using System.Numerics;
using System.Linq;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
namespace LivingEconomyBridge.Market;
internal sealed class CatalogReplayProbe(Action<string> log,string save,string work,ulong porter,ulong merchant,bool cold):ITickSystem
{
    const string Kit="209-gamedata.base", Water="1914-gamedata.base";
    int stage;
    long anchor;
    string? last;
    void Note(string s){if(last!=s){last=s;log(s);}}
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_CATALOG_PROBE")) is not {} p ||
          !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          Environment.GetEnvironmentVariable("BRIDGE_CATALOG_PROBE_WORK") is not {} work ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_CATALOG_PORTER"),out var porter) ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_CATALOG_SELLER"),out var seller))return;
        c.AddSystem("catalog-replay-probe",_=>new CatalogReplayProbe(c.Log,p,work,porter,seller,Environment.GetEnvironmentVariable("BRIDGE_CATALOG_COLD")=="1"),SystemAnchor.End);
    }
    void Fail(string s){stage=99;log("QA_CATALOG_END pass=False "+s);}
    public void SlowWorld(World w)
    {
        if(stage>=99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.SystemOf<ScopedCatalogShopPorter>() is not {} shop){Note("QA_CATALOG_WAIT missing controller");return;}
        if(shop.VisibleRows.SingleOrDefault(r=>r.Quote.Item==Kit) is not {Offer:{} ka} k ||
           shop.VisibleRows.SingleOrDefault(r=>r.Quote.Item==Water) is not {Offer:{} wa} a){Note("QA_CATALOG_WAIT missing offers");return;}
        var p=w.LastingIds.Find(new LastingId(porter));
        var m=w.LastingIds.Find(new LastingId(merchant));
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var bi) || w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag}){Note("QA_CATALOG_WAIT select buyer");return;}
        if(!w.Characters.TryResolveNext(p,out var pi) || w.Characters.Cold(pi) is not {IsPlayer:false,Inventory:{} pb} ||
           w.Squads.All.SingleOrDefault(q=>q.Leader==m&&q.Shop is not null) is not {} seller){Note("QA_CATALOG_WAIT native actors");return;}
        long Count(Inventory g,string item)=>NativeFreightRoute.Units(g,item);
        long water=Count(bag,Water),kit=Count(bag,Kit),carried=Count(pb,Kit),money=w.Player.Money,credit=seller.Money;
        CatalogBuyCommand Buy(CatalogUiRow r,CatalogQuote q,int units=1)=>new(buyer,units,r.Offer!.Stock.AtCounter,r.Offer.Stock.AtWarehouse,q){Tick=w.Tick};
        var stamp=Path.Combine(work,"baseline.txt");
        if(!cold && stage==0)
        {
            if(!w.Characters.TryResolveNext(m,out var mi)||Vector3.Distance(w.Characters.Next[bi].Position,w.Characters.Next[mi].Position)>85)
            {Note("QA_CATALOG_WAIT buyer outside trading radius");return;}
            if(ka.Stock.AtCounter!=1||ka.Stock.AtWarehouse!=1||wa.Stock.AtWarehouse!=1||wa.Stock.AtCounter!=0||carried!=0){Fail($"unexpected stock kit={ka.Stock} water={wa.Stock} cargo={carried}");return;}
            shop.Inputs(w,[Buy(a,k.Quote with{Item=Water})]);
            if(w.Player.Money!=money||Count(bag,Kit)!=kit||Count(bag,Water)!=water){Fail("cross-SKU quote accepted");return;}
            shop.Inputs(w,[Buy(k,k.Quote,2)]);
            if(w.Player.Money!=money-5||seller.Money!=credit+5||Count(bag,Kit)!=kit+1||Count(bag,Water)!=water)
            {Fail($"immediate kit purchase not delivered kit={Count(bag,Kit)-kit} debit={money-w.Player.Money} buyer={w.Characters.Next[bi].Position}");return;}
            // The buyer already has a split kit order; a second SKU must not reserve goods or consume money.
            shop.Inputs(w,[Buy(a,a.Quote)]);
            if(w.Player.Money!=money-5 || Count(bag,Water)!=water) {Fail("water charged before handoff");return;}
            File.WriteAllText(stamp,$"{money}|{credit}|{kit}|{water}|{k.Quote.Epoch}");
            log($"QA_CATALOG_IMMEDIATE pass=True kit=1 debit=5 water=0 crossSkuRejected=True oneSkuSplit=1+1");
            anchor=w.Tick;stage=1;return;
        }
        var state=File.ReadAllText(stamp).Split('|'); long b=long.Parse(state[0]),s=long.Parse(state[1]),bk=long.Parse(state[2]),bw=long.Parse(state[3]);
        if(!cold && stage==1)
        {
            if(carried==1 && shop.ActiveTransport is {Item:Kit,Kind:CatalogTransportKind.Order})
            {
                if(money!=b-5||credit!=s+5||kit!=bk+1||water!=bw){Fail("physical pack/fee mismatch");return;}
                log($"QA_CATALOG_COLD_READY cargo={carried} debit={b-money} credit={credit-s}");stage=99;return;
            }
            if(w.Tick>anchor+25000)Fail("no live water pack");
        }
        if(cold && stage==0)
        {
            if(k.Quote.Epoch==Guid.Parse(state[4])){Fail("epoch persisted");return;}
            if(money!=b-5||kit!=bk+1||water!=bw||carried!=1||shop.ActiveTransport is not {Item:Kit,Kind:CatalogTransportKind.Order})
            {Fail($"cold resume mismatch cargo={carried} debit={b-money} kitDelta={kit-bk} waterDelta={water-bw} owner={shop.ActiveTransport}");return;}
            shop.Inputs(w,[Buy(k,k.Quote with{Epoch=Guid.Parse(state[4])})]);
            if(w.Player.Money!=money||Count(bag,Kit)!=kit){Fail("pre-load quote accepted");return;}
            log("QA_CATALOG_COLD_RESUME pass=True owner=kit oldEpochRejected=True");anchor=w.Tick;stage=1;return;
        }
        if(cold && stage==1)
        {
            if(water==bw&&carried==0&&money==b-10&&credit==s+10&&kit==bk+2&&wa.Stock.AtWarehouse==1)
            {stage=99;log("QA_CATALOG_END pass=True kit=2 water=0 debit=10 credit=10 cargo=0 waterStillOnShelf=1");return;}
            if(w.Tick>anchor+25000)Fail($"delivery timeout cargo={carried} debit={b-money} credit={credit-s}");
        }
    }
}
