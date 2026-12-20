// Synthetic controls, not Meitou and not gameplay. Run: node SurveyContracts.mjs
const R=[];
const assert=(ok,label)=>{if(!ok)throw Error(label)};
function test(id,title,work){work();R.push({id,title,pass:true})}
function tx(payee,payer,amount,key,journal){
  if(payee===payer||amount<=0||!Number.isSafeInteger(amount)||journal.has(key)||payer.n<amount||payee.n+amount>2147483647)return false;
  payer.n-=amount;payee.n+=amount;journal.add(key);return true;
}
test(1,"Stale hydrate, empty live stock, wrong authority",()=>{
 const a={scope:"s1:z:b:f:mine",out:1},m=new Map();let courier=0;
 const hydrate=(record,scope)=>{if(record.scope!==scope||m.has(scope))return false;m.set(scope,record.out);return true};
 assert(hydrate(a,a.scope),"first hydrate");courier+=m.get(a.scope);m.set(a.scope,0);
 assert(!hydrate(a,a.scope)&&!hydrate(a,"s2:z:b:f:mine")&&!hydrate(a,"s1:z:b:g:mine"),"no stale reseed");
 const keep=JSON.parse(JSON.stringify({scope:a.scope,out:m.get(a.scope)}));m.clear();
 assert(hydrate(keep,keep.scope)&&m.get(a.scope)+courier===1,"cold balance");
});
test(2,"Exclusive manual interval; no catch-up on overlap, death, or automatic",()=>{
 const allowed=(r)=>!r.auto&&r.alive&&r.authority&&!r.nativeActive&&!r.done;
 assert(allowed({auto:false,alive:true,authority:true,nativeActive:false,done:false}),"one eligible interval");
 for(const bad of [{auto:true},{alive:false},{authority:false},{nativeActive:true},{done:true}])
  assert(!allowed({auto:false,alive:true,authority:true,nativeActive:false,done:false,...bad}),"forbid overlap");
});
test(3,"Three work receipts, intermediate reload, sole assignment and zero purse",()=>{
 const jobs=new Set();const claim=(id)=>jobs.has(id)?false:(jobs.add(id),true);
 assert(claim("npc1")&&!claim("npc1"),"one lease");const a={n:60},b={n:0};let receipts=new Set();
 for(let i=1;i<=3;i++){const key="h:role:shift:"+i;assert(tx(b,a,20,key,receipts),"settle actual modeled receipt");receipts=new Set(JSON.parse(JSON.stringify([...receipts])));assert(!tx(b,a,20,key,receipts),"save replay");}
 assert(!tx(b,a,20,"new",receipts)&&a.n===0&&b.n===60,"bounded purse");
});
test(4,"A final material must arrive and be consumed, not just promised",()=>{
 let atSite=2, store=0, cargo=1;const built=()=>atSite===3;
 assert(!built(),"2/3");store+=cargo;cargo=0;assert(!built(),"warehouse receipt is not build");
 atSite+=store;store=0;assert(built()&&atSite+store+cargo===3,"resource conserved");
});
test(5,"Real stages represented as disjoint locations; no output with missing input",()=>{
 const q={rock:1,carrier:0,input:0,parts:0};const move=(a,b)=>{if(!q[a])return false;q[a]--;q[b]++;return true};
 assert(!move("input","parts"),"missing recipe input");
 assert(move("rock","carrier")&&move("carrier","input"),"custody");assert(move("input","parts")&&!move("input","parts"),"one modeled conversion");
 assert(Object.values(q).reduce((a,b)=>a+b,0)===1,"one unit tracked; this unit ratio is synthetic");
});
test(6,"40 town stock, 100 held for contributor, return 30, no order after approval",()=>{
 const c={town:40,pending:100,reserve:0};const sale=()=>c.town-c.reserve;
 const retrieve=(n)=>n<=c.pending?(c.pending-=n,true):false;
 assert(sale()===40&&!retrieve(101)&&retrieve(30)&&sale()===40,"rights separate");
 c.town+=c.pending;c.pending=0;assert(c.town===110&&Math.max(0,100-sale())===0,"no speculative restock");
});
test(7,"3+2: refusal, sole reserve, persisted custody, payment on handoff",()=>{
 const start=()=>({counter:3,depot:2,wallet:5,paid:0,hand:0,held:false,hauled:0});
 function immediate(x){x.wallet-=3;x.paid+=3;x.hand+=3;x.counter-=3}
 function yes(x){if(x.held||x.depot!==2||x.wallet<2)return false;x.held=true;return true}
 const decline=start();immediate(decline);assert(decline.hand===3&&decline.paid===3&&decline.depot===2,"decline preserves immediate deal");
 let x=start();immediate(x);assert(yes(x)&&!yes(x),"one reservation");
 x=JSON.parse(JSON.stringify(x));x.depot-=2;x.hauled=2;
 assert(x.paid===3,"nothing debited for transit");x.hand+=x.hauled;x.wallet-=2;x.paid+=2;x.hauled=0;
 assert(x.hand===5&&x.paid===5&&x.wallet===0&&!yes(x),"final receipt");
});
test(8,"Unavailable is not dead; vacancy does not inherit physical cargo",()=>{
 function role(event,r){return event.kind==="death"&&event.id===r.holder&&event.verified?{...r,holder:null}:r}
 let r={holder:"npc1",funds:77,orders:2};const body={cargo:1};
 for(const kind of ["far","cage","sleep","noId"])assert(role({kind,id:"npc1",verified:true},r).holder==="npc1","not a replacement");
 r=role({kind:"death",id:"npc1",verified:true},r);
 const next={cargo:0};assert(r.holder===null&&body.cargo===1&&next.cargo===0&&r.funds===77&&r.orders===2,"role and property separate");
});
test(9,"Market choice shifts; refuse loss and duplicate settlement",()=>{
 const choose=(stock,ms,cap)=>ms.map(m=>({...m,profit:Math.min(stock,cap,m.need)*(m.price-3)-m.path})).filter(m=>m.profit>0).sort((a,b)=>b.profit-a.profit)[0]?.id;
 assert(choose(2,[{id:"A",need:2,price:8,path:2},{id:"B",need:0,price:9,path:2}],2)==="A","initial");
 assert(choose(2,[{id:"A",need:0,price:8,path:2},{id:"B",need:2,price:9,path:2}],2)==="B","deficit reversed");
 assert(!choose(2,[{id:"B",need:2,price:2,path:1}],2),"unsellable");
 const a={n:9},b={n:3},s=new Set();assert(tx(b,a,6,"lot",s)&&!tx(b,a,6,"lot",s)&&a.n+b.n===12,"native cash conservation target");
});
test(10,"Identical town: cheap import, pricey chronic deficit, no cash, no plot",()=>{
 const decide=(c)=>c.purse<c.import&&(!c.plot||!c.worker||c.purse<c.build)?"wait":c.chronic&&c.plot&&c.worker&&c.purse>=c.build&&c.import>c.build?"build":c.purse>=c.import?"buy":"wait";
 const c={purse:100,import:20,build:60,plot:true,worker:true,chronic:true};
 assert(decide(c)==="buy"&&decide({...c,import:80})==="build"&&decide({...c,purse:0})==="wait"&&decide({...c,import:80,plot:false})==="buy","independent decision axes");
});
test(11,"Evidence gate separates in-game consumption from behavior",()=>{
 const supports=(r)=>r.realGoods&&r.consume&&r.phaseObserved&&r.matchedControl&&r.behaviorChanged;
 assert(!supports({realGoods:true,consume:true,phaseObserved:true,matchedControl:true,behaviorChanged:false}),"consumption is insufficient");
 assert(!supports({realGoods:true,consume:true,phaseObserved:true,matchedControl:false,behaviorChanged:true}),"do not claim effect from uncontrolled phase");
});
test(12,"Initial grant scope, no reload grant, equal ledgers",()=>{
 const known=new Set(); const birth=(key,kind)=>{if(kind!=="first"||known.has(key))return 0;known.add(key);return 8};
 assert(birth("w/site/vendor","first")===8&&birth("w/site/vendor","reload")===0&&birth("w/site/vendor","turnover")===0&&birth("w/site/vendor","first")===0,"strict birth");
 const a={n:20},b={n:11};assert(tx(a,b,5,"sale",new Set())&&a.n+b.n===31,"trade not emission");
});
test(13,"Benchmark stop rules, headless != FPS",()=>{
 const threshold=(r)=>r.duplicate||r.negative||!r.sameScene||r.repeat<3;
 assert(threshold({sameScene:true,repeat:3,duplicate:true})&&!threshold({sameScene:true,repeat:3}),"stop on invariant failure");
 const fps=(r)=>r.graphics?r.frameMs:null;assert(fps({graphics:false,frameMs:12})===null,"headless not graphical");
});
console.log(JSON.stringify({kind:"synthetic_model_only",checks:R.length,results:R}));
