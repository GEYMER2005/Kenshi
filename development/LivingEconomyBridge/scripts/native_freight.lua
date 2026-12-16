-- Physical transfer only. No factory/createItem, auto-destroy or stock setter.
-- Never reads an Item pointer after addItem: it may merge and be destroyed.
local F={}
function F.one(source,destination,data)
 if not destination:hasRoomForItem(data)then return false,'full'end
 local beforeSource,beforeDestination=source:countItems(data),destination:countItems(data)
 if beforeSource<1 then return false,'empty'end
 local found;local items=source:getAllItems();local length=type(items)=='table'and #items or items:size()
 assert(length<=4096,'inventory too large for validated transfer')
 for i=1,length do local item=items[i];local gd=item and item:getGameData()
  if gd and gd.stringID==data.stringID and item.quantity>0 then found=item;break end
 end
 if not found then return false,'not found'end
 local detached=source:removeItemDontDestroy_returnsItem(found,1,true)
 assert(detached and source:countItems(data)==beforeSource-1,'native removal receipt mismatch')
 if not destination:addItem(detached,1,false,false)then
  assert(source:addItem(detached,1,false,false),'transfer rollback failed')
  assert(source:countItems(data)==beforeSource and destination:countItems(data)==beforeDestination,'rollback receipt mismatch')
  return false,'rejected'
 end
 assert(source:countItems(data)==beforeSource-1 and destination:countItems(data)==beforeDestination+1,'native transfer receipt mismatch')
 return true
end
function F.move(source,destination,data,quantity)
 assert(source~=destination and quantity>=0 and quantity<=4 and quantity==math.floor(quantity),'invalid freight batch')
 local moved=0
 for _=1,quantity do
  local ok,result,why=pcall(F.one,source,destination,data)
  if not ok then return moved,tostring(result),true end
  if not result then return moved,why,false end
  moved=moved+1
 end
 return moved
end
return F
