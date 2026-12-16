-- Ephemeral native adapter for a declared set of NPC inventory owners.
-- The caller owns the authority handoff; this module never discovers or seeds
-- cities and never acts without a reconcile transaction.
local Policy=require('production_policy');local Native=require('native_industry')
local A={}
function A.new(owners,catalog,factory)
 local list,seen={},{}
 for _,owner in ipairs(owners)do
  local key=Native.key(owner);assert(key and #key>0,'inventory owner has no stable handle')
  if not seen[key]then local inv=owner:getInventory();assert(inv,'owner inventory unavailable');seen[key]=true;list[#list+1]={key=key,owner=owner,inv=inv}end
 end
 assert(#list>0 and #list<=256,'native inventory set required');table.sort(list,function(a,b)return a.key<b.key end)
 local function allowed(sid)local data=catalog[sid];return data and Policy.native_allows(data)and data.stringID==sid and type(itemType)=='table'and data.type==itemType.ITEM or false end
 local function snapshot()
  local stock,identities,physicalItems={}, {},{}
  for _,entry in ipairs(list)do
   assert(Native.key(entry.owner)==entry.key,'native owner identity changed');identities[#identities+1]=entry.key
   local items=entry.inv:getAllItems();local n=type(items)=='table'and #items or items:size();assert(n<=4096,'native item limit')
   local fallback={}
   for i=1,n do local item=items[i];local data=item and item:getGameData();local sid=data and data.stringID
    if sid and allowed(sid)then
     local handle=type(item.getHandle)=='function'and Native.key(item)
     if handle and handle~='0-0-0-0-0'then
      if not physicalItems[handle]then
       physicalItems[handle]=true;local quantity=item.quantity;assert(type(quantity)=='number'and quantity>=0 and quantity==math.floor(quantity),'native stack quantity invalid');stock[sid]=(stock[sid]or 0)+quantity
      end
     elseif not fallback[sid]then
      fallback[sid]=true;local quantity=entry.inv:countItems(data);assert(quantity>=0 and quantity==math.floor(quantity),'native count invalid');stock[sid]=(stock[sid]or 0)+quantity
     end
    end
   end
  end
  return table.concat(identities,'|'),stock
 end
 local function capacity(sid,bound)
  assert(type(bound)=='number'and bound>=0 and bound<=128 and bound==math.floor(bound),'capacity probe bound')
  if not allowed(sid)then return 0 end
  local data=catalog[sid];local largest=0
  for _,entry in ipairs(list)do
   if type(entry.owner.canAccept)~='function'or entry.owner:canAccept(data)==true then
    local sections=entry.inv.sectionsInSearchOrder;local room=0
    if sections then
     local length=type(sections)=='table'and #sections or sections:size();assert(length<=128,'inventory section limit')
     for i=1,length do local section=sections[i]
      if section and type(section.hasRoomForItem)=='function'then
       local low,high=0,bound-room
       while low<high do local mid=math.floor((low+high+1)/2);if section:hasRoomForItem(data,mid)then low=mid else high=mid-1 end end
       room=room+low;if room>=bound then break end
      end
     end
    elseif entry.inv:hasRoomForItem(data)then room=math.min(1,bound)end
    -- Inventory aggregates may share physical sections; take a conservative
    -- maximum rather than count the same room twice across owner wrappers.
    largest=math.max(largest,room)
   end
  end
  return largest
 end
 local function apply(sid,delta)
  assert(allowed(sid),'item no longer allowed');local data=catalog[sid]
  if delta==-1 then
   for _,entry in ipairs(list)do if entry.inv:countItems(data)>0 then
    local item=entry.inv:getItem(data);if not item then return false,'native_item_unavailable'end
    -- Never read item after removal; the engine may destroy or merge it.
    return entry.inv:removeItemAutoDestroy(item,1),'native_remove'
   end end
   return false,'native_input_missing'
  end
  assert(delta==1 and factory and type(factory.createItem)=='function','native factory unavailable')
  for _,entry in ipairs(list)do if(type(entry.owner.canAccept)~='function'or entry.owner:canAccept(data)==true)and entry.inv:hasRoomForItem(data)then
   local item=factory:createItem(data,nil,nil,nil,-1);assert(item,'factory did not return item')
   -- destroyOnFail avoids orphan output if the native inventory rejects it.
   -- The Item pointer is not accessed after addItem, including the failure case.
   return entry.inv:addItem(item,1,false,true),'native_add'
  end end
  return false,'native_inventory_full'
 end
 return{allowed=allowed,snapshot=snapshot,capacity=capacity,applyOne=apply}
end
return A
