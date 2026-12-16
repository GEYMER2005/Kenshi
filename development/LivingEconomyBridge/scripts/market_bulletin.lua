-- Read-only trade intelligence. Observations are rumors, never delivery orders.
local B={}
local function number(n)return type(n)=='number'and n==n and n>=0 and n<math.huge end
function B.build(markets,baselines,limit)
 limit=math.max(1,math.min(20,math.floor(tonumber(limit)or 5)))
 local shortages,sources={},{}
 for owner,market in pairs(markets or {})do
  if type(market)=='table'and market.complete==true and type(market.stock)=='table'then
   for sid,stock in pairs(market.stock)do
    if number(stock)and stock>0 then
     sources[sid]=sources[sid]or{}
     sources[sid][#sources[sid]+1]={owner=owner,stock=stock}
    end
   end
  end
 end
 for _,entry in pairs(baselines or {})do
  if type(entry)=='table'and number(entry.initial)and entry.initial>0 then
   local market=markets and markets[entry.trader]
   if market and market.complete==true then
    local stock=market.stock[entry.sid]or 0
    if number(stock)and stock<=entry.initial*.5 then
     shortages[#shortages+1]={owner=entry.trader,sid=entry.sid,
      name=market.names and market.names[entry.sid]or entry.sid,
      stock=stock,reference=entry.initial,ratio=stock/entry.initial,
      missing=math.max(0,entry.initial-stock),status=stock==0 and 'empty'or(stock<=entry.initial*.25 and 'critical'or 'scarce'),
      reliability='last observed; may be stale'}
    end
   end
  end
 end
 table.sort(shortages,function(a,b)
  if a.ratio~=b.ratio then return a.ratio<b.ratio end
  if a.missing~=b.missing then return a.missing>b.missing end
  if a.sid~=b.sid then return a.sid<b.sid end
  return a.owner<b.owner
 end)
 while #shortages>limit do table.remove(shortages)end
 for _,need in ipairs(shortages)do
  local candidates=sources[need.sid]or{}
  table.sort(candidates,function(a,b)if a.stock~=b.stock then return a.stock>b.stock end;return a.owner<b.owner end)
  for _,source in ipairs(candidates)do
   if source.owner~=need.owner then
    need.lead={owner=source.owner,observedStock=source.stock,maximumObservedSupply=math.min(source.stock,need.missing),availabilityVerified=false}
    break
   end
  end
 end
 return shortages
end
return B
