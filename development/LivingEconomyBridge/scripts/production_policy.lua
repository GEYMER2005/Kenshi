local ids=require('vanilla_products')
local P={version='vanilla-only-v1'}
function P.allows(sid)
 return type(sid)=='string'and ids[sid]~=nil
end
function P.native_allows(data)
 if not data or not P.allows(data.stringID)then return false end
 if type(ItemFunction)=='table'and ItemFunction.ITEM_MONEY~=nil and data.idata and data.idata['item function']==ItemFunction.ITEM_MONEY then return false end
 return true
end
function P.check_outputs(output)
 assert(type(output)=='table','production outputs required')
 for sid in pairs(output)do assert(P.allows(sid),'automatic production excludes new/nonphysical item SID: '..tostring(sid))end
 return true
end
return P
