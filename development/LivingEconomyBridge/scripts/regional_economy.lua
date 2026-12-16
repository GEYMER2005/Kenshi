-- Deterministic offline city authority. Native materialization is a separate,
-- receipt-checked handoff, never implied by this model's arithmetic.
local Codec=require('state_codec');local Policy=require('production_policy')
local R={};R.__index=R
local function copy(t)return Codec.decode(Codec.encode(t))end
local function number(n)assert(type(n)=='number'and n==n and n>=0 and n<1e10,'invalid regional number');return n end
local function integer(n)number(n);assert(n==math.floor(n),'whole units required');return n end
local function coordinate(n)assert(type(n)=='number'and n==n and math.abs(n)<1e10,'invalid coordinate');return n end
local function id(s)assert(type(s)=='string'and #s>0 and #s<=256,'invalid regional ID');return s end
local function keys(t)local a={};for k in pairs(t)do a[#a+1]=k end;table.sort(a);return a end
local function add(t,k,n)t[k]=(t[k]or 0)+n end
local function goods(t)for sid,n in pairs(t)do id(sid);integer(n)end end
local function units(t)local n=0;for _,v in pairs(t)do n=n+v end;return n end
local function room(c)return c.capacity-units(c.stock)end
function R.new()return setmetatable({state={schema=1,clock=0,cities={},shipments={},next=1,initial={},made={},used={},nativeIn={},nativeOut={},moneyInitial=0,history={},links={},restrictRoutes=false}},R)end
function R:atomic(fn)
 local old=self.state;self.state=copy(old);local ok,result=pcall(function()local value=fn();self:verify();return value end)
 if not ok then self.state=old;error(result,0)end;return result
end
function R:register(name,spec)
 return self:atomic(function()
  id(name);assert(not self.state.cities[name],'city already registered')
  local count=0;for _ in pairs(self.state.cities)do count=count+1 end;assert(count<1024,'regional city limit')
  local c=copy(spec);goods(c.stock);integer(c.capacity);integer(c.population);integer(c.basePopulation);assert(c.basePopulation>0,'baseline population required');integer(c.cash)
  c.limits=c.limits or{};goods(c.limits);c.recipes=c.recipes or{};c.demand=c.demand or{};c.prices=c.prices or{};c.consumption=c.consumption or{};c.consumptionCredit={};c.online=false;c.revision=0
  for _,recipe in pairs(c.recipes)do
   goods(recipe.input);goods(recipe.output);Policy.check_outputs(recipe.output);number(recipe.rate);assert(recipe.rate>0,'rate required');integer(recipe.workers);assert(recipe.workers>0 and units(recipe.output)>0,'machine and workers required');recipe.credit=0
  end
  goods(c.demand);for _,price in pairs(c.prices)do integer(price);assert(price>0,'positive prices required')end
  for sid,rate in pairs(c.consumption)do id(sid);number(rate)end
  self.state.cities[name]=c;self.state.moneyInitial=self.state.moneyInitial+c.cash
  for sid,n in pairs(c.stock)do add(self.state.initial,sid,n)end
 end)
end
function R:population(city,n)return self:atomic(function()self.state.cities[city].population=integer(n)end)end
function R:quote(city,sid,path)
 local c=assert(self.state.cities[city]);local base=c.prices[sid];if not base then return end
 path=path or{};if path[sid]then return base end;path[sid]=true
 local cheapest
 for _,recipe in pairs(c.recipes)do local out=recipe.output[sid]
  if out and out>0 then
   local cost=0;local complete=true
   for input,n in pairs(recipe.input)do local price=self:quote(city,input,path);if not price then complete=false;break end;cost=cost+price*n end
   if complete and cost>0 then local value=cost/out*1.05;if not cheapest or value<cheapest then cheapest=value end end
  end
 end
 path[sid]=nil
 if cheapest then base=math.max(base,math.ceil(cheapest))end
 local wanted=math.max(1,c.demand[sid]or 1);local factor=math.max(.5,math.min(5,1+(wanted-(c.stock[sid]or 0))/wanted))
 return math.max(1,math.min(2147483647,math.floor(base*factor+.5)))
end
function R:set_links(links,restrict)
 return self:atomic(function()
  local edges=0
  for origin,destinations in pairs(links)do id(origin);assert(type(destinations)=='table','invalid regional links');for destination,hours in pairs(destinations)do id(destination);number(hours);assert(hours>=.25,'invalid regional travel');edges=edges+1 end end
  assert(edges<=4096 and type(restrict)=='boolean','regional graph limit');self.state.links=copy(links);self.state.restrictRoutes=restrict;self.routeCache={}
 end)
end
function R:route_time(origin,destination)
 local source,target=assert(self.state.cities[origin]),assert(self.state.cities[destination])
 local a,b=source.nativeCity or origin,target.nativeCity or destination
 if a==b then return .25 end
 self.routeCache=self.routeCache or{};local key=a..'|'..b
 if self.routeCache[key]~=nil then return self.routeCache[key]or nil end
 local distance,visited={[a]=0},{}
 while true do
  local node,best
  for name,value in pairs(distance)do if not visited[name]and(not best or value<best or(value==best and name<node))then node=name;best=value end end
  if not node then break end;if node==b then self.routeCache[key]=best;return best end
  visited[node]=true
  for nextNode,hours in pairs(self.state.links[node]or{})do local value=best+hours;if not distance[nextNode]or value<distance[nextNode]then distance[nextNode]=value end end
 end
 if not self.state.restrictRoutes then local dx,dz=source.position.x-target.position.x,source.position.z-target.position.z;local hours=math.max(.25,math.sqrt(dx*dx+dz*dz)/1000);self.routeCache[key]=hours;return hours end
 self.routeCache[key]=false;return nil
end
function R:send(origin,destination,sid,amount,travel)
 local routeKeys=keys(self.state.shipments)
 if #routeKeys>=512 then for _,key in ipairs(routeKeys)do if self.state.shipments[key].status=='arrived'then self.state.shipments[key]=nil;break end end end
 if #keys(self.state.shipments)>=512 then return nil,'regional_shipment_limit'end
 local a,b=assert(self.state.cities[origin]),assert(self.state.cities[destination]);assert(origin~=destination and not a.online and not b.online and not a.materializing and not b.materializing and not a.suspended and not b.suspended,'offline endpoints required')
 assert(Policy.allows(sid),'new mod goods excluded');if self.state.restrictRoutes then local known=self:route_time(origin,destination);assert(known and travel>=known,'regional route is not proven')end;integer(amount);assert(amount>0 and amount<=32,'shipment batch required');number(travel);assert(travel>=.25,'travel required')
 local price=assert(self:quote(origin,sid),'supplier price unavailable');local money=amount*price
 assert((a.stock[sid]or 0)>=amount and b.cash>=money,'goods or money missing')
 local name='regional-'..self.state.next;self.state.next=self.state.next+1
 a.stock[sid]=a.stock[sid]-amount;b.cash=b.cash-money
 self.state.shipments[name]={origin=origin,destination=destination,sid=sid,quantity=amount,paid=money,unitPrice=price,arrivesAt=self.state.clock+travel,status='travelling'}
 return name
end
function R:dispatch(...)local args={...};return self:atomic(function()return self:send(unpack(args))end)end
function R:intercept(shipment,city,amount)
 return self:atomic(function()
  local r=assert(self.state.shipments[shipment]);assert(r.status=='travelling','shipment already settled');integer(amount);assert(amount>0 and amount<=r.quantity,'cargo unavailable')
  local receiver=assert(self.state.cities[city]);assert(not receiver.online and room(receiver)>=amount,'receiver unavailable')
  r.quantity=r.quantity-amount;add(receiver.stock,r.sid,amount)
  -- Buyer receives a proportional refund for undelivered stolen goods.
  local refund=amount*r.unitPrice;r.paid=r.paid-refund;self.state.cities[r.destination].cash=self.state.cities[r.destination].cash+refund
 end)
end
local function produce(self,c,dt)
 local required=0;for _,r in pairs(c.recipes)do required=required+r.workers end
 local factor=math.min(1,c.population/c.basePopulation,required>0 and c.population/required or 0)
 for _,name in ipairs(keys(c.recipes))do
  local r=c.recipes[name];local available=true
  for sid,n in pairs(r.input)do if(c.stock[sid]or 0)<n then available=false end end
  local net=units(r.output)-units(r.input);local outputRoom=true
  for sid,n in pairs(r.output)do if c.limits[sid]~=nil and(c.stock[sid]or 0)+n-(r.input[sid]or 0)>c.limits[sid]then outputRoom=false end end
  if r.available==false then r.status='disabled';r.credit=math.min(r.credit,.999999)
  elseif not available then r.status='missing_inputs';r.credit=math.min(r.credit,.999999)
  elseif not outputRoom or net>room(c)then r.status='full';r.credit=math.min(r.credit,.999999)
  elseif factor<=0 then r.status='no_workers';r.credit=math.min(r.credit,.999999)
  else
   r.status='working';r.credit=math.min(64,r.credit+dt*r.rate*factor)
   while r.credit+1e-9>=1 do
    local fits=net<=room(c);for sid,n in pairs(r.output)do if c.limits[sid]~=nil and(c.stock[sid]or 0)+n-(r.input[sid]or 0)>c.limits[sid]then fits=false end end;for sid,n in pairs(r.input)do if(c.stock[sid]or 0)<n then fits=false end end
    if not fits then r.credit=math.min(r.credit,.999999);break end
    for sid,n in pairs(r.input)do add(c.stock,sid,-n);add(self.state.used,sid,n)end
    for sid,n in pairs(r.output)do add(c.stock,sid,n);add(self.state.made,sid,n)end
    r.credit=math.max(0,r.credit-1);c.revision=c.revision+1
   end
  end
 end
 for sid,rate in pairs(c.consumption)do
  local credit=(c.consumptionCredit[sid]or 0)+dt*rate*c.population
  local amount=math.min(c.stock[sid]or 0,math.floor(credit));if amount>0 then add(c.stock,sid,-amount);add(self.state.used,sid,amount)end
  c.consumptionCredit[sid]=credit-math.floor(credit)
 end
end
function R:step(dt)
 self.state.clock=self.state.clock+dt
 for _,name in ipairs(keys(self.state.cities))do local c=self.state.cities[name];if not c.online and not c.materializing and not c.suspended then produce(self,c,dt)end end
 for _,name in ipairs(keys(self.state.shipments))do local r=self.state.shipments[name]
  if r.status=='travelling'and not self.state.cities[r.origin].suspended and not self.state.cities[r.origin].materializing and r.arrivesAt<=self.state.clock then
   local destination=self.state.cities[r.destination]
   if not destination.online and not destination.materializing and not destination.suspended and room(destination)>=r.quantity and(destination.limits[r.sid]==nil or(destination.stock[r.sid]or 0)+r.quantity<=destination.limits[r.sid])then
    add(destination.stock,r.sid,r.quantity);self.state.cities[r.origin].cash=self.state.cities[r.origin].cash+r.paid
    r.delivered=r.quantity;r.quantity=0;r.paid=0;r.status='arrived'
   end
  end
 end
 -- One supplier per shortage; account for cargo already travelling.
 for _,destination in ipairs(keys(self.state.cities))do local target=self.state.cities[destination]
  if not target.online and not target.materializing and not target.suspended then for _,sid in ipairs(keys(target.demand))do
   local incoming=0;for _,r in pairs(self.state.shipments)do if r.status=='travelling'and r.destination==destination and r.sid==sid then incoming=incoming+r.quantity end end
   local need=math.max(0,target.demand[sid]-(target.stock[sid]or 0)-incoming)
   if need>0 and Policy.allows(sid)then
    local suppliers={}
    for _,origin in ipairs(keys(self.state.cities))do local source=self.state.cities[origin]
     local price=self:quote(origin,sid);local surplus=(source.stock[sid]or 0)-(source.demand[sid]or 0)
     if origin~=destination and not source.online and not source.materializing and not source.suspended and surplus>0 and price then
      local travel=self:route_time(origin,destination)
      if travel then suppliers[#suppliers+1]={origin=origin,price=price,travel=travel,surplus=surplus,cost=price+travel}end
     end
    end
    table.sort(suppliers,function(a,b)if a.cost~=b.cost then return a.cost<b.cost end;return a.origin<b.origin end)
    for _,s in ipairs(suppliers)do
     local n=math.min(32,need,s.surplus,math.floor(target.cash/s.price),math.max(0,room(target)-incoming),math.max(0,(target.limits[sid]or 2147483647)-(target.stock[sid]or 0)-incoming))
     if n>0 then self:send(s.origin,destination,sid,n,s.travel);break end
    end
   end
  end end
 end
end
function R:advance(now)
 number(now);assert(now>=self.state.clock,'regional time reversed')
 self.routeCache={}
 return self:atomic(function()
  local steps=0
  while self.state.clock+.0000001<now and steps<96 do self:step(math.min(.25,now-self.state.clock));steps=steps+1 end
  return{steps=steps,remaining=math.max(0,now-self.state.clock)}
 end)
end
function R:handoff(city)
 return self:atomic(function()
  local c=assert(self.state.cities[city]);assert(not c.online,'city already handed to native engine')
  c.online=true;return{city=city,revision=c.revision,stock=copy(c.stock),population=c.population}
 end)
end
function R:resume(city,receipt)
 return self:atomic(function()
  local c=assert(self.state.cities[city]);assert(c.online and receipt.city==city and receipt.revision==c.revision and receipt.nativeVerified==true,'native receipt required')
  goods(receipt.stock);integer(receipt.population)
  -- Native changes require separate attributed accounting, never a blind overwrite.
  for sid,n in pairs(c.stock)do assert((receipt.stock[sid]or 0)==n,'unattributed native stock change')end
  for sid,n in pairs(receipt.stock)do assert((c.stock[sid]or 0)==n,'unattributed native stock change')end
  c.population=receipt.population;c.online=false
 end)
end
-- Loaded-engine changes are observed, not credited as our own production.
function R:observe_native(city,receipt)
 return self:atomic(function()
  local c=assert(self.state.cities[city]);assert(c.online and receipt.nativeVerified==true,'native authority required');goods(receipt.stock);integer(receipt.population)
  assert(units(receipt.stock)<=c.capacity,'native stock exceeds regional capacity')
  local all={};for sid in pairs(c.stock)do all[sid]=true end;for sid in pairs(receipt.stock)do all[sid]=true end
  for sid in pairs(all)do local delta=(receipt.stock[sid]or 0)-(c.stock[sid]or 0)
   if delta>0 then add(self.state.nativeIn,sid,delta)elseif delta<0 then add(self.state.nativeOut,sid,-delta)end
  end
  c.stock=copy(receipt.stock);c.population=receipt.population;c.basePopulation=math.max(c.basePopulation,receipt.population);c.revision=c.revision+1
 end)
end
function R:prepare_native_arrivals(city)
 return self:atomic(function()
  local c=assert(self.state.cities[city]);if not c.online or c.suspended then return 0 end
  local delivered=0
  for _,name in ipairs(keys(self.state.shipments))do local r=self.state.shipments[name]
   if r.status=='travelling'and not self.state.cities[r.origin].suspended and not self.state.cities[r.origin].materializing and r.destination==city and r.arrivesAt<=self.state.clock and room(c)>=r.quantity and(c.limits[r.sid]==nil or(c.stock[r.sid]or 0)+r.quantity<=c.limits[r.sid])then
    add(c.stock,r.sid,r.quantity);r.delivered=r.quantity;r.quantity=0;r.status='materializing';delivered=delivered+1;c.revision=c.revision+1
   end
  end
  if delivered>0 then c.online=false;c.materializing=true end
  return delivered
 end)
end
function R:apply_materialization(city,receipt)
 return self:atomic(function()
  local c=assert(self.state.cities[city]);assert(not c.online and receipt.nativeVerified==true and receipt.revision==c.revision,'materialization receipt required');goods(receipt.stock)
  for sid,n in pairs(c.stock)do assert((receipt.stock[sid]or 0)==n,'materialization mismatch')end
  for sid,n in pairs(receipt.stock)do assert((c.stock[sid]or 0)==n,'materialization mismatch')end
  c.online=true;c.materializing=false
  for _,r in pairs(self.state.shipments)do if r.status=='materializing'and r.destination==city then
   self.state.cities[r.origin].cash=self.state.cities[r.origin].cash+r.paid;r.paid=0;r.status='arrived'
  end end
 end)
end
function R:verify()
 local s=self.state;local edgeCount=0;for origin,links in pairs(s.links or{})do id(origin);assert(type(links)=='table','invalid regional graph');for destination,hours in pairs(links)do id(destination);number(hours);assert(hours>=.25,'invalid regional edge');edgeCount=edgeCount+1 end end;assert(edgeCount<=4096,'regional edge limit');assert(type(s.links)=='table'and type(s.restrictRoutes)=='boolean','invalid regional route policy');assert(s.schema==1,'invalid regional schema');number(s.clock);integer(s.next);local total={};local cash=0
 for city,c in pairs(s.cities)do
  id(city);goods(c.stock);goods(c.limits or{});integer(c.capacity);assert(room(c)>=0,'regional warehouse overflow');integer(c.cash);cash=cash+c.cash;integer(c.population);integer(c.basePopulation);assert(c.basePopulation>0,'invalid population');assert(type(c.online)=='boolean'and(c.suspended==nil or type(c.suspended)=='boolean'),'invalid authority')
  coordinate(c.position.x);coordinate(c.position.z)
  for sid,n in pairs(c.stock)do add(total,sid,n)end
  for _,r in pairs(c.recipes)do goods(r.input);goods(r.output);Policy.check_outputs(r.output);number(r.rate);integer(r.workers);assert(r.workers>0,'invalid workers');number(r.credit)end
 end
 for name,r in pairs(s.shipments)do
  id(name);assert(s.cities[r.origin]and s.cities[r.destination]and Policy.allows(r.sid),'invalid shipment');integer(r.quantity);integer(r.paid);integer(r.unitPrice);number(r.arrivesAt)
  assert(r.status=='travelling'or r.status=='arrived'or r.status=='materializing','invalid shipment state');if r.status=='materializing'then assert(r.quantity==0 and s.cities[r.destination].materializing,'invalid materializing shipment')end;if r.status=='arrived'then assert(r.quantity==0 and r.paid==0,'settled shipment retains goods')end
  add(total,r.sid,r.quantity);cash=cash+r.paid
 end
 assert(cash==s.moneyInitial,'regional money conservation failed')
 local all={};for _,t in ipairs({total,s.initial,s.made,s.used,s.nativeIn,s.nativeOut})do goods(t);for sid in pairs(t)do all[sid]=true end end
 for sid in pairs(all)do assert((total[sid]or 0)==(s.initial[sid]or 0)+(s.made[sid]or 0)+(s.nativeIn[sid]or 0)-(s.used[sid]or 0)-(s.nativeOut[sid]or 0),'regional goods conservation failed')end
 return true
end
function R.restore(state)local data=copy(state);data.links=data.links or{};data.restrictRoutes=data.restrictRoutes==true;data.nativeIn=data.nativeIn or{};data.nativeOut=data.nativeOut or{};for _,city in pairs(data.cities or{})do city.limits=city.limits or{}end;local r=setmetatable({state=data},R);r:verify();return r end
return R
