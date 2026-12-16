-- The extender uses the FIRST numeric override, not the last loaded mod.
-- Optional early loader reserves this one hook without replacing Events.on.
local H={}
function H.install()
 if _G.LEBPriceHookInstalled then return false end
 assert(type(Events)=='table'and type(Events.on)=='function','KenshiLua Events.on required')
 Events.on('InventoryItemBase::getValueSingle',function(...)
  local market=_G.KenshiNativeMarket
  if type(market)=='table'and type(market.price)=='function'then return market.price(...)end
  return nil
 end)
 _G.LEBPriceHookInstalled=true
 return true
end
H.install()
print('[LEBPriority] Early price hook reserved; main bridge may load later')
