-- Engine-facing production discovery and conservative resident work orders.
-- Never calls operate/updateOutput or creates finished items: Kenshi remains
-- responsible for work, ingredients, storage and power consumption.
local Policy=require('production_policy')
local N={}
local function method(o,name,...)if o and type(o[name])=='function'then return o[name](o,...)end end
local function key(o)local h=method(o,'getHandle');return h and h:toString()end
local referenceCache={}
local canonical={};for sid in pairs(require('vanilla_products'))do canonical[#canonical+1]=sid end;table.sort(canonical)
function N.clear_cache()referenceCache={}end
local function refs(data,name)
 local result={};local complete=true
 if not data or method(data,'listExistsAndNotEmpty',name)~=true then return result,true end
 local length=method(data,'getListSize',name)
 if type(length)~='number'then return result,false end
 assert(length<=4096 and length>=0,'oversized recipe reference list')
 local world=getGameWorld();local catalog=world and world.gamedata and world.gamedata.gamedataSID
 if type(data.getGameDataReferenceObject)=='function'then
  -- Resolve a reference by its identity, avoiding unsafe boundary indices and
  -- the SDK's unregistered reference-vector metatable. A missing SID returns nil.
  local stamp=0;local time=method(world,'getTimeStamp_inGameHours');if time then stamp=math.floor(time:getTotalHours()*4)end
  local key=type(data.stringID)=='string'and(data.stringID..'|'..name..'|'..length..'|'..stamp)
  if key and referenceCache[key]then return referenceCache[key].items,referenceCache[key].complete end
  for _,sid in ipairs(canonical)do local item=catalog and catalog[sid]
   if item and item.stringID==sid then
    local ref=data:getGameDataReferenceObject(name,sid)
    if ref and ref.sid==sid then result[#result+1]={sid=sid,name=item.name}end
    if #result==length then break end
   end
  end
  complete=#result==length and method(data,'getListSize',name)==length
  if key then
   local size=0;for _ in pairs(referenceCache)do size=size+1 end;if size>2048 then referenceCache={}end
   referenceCache[key]={items=result,complete=complete}
  end
  return result,complete
 end
 -- Compatibility with older bindings/test fixtures. Invalid strings are never
 -- used to look up native data; incomplete lists cannot authorize production.
 for i=0,length-1 do
  local sid=data:getFromList(name,i)
  local valid=type(sid)=='string'and #sid>0 and #sid<=512 and not sid:find('[%z\1-\31\127]')
  local item=valid and catalog and catalog[sid]
  if item and item.stringID==sid then result[#result+1]={sid=item.stringID,name=item.name}else complete=false end
 end
 return result,complete
end
function N.describe(building)
 local source=type(building.getProductionItemData)=='function'and building or(method(building,'getProductionBuilding')or building)
 local usable=method(source,'getUseableStuff')or method(building,'getUseableStuff')or source
 local functionality=method(usable,'getFunctionalityData')
 local outputs,outputsComplete=refs(functionality,'produces')
 local current=method(source,'getProductionItemData')
 if current then
  local sid=current.stringID;local world=getGameWorld();local catalog=world and world.gamedata and world.gamedata.gamedataSID
  if type(sid)=='string'and #sid>0 and #sid<=512 and not sid:find('[%z\1-\31\127]')and catalog and catalog[sid]and catalog[sid].stringID==sid then
   outputs={{sid=sid,name=current.name}};outputsComplete=true
  end
 end
 local needsQueue=false
 if #outputs==0 then outputs,outputsComplete=refs(functionality,'item crafts');needsQueue=#outputs>0 and method(source,'hasCraftingQueued')~=true end
 if #outputs==0 then return nil end
 local allowed=outputsComplete
 for _,item in ipairs(outputs)do if not Policy.allows(item.sid)then allowed=false end end
 local status='no_block_observed';local construction=method(building,'getBuildState')
 if construction and construction.isDismantled==true then status='dismantled'
 elseif construction and construction.isComplete==false then status='under_construction'
 elseif method(usable,'isBroken')==true then status='broken'
 elseif method(usable,'isDisabled')==true then status='disabled'
 elseif method(source,'isProductionFull')==true then status='full'
 elseif method(source,'isAnyInputsInvalidType')==true then status='invalid_inputs'
 elseif method(source,'isAnyInputsEmpty')==true then status='missing_inputs'
 elseif method(usable,'needPowerRightNow')==true and method(usable,'hasPower')==false then status='no_power'end
 local operators=0;local operatorIds={};local list=usable.currentOperators
 if list then
  if type(list)=='table'then for h in pairs(list)do operators=operators+1;if type(h)=='table'and type(h.toString)=='function'then operatorIds[#operatorIds+1]=h:toString()end end
  elseif type(list.size)=='function'then
   operators=list:size();if operators<=256 then for h in pairs(list)do if h and type(h.toString)=='function'then operatorIds[#operatorIds+1]=h:toString()end end end
  end
 end
 local max=usable.numOperatorsMax
 if type(max)~='number'or max<0 or max>256 then max=0 end
 local inputs,inputsComplete=refs(functionality,'consumes')
 return{handle=key(building),outputs=outputs,inputs=inputs,inputsComplete=inputsComplete,status=status,allowed=allowed,
  needsQueue=needsQueue,operatorIds=operatorIds,freeOperators=math.max(0,max-operators),task=method(building,'getDefaultTask')or method(source,'getDefaultTask')}
end
function N.eligible(worker,building,town)
 if LEBRegional and LEBRegional.locked(key(town))then return false end
 if LEBLogistics and LEBLogistics.reserved and LEBLogistics.reserved(key(worker))then return false end
 local data=method(worker,'getGameData')
 if type(CharacterTypeEnum)~='table'or not data or not data.idata or data.idata['NPC class']~=CharacterTypeEnum.OT_CIVILIAN then return false end
 if type(SlaveStateEnum)~='table'or method(worker,'isSlave')~=SlaveStateEnum.NOT_SLAVE then return false end
 if method(worker,'isPlayerCharacter')~=false or method(worker,'isDead')~=false or method(worker,'isUnconcious')~=false then return false end
 if method(worker,'isATrader')~=false or method(worker,'isAnimal')or method(worker,'isKidnapped')~=false then return false end
 if method(worker,'isInCombatMode',true,true)~=false or method(worker,'getPermajobCount')~=0 then return false end
 if method(worker,'isInjured',false)==true or method(worker,'isInjured',true)==true then return false end
 local movement=method(worker,'getMovement');if method(movement,'isIdle')~=true then return false end
 local resident=method(worker,'isResident');if not resident or key(resident)~=key(town)then return false end
 local owner=method(building,'getFaction');local faction=method(worker,'getFaction')
 local ownerID=owner and owner.data and owner.data.stringID
 local factionID=faction and faction.data and faction.data.stringID
 if not ownerID or ownerID~=factionID then return false end
 local a,b=method(worker,'getPosition'),method(building,'getPosition');if not a or not b then return false end
 local dx,dz=a.x-b.x,a.z-b.z
 return dx*dx+dz*dz<=250*250
end
function N.assign(building,town,workers,claimed)
 local info=N.describe(building)
 if not info or info.needsQueue or not info.allowed or info.status~='no_block_observed'or type(info.task)~='number'or info.task<=0 then return 0,info end
 local assigned=0
 for _,worker in ipairs(workers)do
  if assigned>=info.freeOperators then break end
  local id=key(worker)
  if id and not claimed[id]and N.eligible(worker,building,town)then
   -- Transient order preserves all permanent jobs and other mods' queues.
   -- No virtual worker and no direct completion call participates.
   worker:addOrder(building,info.task,building,true,false,building:getPosition())
   claimed[id]=true;assigned=assigned+1
  end
 end
 return assigned,info
end
N.key=key
return N
