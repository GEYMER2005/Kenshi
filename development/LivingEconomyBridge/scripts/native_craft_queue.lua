-- One ordinary base item in an empty NPC queue. Never completes or mints goods.
local Policy=require('production_policy');local Native=require('native_industry')
local Q={}
function Q.fill(building,town,workers,claimed)
 if type(building.hasCraftingQueued)~='function'or type(building._addCraft)~='function'then return false,'unsupported'end
 if building:hasCraftingQueued()then return false,'existing_queue'end
 local info=Native.describe(building)
 if not info or not info.needsQueue or info.status~='no_block_observed'or info.freeOperators<1 then return false,'unavailable'end
 local faction=building:getFaction();local owner=faction and faction.data and faction.data.stringID
 local player=getPlayerInterface();local pc=player and player:getAnyPlayerCharacter();local pf=pc and pc:getFaction()
 if not owner or not pf or not pf.data or pf.data.stringID==owner then return false,'player_or_unknown_owner'end
 local available=false;for _,worker in ipairs(workers)do if not(claimed and claimed[Native.key(worker)])and Native.eligible(worker,building,town)then available=true;break end end
 if not available then return false,'no_worker'end
 if type(itemType)~='table'or itemType.ITEM==nil or type(YesNoMaybe)~='table'or not YesNoMaybe.ynm then return false,'missing_api'end
 local world=getGameWorld();local catalog=world and world.gamedata and world.gamedata.gamedataSID
 local usable=building:getUseableStuff();local inv=usable and usable:getInventory()
 if not catalog or not inv then return false,'no_inventory'end
 local choices={}
 for _,out in ipairs(info.outputs)do
  local data=catalog[out.sid]
  if data and Policy.native_allows(data)and data.stringID==out.sid and data.type==itemType.ITEM then
   local quantity=inv:countItems(data)
   if type(quantity)=='number'and quantity>=0 and quantity<4 then choices[#choices+1]={sid=out.sid,data=data,stock=quantity}end
  end
 end
 table.sort(choices,function(a,b)if a.stock~=b.stock then return a.stock<b.stock end;return a.sid<b.sid end)
 if #choices==0 then return false,'stock_sufficient_or_excluded'end
 -- Recheck immediately before mutation; preserve other scripts' existing queues.
 if building:hasCraftingQueued()then return false,'existing_queue'end
 local selected=choices[1]
 building:_addCraft(selected.data,nil,0,YesNoMaybe.ynm.MAYBE)
 -- Opaque CraftingItem pointers are deliberately never accessed.
 if building:hasCraftingQueued()~=true then return false,'queue_not_confirmed'end
 return true,selected.sid
end
return Q

