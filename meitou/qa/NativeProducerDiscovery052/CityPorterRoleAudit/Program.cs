using Meitou.Content;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
var install=GameInstall.Open(@"D:\Kenshi-LEB-Test\game");
var db=GameDatabase.Load(LoadOrder.BaseGame(install));
var ai=new AiDatabase(db);
foreach(var (label,townId,ownerId) in new[]{
    ("Eyesocket","964-gamedata.base","1084-gamedata.base"),
    ("Holy Farm","18024-Newwworld.mod","1083-gamedata.base")
}){
    var town=TownData.From(db.Find(townId)!);
    var owner=FactionData.From(db.Find(ownerId)!);
    Console.WriteLine($"TOWN {label} {townId} {ownerId}");
    foreach(var (e,kind) in ResidentHomes.Entries(town,owner).Select(x=>(x,"RESIDENT")).Concat(town.BarSquads.Select(x=>(x,"BAR")))){
        var t=SquadTemplate.From(db.Find(e.Id)!);
        Console.WriteLine($"{kind} {t.Id} {t.Name} count {e.V0}/{e.V1} shop={t.IsTrader} slaves={string.Join(",",t.Slaves.Select(x=>x.Id))} prisoners={string.Join(",",t.Prisoners.Select(x=>x.Id))}");
        foreach(var l in new[]{t.Leader}.Where(x=>x.HasValue).Select(x=>(Link:x!.Value,Role:"Leader"))
            .Concat(t.Squad.Select(x=>(Link:x,Role:"Squad"))).Concat(t.Squad2.Select(x=>(Link:x,Role:"Squad2"))).Concat(t.ChooseFrom.Select(x=>(Link:x,Role:"ChooseFrom")))){
            var r=db.Find(l.Link.Id);if(r!=null)Console.WriteLine($" CHARACTER {l.Role} {l.Link.Id} {r.Name} class={r.GetInt("NPC class",-1)} slave={r.GetInt("slave",-1)}");
        }
        foreach(var package in ai.Packages(t))
            foreach(var role in Enum.GetValues<AiRole>()){
                var goals=package.Package.Goals(role).Select(g=>$"{(int)g.Task.Type}:{g.Task.Type}({g.Start}-{g.End};{g.Weight})").ToArray();
                if(goals.Length!=0)Console.WriteLine($" ROLE {role} {string.Join(",",goals)}");
            }
    }
}
Console.WriteLine($"Native decoder issues={ai.Problems}");
