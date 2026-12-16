-- Finite supply rules engine. NOT wired to Kenshi's vanilla restock/spawn paths.
-- All mutations are atomic, sequence checked, and accounted for by item SID.
local F={}
local function copy(t)
  local seen,nodes={},0
  local function visit(value,depth)
    nodes=nodes+1;assert(nodes<=250000 and depth<=32,'snapshot complexity limit')
    if type(value)~='table'then return value end
    assert(not seen[value],'cyclic snapshot');seen[value]=true
    local out={};for k,v in pairs(value)do
      assert(type(k)=='string'or type(k)=='number','invalid snapshot key')
      out[k]=visit(v,depth+1)
    end
    seen[value]=nil;return out
  end
  return visit(t,0)
end
local function integer(n,label)
  assert(type(n)=='number' and n==n and n>=0 and n<=2147483647 and n==math.floor(n),(label or 'quantity')..' must be a nonnegative integer')
  return n
end
local function id(s)assert(type(s)=='string'and #s>0 and #s<=256,'invalid ID');return s end
local function add(t,k,n)t[k]=(t[k]or 0)+n end
local function items(t)
  assert(type(t)=='table','items required');local total=0
  for sid,n in pairs(t)do id(sid);integer(n);total=total+n end
  assert(total>0,'empty shipment/recipe');return t
end
local Engine={};Engine.__index=Engine
function F.new(world)
  return setmetatable({state={schema=1,world=id(world),phase='bootstrap',clock=0,warehouses={},accounts={},initialMoney=0,initial={},made={},used={},sequences={},caravans={},recipes={},stations={},entities={},audit={}}},Engine)
end
function Engine:checkpoint()return copy(self.state)end
function F.restore(snapshot)
  assert(type(snapshot)=='table'and snapshot.schema==1,'unsupported snapshot')
  local e=setmetatable({state=copy(snapshot)},Engine);e:verify();return e
end
function Engine:warehouse(name,kind,capacity)
  id(name);assert(not self.state.warehouses[name],'duplicate warehouse')
  assert(kind=='city'or kind=='caravan'or kind=='npc'or kind=='player'or kind=='reserve','invalid warehouse kind')
  if capacity~=nil then integer(capacity,'warehouse capacity')end
  self.state.warehouses[name]={kind=kind,stock={},reference={},capacity=capacity}
end
function Engine:seed(name,stock)
  assert(self.state.phase=='bootstrap','initial seeding is closed');items(stock)
  local w=assert(self.state.warehouses[name],'unknown warehouse')
  self:_room(w,stock)
  for sid,n in pairs(stock)do add(w.stock,sid,n);add(w.reference,sid,n);add(self.state.initial,sid,n)end
end
function Engine:finish_bootstrap()assert(self.state.phase=='bootstrap');self.state.phase='live';self:verify()end
function Engine:account(name,money)
  assert(self.state.phase=='bootstrap','initial money issuance closed');id(name);integer(money,'money')
  assert(self.state.accounts[name]==nil,'duplicate money account')
  self.state.accounts[name]=money;self.state.initialMoney=self.state.initialMoney+money
end
function Engine:balance(name,sid)return (assert(self.state.warehouses[name],'unknown warehouse').stock[sid]or 0)end
function Engine:quote(name,sid,base)
  integer(base,'base price');assert(base>0);local w=assert(self.state.warehouses[name],'unknown warehouse')
  local ref=w.reference[sid]or 0;local stock=w.stock[sid]or 0
  local factor=math.max(.7,math.min(1.5,1+.5*(ref-stock)/math.max(10,ref)))
  return math.max(1,math.min(2147483647,math.floor(base*factor+.5+1e-9))),factor
end
-- Successful event numbers must be consecutive per stream. Replays are no-ops.
-- Failed requests do not consume their event number or partially mutate state.
function Engine:atomic(stream,seq,fn)
  id(stream);integer(seq,'event sequence');assert(seq>0)
  local seen=self.state.sequences[stream]or 0
  if seq<=seen then return false,'duplicate' end
  assert(seq==seen+1,'out-of-order event')
  local before=self.state;self.state=copy(before)
  local ok,result=pcall(function()
    assert(self.state.phase=='live','world not initialized');local r=fn();self.state.sequences[stream]=seq
    self.state.audit[#self.state.audit+1]={stream=stream,seq=seq,clock=self.state.clock}
    if #self.state.audit>256 then table.remove(self.state.audit,1)end
    self:verify();return r
  end)
  if not ok then self.state=before;error(result,0)end
  return true,result
end
-- Capacity is measured in item units; a native inventory adapter must map
-- physical slot/weight limits separately. Legacy warehouses may be unbounded.
function Engine:_room(warehouse,incoming,outgoing)
  if warehouse.capacity==nil then return end
  local total=0;for _,n in pairs(warehouse.stock)do total=total+n end
  for _,n in pairs(incoming or{})do total=total+n end
  for _,n in pairs(outgoing or{})do total=total-n end
  assert(total<=warehouse.capacity,'warehouse full; production/delivery paused')
end
function Engine:_move(from,to,stock)
  assert(from~=to,'same warehouse');items(stock)
  local a=assert(self.state.warehouses[from],'unknown source');local b=assert(self.state.warehouses[to],'unknown destination')
  self:_room(b,stock)
  for sid,n in pairs(stock)do assert((a.stock[sid]or 0)>=n,'insufficient '..sid)end
  for sid,n in pairs(stock)do add(a.stock,sid,-n);add(b.stock,sid,n)end
end
function Engine:transfer(stream,seq,from,to,stock,reason)
  assert(reason=='trade'or reason=='theft'or reason=='supply'or reason=='equipment','transfer reason required')
  return self:atomic(stream,seq,function()self:_move(from,to,stock)end)
end
function Engine:trade(stream,seq,seller,buyer,stock,unitPrices)
  return self:atomic(stream,seq,function()
    items(stock);assert(type(unitPrices)=='table','prices required')
    local money=0
    for sid,n in pairs(stock)do local p=integer(unitPrices[sid],'unit price');assert(p>0,'price must be positive');money=money+n*p end
    integer(money,'total price')
    local a=self.state.accounts[seller];local b=self.state.accounts[buyer]
    assert(a~=nil and b~=nil,'money accounts required');assert(b>=money,'buyer cannot afford goods')
    self:_move(seller,buyer,stock);self.state.accounts[seller]=a+money;self.state.accounts[buyer]=b-money
    return {quantity=copy(stock),money=money}
  end)
end
-- Paid cargo purchase: money goes to the existing merchant account while
-- goods leave the actual remaining shipment. Arrival can deliver only the rest.
function Engine:trade_caravan(stream,seq,caravan,merchant,buyer,stock,unitPrices)
  id(merchant);id(buyer);assert(merchant~=buyer,'same money account')
  return self:atomic(stream,seq,function()
    local c=assert(self.state.caravans[caravan],'unknown caravan')
    assert(c.status=='travelling','caravan not travelling')
    if c.merchant then assert(c.merchant==merchant,'wrong caravan merchant')end
    items(stock);assert(type(unitPrices)=='table','prices required')
    local price=0
    for sid,n in pairs(stock)do local p=integer(unitPrices[sid],'unit price');assert(p>0,'price must be positive');price=price+n*p end
    integer(price,'total price')
    local sellerMoney,buyerMoney=self.state.accounts[merchant],self.state.accounts[buyer]
    assert(sellerMoney~=nil and buyerMoney~=nil and buyerMoney>=price,'buyer cannot afford cargo')
    self:_move(c.cargo,buyer,stock)
    self.state.accounts[merchant]=sellerMoney+price;self.state.accounts[buyer]=buyerMoney-price
    return {quantity=copy(stock),money=price,caravan=caravan}
  end)
end
function Engine:consume(stream,seq,from,stock,reason)
  assert(reason=='food'or reason=='healing'or reason=='fuel'or reason=='destruction','consumption reason required')
  return self:atomic(stream,seq,function()
    items(stock);local w=assert(self.state.warehouses[from],'unknown warehouse')
    for sid,n in pairs(stock)do assert((w.stock[sid]or 0)>=n,'insufficient '..sid)end
    for sid,n in pairs(stock)do add(w.stock,sid,-n);add(self.state.used,sid,n)end
  end)
end
function Engine:recipe(name,input,output,duration)
  assert(self.state.phase=='bootstrap','recipe changes require a new world definition');id(name);assert(not self.state.recipes[name],'duplicate recipe')
  items(input);items(output);integer(duration);assert(duration>0,'production takes time')
  self.state.recipes[name]={input=copy(input),output=copy(output),duration=duration}
end
function Engine:station(name,warehouse,recipe,worker)
  assert(self.state.phase=='bootstrap','station changes require a world definition');id(name);id(worker)
  assert(self.state.warehouses[warehouse]and self.state.recipes[recipe],'unknown station dependency');assert(not self.state.stations[name],'duplicate station')
  self.state.stations[name]={warehouse=warehouse,recipe=recipe,worker=worker,nextAt=self.state.clock+self.state.recipes[recipe].duration}
end
function Engine:advance(now)
  integer(now,'world time');assert(now>=self.state.clock,'cannot reverse time');self.state.clock=now
  -- Time passing never creates products, cargo or medicine.
end
function Engine:produce(stream,seq,station)
  return self:atomic(stream,seq,function()
    local s=assert(self.state.stations[station],'unknown station');local recipe=self.state.recipes[s.recipe]
    assert(not(self.state.development and self.state.development.claims[s.worker]),'worker reserved for construction')
    if self.state.productionPolicy=='vanilla-only-v1'then require('production_policy').check_outputs(recipe.output)end
    assert(self.state.clock>=s.nextAt,'production not ready');local w=self.state.warehouses[s.warehouse]
    for sid,n in pairs(recipe.input)do assert((w.stock[sid]or 0)>=n,'missing production input '..sid)end
    self:_room(w,recipe.output,recipe.input)
    for sid,n in pairs(recipe.input)do add(w.stock,sid,-n);add(self.state.used,sid,n)end
    for sid,n in pairs(recipe.output)do add(w.stock,sid,n);add(self.state.made,sid,n)end
    s.nextAt=self.state.clock+recipe.duration
  end)
end
function Engine:dispatch(stream,seq,caravan,origin,destination,cargo,travel,merchant)
  id(caravan);integer(travel);assert(travel>0,'travel must take time')
  return self:atomic(stream,seq,function()
    assert(not self.state.caravans[caravan],'caravan ID already used')
    if merchant then id(merchant);assert(self.state.accounts[merchant]~=nil,'unknown merchant account')end
    assert(self.state.warehouses[destination],'unknown destination')
    local cargoId='cargo:'..caravan;assert(not self.state.warehouses[cargoId],'cargo already exists')
    self:warehouse(cargoId,'caravan');self:_move(origin,cargoId,cargo)
    -- Reference stock belongs to this actual shipment, not an infinite vendor list.
    self.state.warehouses[cargoId].reference=copy(cargo)
    self.state.caravans[caravan]={cargo=cargoId,merchant=merchant,origin=origin,destination=destination,arrivesAt=self.state.clock+travel,status='travelling'}
  end)
end
function Engine:arrive(stream,seq,caravan)
  return self:atomic(stream,seq,function()
    local c=assert(self.state.caravans[caravan],'unknown caravan')
    assert(c.status=='travelling','caravan not travelling');assert(self.state.clock>=c.arrivesAt,'caravan has not arrived')
    local stock=copy(self.state.warehouses[c.cargo].stock);local nonempty=false
    for _,n in pairs(stock)do if n>0 then nonempty=true end end
    if nonempty then self:_move(c.cargo,c.destination,stock)end
    c.status='arrived';return stock
  end)
end
function Engine:strand_caravan(stream,seq,caravan,wreck)
  id(wreck);return self:atomic(stream,seq,function()
    local c=assert(self.state.caravans[caravan],'unknown caravan');assert(c.status=='travelling','caravan not travelling')
    assert(not self.state.warehouses[wreck],'wreck warehouse already exists');self:warehouse(wreck,'reserve')
    local stock=copy(self.state.warehouses[c.cargo].stock);local count=0;for _,n in pairs(stock)do count=count+n end
    if count>0 then self:_move(c.cargo,wreck,stock)end
    c.status='lost';c.wreck=wreck;return stock
  end)
end
function Engine:intercept(stream,seq,caravan,destination,stock,reason)
  assert(reason=='trade'or reason=='theft','cargo interception requires trade/theft')
  return self:atomic(stream,seq,function()
    local c=assert(self.state.caravans[caravan],'unknown caravan');assert(c.status=='travelling','caravan not travelling')
    self:_move(c.cargo,destination,stock)
  end)
end
function Engine:entity(handle,owner,kind)
  assert(self.state.phase=='bootstrap','unproven entity creation rejected');id(handle);id(owner)
  assert(kind=='person','entities are existing people, not stacks of items');assert(not self.state.entities[handle],'duplicate person')
  self.state.entities[handle]={owner=owner,initialOwner=owner,kind=kind,alive=true}
end
function Engine:person_quote(owner,base)
  id(owner);integer(base,'person base price');assert(base>0)
  local initial,current=0,0
  for _,person in pairs(self.state.entities)do
    if (person.initialOwner or person.owner)==owner then initial=initial+1 end
    if person.owner==owner and person.alive then current=current+1 end
  end
  local factor=math.max(.7,math.min(1.5,1+.5*(initial-current)/math.max(10,initial)))
  return math.max(1,math.min(2147483647,math.floor(base*factor+.5+1e-9))),factor
end
function Engine:change_owner(stream,seq,handle,from,to)
  id(to);return self:atomic(stream,seq,function()
    local p=assert(self.state.entities[handle],'unknown person');assert(p.alive and p.owner==from,'invalid ownership')
    p.owner=to
  end)
end
function Engine:trade_person(stream,seq,handle,seller,buyer,price)
  integer(price,'person price');assert(price>0)
  return self:atomic(stream,seq,function()
    local person=assert(self.state.entities[handle],'unknown person')
    assert(person.alive and person.owner==seller,'person is not owned by seller');assert(seller~=buyer,'same owner')
    local a,b=self.state.accounts[seller],self.state.accounts[buyer]
    assert(a~=nil and b~=nil and b>=price,'buyer cannot afford person transfer')
    self.state.accounts[seller]=a+price;self.state.accounts[buyer]=b-price;person.owner=buyer
    return {person=handle,money=price}
  end)
end
function Engine:person_died(stream,seq,handle)
  return self:atomic(stream,seq,function()
    local person=assert(self.state.entities[handle],'unknown person');assert(person.alive,'person already dead')
    person.alive=false
    -- Carried items are not silently destroyed: their inventory must be moved
    -- to a corpse/wreck warehouse by a distinct physical-inventory event.
  end)
end
function Engine:respawn_equipment(stream,seq,reserve,npc,request,cap)
  items(request);integer(cap,'respawn equipment cap')
  return self:atomic(stream,seq,function()
    assert(self.state.warehouses[reserve].kind=='reserve','faction reserve required')
    assert(self.state.warehouses[npc].kind=='npc','NPC inventory required')
    local grant={};local held=0;for _,n in pairs(self.state.warehouses[npc].stock)do held=held+n end
    local left=math.max(0,cap-held)
    local keys={};for sid in pairs(request)do keys[#keys+1]=sid end;table.sort(keys)
    for _,sid in ipairs(keys)do local n=math.min(request[sid],self:balance(reserve,sid),left);grant[sid]=n;left=left-n end
    local total=0;for _,n in pairs(grant)do total=total+n end
    if total>0 then self:_move(reserve,npc,grant)end
    return grant
  end)
end
function Engine:verify()
  local s=self.state;assert(s.schema==1 and (s.phase=='bootstrap'or s.phase=='live'),'invalid state');id(s.world);integer(s.clock)
  assert(s.productionPolicy==nil or s.productionPolicy=='vanilla-only-v1','unsupported production policy')
  local totals={}
  for name,w in pairs(s.warehouses)do
    id(name);assert(w.kind=='city'or w.kind=='caravan'or w.kind=='npc'or w.kind=='player'or w.kind=='reserve','invalid warehouse kind')
    for sid,n in pairs(w.stock)do id(sid);integer(n);add(totals,sid,n)end
    for sid,n in pairs(w.reference)do id(sid);integer(n)end
    if w.capacity~=nil then integer(w.capacity,'warehouse capacity');self:_room(w)end
  end
  local goods={};for _,t in ipairs({totals,s.initial,s.made,s.used})do for sid,n in pairs(t)do id(sid);integer(n);goods[sid]=true end end
  for sid in pairs(goods)do assert((totals[sid]or 0)==(s.initial[sid]or 0)+(s.made[sid]or 0)-(s.used[sid]or 0),'conservation violation: '..sid)end
  for stream,seq in pairs(s.sequences)do id(stream);integer(seq)end
  local money=0;for name,balance in pairs(s.accounts)do id(name);integer(balance,'money balance');money=money+balance end
  assert(money==(s.initialMoney or 0),'currency conservation violation')
  for name,r in pairs(s.recipes)do id(name);items(r.input);items(r.output);integer(r.duration);assert(r.duration>0,'invalid production time')end
  for name,station in pairs(s.stations)do
    id(name);id(station.worker);assert(s.warehouses[station.warehouse]and s.recipes[station.recipe],'invalid station');integer(station.nextAt)
  end
  for _,c in pairs(s.caravans)do
    assert(s.warehouses[c.cargo]and s.warehouses[c.destination],'invalid caravan');integer(c.arrivesAt)
    if c.merchant then id(c.merchant);assert(s.accounts[c.merchant]~=nil,'invalid caravan merchant')end
    if c.status~='travelling'then for _,n in pairs(s.warehouses[c.cargo].stock)do assert(n==0,'settled caravan retains cargo')end end
    assert(c.status=='travelling'or c.status=='arrived'or c.status=='lost','invalid caravan state')
    if c.status=='lost'then assert(s.warehouses[c.wreck],'missing caravan wreck inventory')end
  end
  for handle,p in pairs(s.entities)do id(handle);id(p.owner);if p.initialOwner then id(p.initialOwner)end;assert(p.kind=='person'and type(p.alive)=='boolean','invalid entity')end
  return true
end
F.Engine=Engine
return F
