-- Pure knowledge ledger. Backend facts never appear in the player view until learned.
local C=require('state_codec');local I={};I.__index=I
local function clone(v)return C.decode(C.encode(v))end
local function id(v)assert(type(v)=='string'and #v>0 and #v<=512,'invalid intelligence ID');return v end
local function count(t)local n=0;for _ in pairs(t)do n=n+1 end;return n end
local function signature(row)local v=clone(row);v.learnedFrom=nil;v.evidence=nil;return C.encode(v)end
local function finite(n)return type(n)=='number'and n==n and n>=0 and n<math.huge end
local statuses={under_construction=true,dismantled=true,full=true,missing_inputs=true,invalid_inputs=true,no_power=true,broken=true,disabled=true,no_block_observed=true,unknown=true}
function I.new()return setmetatable({state={schema=1,catalog={},facts={},known={},receipts={},cityAccess={},caravanVisits={},caravanLast={},cityLinks={},cityLinkRevision=0}},I)end
function I:visit(merchant,city,hour)
 id(merchant);id(city);local visits=self.state.caravanVisits;local cities=visits[merchant]
 if not(cities and cities[city])then
  local total=0;for _,known in pairs(visits)do total=total+count(known)end
  if total>=8192 or(not cities and count(visits)>=1024)then return false end
  cities=cities or{};if count(cities)>=512 then return false end;cities[city]=true;visits[merchant]=cities
 end
 if hour~=nil then
  assert(finite(hour)and hour<1e10,'invalid caravan visit time')
  local previous=self.state.caravanLast[merchant]
  if previous and previous.city~=city and hour>previous.hour then
   local hours=math.max(.25,hour-previous.hour);local links=self.state.cityLinks[previous.city]or{}
   local old=links[city];local edges=0;for _,t in pairs(self.state.cityLinks)do edges=edges+count(t)end
   if(old and hours<old)or(not old and edges<4096)then
    links[city]=hours;self.state.cityLinks[previous.city]=links;self.state.cityLinkRevision=self.state.cityLinkRevision+1
   end
  end
  self.state.caravanLast[merchant]={city=city,hour=hour}
 end
 return true
end
function I:record_link(origin,destination,hours)
 id(origin);id(destination);assert(finite(hours)and hours>=.25,'invalid proven travel duration')
 if origin==destination then return false end
 local links=self.state.cityLinks[origin]or{};if links[destination]and links[destination]<=hours then return false end
 local countEdges=0;for _,list in pairs(self.state.cityLinks)do countEdges=countEdges+count(list)end
 if not links[destination]and countEdges>=4096 then return false end
 links[destination]=hours;self.state.cityLinks[origin]=links;self.state.cityLinkRevision=self.state.cityLinkRevision+1;return true
end
function I:resource(sid,name)
 id(sid);local catalog=self.state.catalog
 if not catalog[sid]then self.catalogCount=self.catalogCount or count(catalog);assert(self.catalogCount<20000,'resource catalog full');self.catalogCount=self.catalogCount+1 end
 catalog[sid]={name=tostring(name or sid):sub(1,200)}
end
function I:record(sid,city,name,patch)
 id(sid);id(city);assert(self.state.catalog[sid],'unknown resource')
 self.state.facts[sid]=self.state.facts[sid]or{}
 local cities=self.state.facts[sid]
 assert(cities[city]or count(cities)<512,'city limit')
 local row=cities[city]or{city=city,cityName=tostring(name):sub(1,200),producers={}}
 if patch.producer then id(patch.producer);assert(row.producers[patch.producer]or count(row.producers)<512,'producer limit');row.producers[patch.producer]=true end
 if patch.status then
  assert(patch.producer and statuses[patch.status],'invalid station status')
  row.producerStates=row.producerStates or{};row.producerStates[patch.producer]=patch.status
 end
 if patch.tradeStock~=nil then assert(finite(patch.tradeStock)and patch.tradeStock==math.floor(patch.tradeStock),'invalid trade stock');row.tradeStock=patch.tradeStock end
 if patch.plannedRate~=nil then
  assert(patch.producer and finite(patch.plannedRate),'invalid planned rate');row.producerPlans=row.producerPlans or{};row.producerPlans[patch.producer]=patch.plannedRate
 end
 if patch.price~=nil then assert(finite(patch.price)and patch.price<=2147483647,'invalid price');row.price=patch.price end
 -- Exact production rates require a verified completed quantity/time adapter.
 -- Work amount or a net inventory delta cannot establish that rate.
 if patch.verifiedRate~=nil then assert(finite(patch.verifiedRate),'invalid production rate');row.rate=patch.verifiedRate end
 row.evidence=patch.evidence or row.evidence or'observed'
 cities[city]=row
end
function I:learn(sid,city,source)
 local row=self.state.facts[sid]and self.state.facts[sid][city];if not row then return false end
 self.state.known[sid]=self.state.known[sid]or{}
 local learned=clone(row);learned.learnedFrom=source or'exploration';self.state.known[sid][city]=learned;return true
end
function I:rows(sid)
 local rows={};for _,row in pairs(self.state.known[sid]or{})do rows[#rows+1]=clone(row)end
 table.sort(rows,function(a,b)if a.cityName~=b.cityName then return a.cityName<b.cityName end;return a.city<b.city end)
 return rows
end
function I:quote(scope,city,sid,allowedCities)
 assert(scope=='local'or scope=='network','invalid information scope')
 local rows={}
 for resource,cities in pairs(self.state.facts)do
  if not sid or resource==sid then for place,row in pairs(cities)do
   if(scope=='network'and(not allowedCities or allowedCities[place]))or(scope=='local'and place==city)then
    local previous=self.state.known[resource]and self.state.known[resource][place]
    if not previous or signature(previous)~=signature(row)then rows[#rows+1]={sid=resource,city=place,row=clone(row)}end
   end
  end end
 end
 table.sort(rows,function(a,b)if a.sid~=b.sid then return a.sid<b.sid end;return a.city<b.city end)
 local licensed=scope=='local'and self.state.cityAccess[city]or false
 if scope=='network'and #rows>0 then licensed=true;for _,entry in ipairs(rows)do if not self.state.cityAccess[entry.city]then licensed=false;break end end end
 local price=(#rows==0 or licensed)and 0 or(scope=='network'and math.min(1000,400+#rows*20)or math.min(500,100+#rows*20))
 return{scope=scope,city=city,sid=sid,rows=rows,price=price,freeRefresh=licensed==true}
end
function I:commit(quote,merchant)
 -- Caller performs native payment first. A quote is an immutable copied offer.
 id(merchant);assert(type(quote)=='table'and finite(quote.price)and quote.price<=1000,'invalid offer')
 self.state.cityAccess=self.state.cityAccess or{}
 if quote.scope=='local'and quote.city then self.state.cityAccess[quote.city]=true end
 for _,entry in ipairs(quote.rows)do
  id(entry.sid);id(entry.city);if quote.scope=='network'and not quote.sid then self.state.cityAccess[entry.city]=true end;self.state.known[entry.sid]=self.state.known[entry.sid]or{}
  local row=clone(entry.row);row.learnedFrom='merchant:'..merchant;self.state.known[entry.sid][entry.city]=row
 end
 self.state.receipts[#self.state.receipts+1]={merchant=merchant,price=quote.price,rows=#quote.rows}
 if #self.state.receipts>128 then table.remove(self.state.receipts,1)end
end
function I.restore(state)
 local copy=clone(state)
 assert(type(copy)=='table'and copy.schema==1 and type(copy.catalog)=='table'and type(copy.facts)=='table'and type(copy.known)=='table'and type(copy.receipts)=='table','invalid intelligence save')
 copy.caravanLast=copy.caravanLast or{};copy.cityLinks=copy.cityLinks or{};copy.cityLinkRevision=copy.cityLinkRevision or 0
 assert(type(copy.caravanLast)=='table'and count(copy.caravanLast)<=1024 and type(copy.cityLinks)=='table'and finite(copy.cityLinkRevision)and copy.cityLinkRevision==math.floor(copy.cityLinkRevision),'invalid caravan route history')
 for merchant,last in pairs(copy.caravanLast)do id(merchant);id(last.city);assert(finite(last.hour),'invalid caravan timestamp')end
 local edges=0;for origin,links in pairs(copy.cityLinks)do id(origin);assert(type(links)=='table','invalid route links');for destination,hours in pairs(links)do id(destination);assert(finite(hours)and hours>=.25,'invalid route duration');edges=edges+1 end end;assert(edges<=4096,'route graph limit')
 copy.caravanVisits=copy.caravanVisits or{};assert(type(copy.caravanVisits)=='table'and count(copy.caravanVisits)<=1024,'invalid caravan history')
 local visits=0;for merchant,cities in pairs(copy.caravanVisits)do id(merchant);assert(type(cities)=='table'and count(cities)<=512,'invalid visited cities');for city,flag in pairs(cities)do id(city);assert(flag==true,'invalid visit');visits=visits+1 end end;assert(visits<=8192,'caravan history limit')
 copy.cityAccess=copy.cityAccess or{};assert(type(copy.cityAccess)=='table'and count(copy.cityAccess)<=512,'invalid city access')
 for city,value in pairs(copy.cityAccess)do id(city);assert(value==true,'invalid city access flag')end
 assert(count(copy.catalog)<=20000 and #copy.receipts<=128 and count(copy.receipts)==#copy.receipts,'oversized intelligence save')
 for _,receipt in ipairs(copy.receipts)do
  assert(type(receipt)=='table','invalid receipt');id(receipt.merchant)
  assert(finite(receipt.price)and receipt.price<=1000 and receipt.price==math.floor(receipt.price)and finite(receipt.rows)and receipt.rows==math.floor(receipt.rows),'invalid receipt payment')
 end
 for sid,value in pairs(copy.catalog)do id(sid);assert(type(value)=='table'and type(value.name)=='string'and #value.name<=200,'invalid resource')end
 for _,collection in ipairs({copy.facts,copy.known})do
  for sid,cities in pairs(collection)do
   assert(copy.catalog[sid]and type(cities)=='table'and count(cities)<=512,'invalid city collection')
   for city,row in pairs(cities)do
    id(city);assert(type(row)=='table'and row.city==city and type(row.cityName)=='string'and #row.cityName<=200 and type(row.producers)=='table'and count(row.producers)<=512,'invalid city row')
    for producer,value in pairs(row.producers)do id(producer);assert(value==true,'invalid producer')end
    if row.producerStates~=nil then
     assert(type(row.producerStates)=='table'and count(row.producerStates)<=512,'invalid station states')
     for producer,status in pairs(row.producerStates)do assert(row.producers[producer]and statuses[status],'invalid station status')end
    end
    if row.producerPlans~=nil then
     assert(type(row.producerPlans)=='table'and count(row.producerPlans)<=512,'invalid planned rates')
     for producer,rate in pairs(row.producerPlans)do assert(row.producers[producer]and finite(rate),'invalid planned rate')end
    end
    assert(row.tradeStock==nil or(finite(row.tradeStock)and row.tradeStock==math.floor(row.tradeStock)),'invalid city trade stock')
    assert(row.price==nil or(finite(row.price)and row.price<=2147483647),'invalid city price')
    assert(row.rate==nil or finite(row.rate),'invalid city production rate')
   end
  end
 end
 return setmetatable({state=copy},I)
end
return I
