-- Our routing authority. Snapshots describe native goods; no virtual stock is
-- issued and passage of time never marks a shipment as delivered.
local Codec=require('state_codec');local Policy=require('production_policy')
local R={};R.__index=R
local function clone(v)return Codec.decode(Codec.encode(v))end
local function count(t)local n=0;for _ in pairs(t)do n=n+1 end;return n end
local function id(s)assert(type(s)=='string'and #s>0 and #s<=512,'invalid route identity');return s end
local function qty(n)assert(type(n)=='number'and n>=0 and n<=2147483647 and n==math.floor(n),'invalid route quantity');return n end
local function distance(a,b)local x,z=a.x-b.x,a.z-b.z;return x*x+z*z end
function R.new()return setmetatable({state={schema=1,next=1,routes={},history={}}},R)end
function R:reserved(worker)
 for _,r in pairs(self.state.routes)do if r.worker==worker then return true end end
 return false
end
function R:plan(endpoints,workers,options)
 options=options or{}
 local keys={};for k in pairs(endpoints)do keys[#keys+1]=k end
 table.sort(keys,function(a,b)local x=endpoints[a].kind=='producer'and 0 or 1;local y=endpoints[b].kind=='producer'and 0 or 1;if x~=y then return x<y end;return a<b end)
 local commitments,reservedStock={},{};for _,r in pairs(self.state.routes)do
  local k=r.destination..'|'..r.sid;commitments[k]=(commitments[k]or 0)+r.quantity-r.delivered
  if r.phase=='pickup'then local source=r.origin..'|'..r.sid;reservedStock[source]=(reservedStock[source]or 0)+r.quantity end
 end
 local created={}
 for _,destination in ipairs(keys)do
  local target=endpoints[destination]
  local goods={};for sid in pairs(target.needs or{})do goods[#goods+1]=sid end;table.sort(goods)
  for _,sid in ipairs(goods)do if Policy.allows(sid)then
   local needed=math.max(0,target.needs[sid]-(target.stock[sid]or 0)-(commitments[destination..'|'..sid]or 0))
   if needed>0 then
    local candidates={}
    for _,origin in ipairs(keys)do
     local source=endpoints[origin]
     if origin~=destination and source.faction==target.faction and (source.city==target.city or options.intercity==true)and(source.kind=='warehouse'or(source.produces or{})[sid])and(source.stock[sid]or 0)-(reservedStock[origin..'|'..sid]or 0)>1 then
      candidates[#candidates+1]={id=origin,distance=distance(source.position,target.position)}
     end
    end
    table.sort(candidates,function(a,b)if a.distance~=b.distance then return a.distance<b.distance end;return a.id<b.id end)
    for _,candidate in ipairs(candidates)do
     local source=endpoints[candidate.id]
     local worker
     for _,w in ipairs(workers)do if w.city==source.city and w.faction==source.faction and not self:reserved(w.id)then worker=w;break end end
     if worker then
     local amount=math.min(4,needed,source.stock[sid]-1-(reservedStock[candidate.id..'|'..sid]or 0))
     if amount>0 then
      if count(self.state.routes)>=512 then return created end
      local routeID='route-'..self.state.next;self.state.next=self.state.next+1
      local r={id=routeID,worker=id(worker.id),origin=id(candidate.id),destination=id(destination),sid=id(sid),quantity=qty(amount),phase='pickup',baseline=nil,loaded=0,delivered=0,missing=0}
      r.city=id(target.city);r.originCity=id(source.city);r.originCityName=tostring(source.cityName or'Город'):sub(1,200);r.intercity=source.city~=target.city;r.originName=tostring(source.name or'Производство'):sub(1,200);r.destinationName=tostring(target.name or'Склад'):sub(1,200);r.cityName=tostring(target.cityName or'Город'):sub(1,200)
      self.state.routes[routeID]=r;created[#created+1]=routeID;commitments[destination..'|'..sid]=(commitments[destination..'|'..sid]or 0)+amount
      reservedStock[candidate.id..'|'..sid]=(reservedStock[candidate.id..'|'..sid]or 0)+amount
      break -- one carrier per demand per scheduling cycle; other demands proceed
     end
     end
    end
   end
  end end
 end
 return created
end
function R:loaded(routeID,quantity,baseline)
 local r=assert(self.state.routes[routeID],'unknown route');assert(r.phase=='pickup','duplicate pickup')
 qty(quantity);qty(baseline);assert(quantity>0 and quantity<=r.quantity,'invalid pickup receipt')
 r.quantity=quantity;r.loaded=quantity;r.baseline=baseline;r.phase='delivery'
end
function R:finish(routeID,delivered,missing,status)
 local r=assert(self.state.routes[routeID],'unknown route');qty(delivered);qty(missing)
 assert(delivered+missing<=r.loaded,'cargo receipt exceeds actual pickup')
 assert(status=='delivered'or status=='interrupted'or status=='stranded','invalid final route state')
 if status=='delivered'then assert(r.phase=='delivery'and delivered+missing==r.loaded,'delivery needs a complete physical receipt')end
 r.delivered=delivered;r.missing=missing;r.phase=status
 self.state.history[#self.state.history+1]=clone(r);if #self.state.history>128 then table.remove(self.state.history,1)end
 self.state.routes[routeID]=nil
end
function R.restore(state)
 local s=clone(state);assert(s.schema==1 and type(s.routes)=='table'and type(s.history)=='table','invalid routes save')
 qty(s.next);assert(s.next>0 and count(s.routes)<=512 and #s.history<=128 and count(s.history)==#s.history,'invalid routes bounds')
 local workers={}
 for routeID,r in pairs(s.routes)do
  id(routeID);assert(r.id==routeID and(r.phase=='pickup'or r.phase=='delivery'),'invalid route phase')
  for _,k in ipairs({'worker','origin','destination','sid','city'})do id(r[k])end
  for _,field in ipairs({'departedAt','reachedDestinationAt'})do local value=r[field];assert(value==nil or(type(value)=='number'and value>=0 and value<1e12),'invalid route timing')end
  if r.originCity~=nil then id(r.originCity)end;assert(r.intercity==nil or type(r.intercity)=='boolean','invalid intercity flag')
  assert(Policy.allows(r.sid)and not workers[r.worker]and r.origin~=r.destination,'invalid route binding');workers[r.worker]=true
  for _,k in ipairs({'quantity','loaded','delivered','missing'})do qty(r[k])end
  assert(r.quantity>0 and r.quantity<=4 and r.loaded<=r.quantity and r.delivered<=r.loaded and r.missing==0,'invalid active manifest')
  assert(r.nextMoveAt==nil or(type(r.nextMoveAt)=='number'and r.nextMoveAt>=0 and r.nextMoveAt<1e12),'invalid movement retry time')
  if r.phase=='delivery'then qty(r.baseline);assert(r.loaded==r.quantity,'missing pickup receipt')else assert(r.loaded==0 and r.delivered==0 and r.baseline==nil,'unexpected pickup cargo')end
 end
 for _,r in ipairs(s.history)do
  assert(type(r)=='table'and(r.phase=='delivered'or r.phase=='interrupted'or r.phase=='stranded'),'invalid route history')
  for _,k in ipairs({'id','worker','origin','destination','sid','city'})do id(r[k])end
  for _,k in ipairs({'quantity','loaded','delivered','missing'})do qty(r[k])end
  assert(r.loaded<=r.quantity and r.delivered+r.missing<=r.loaded,'invalid historical manifest')
 end
 return setmetatable({state=s},R)
end
return R
