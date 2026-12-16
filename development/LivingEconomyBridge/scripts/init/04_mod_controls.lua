-- OIS main-row MINUS 0x0C / EQUALS 0x0D; layout independent.
-- Minus: panel. Equals: hovered item. Shift+Minus: manual test recording.
local Controls={key=0x0C,opens=0};_G.LEBControls=Controls
local function invoke(module,method)
 if type(module)=='table'and type(module[method])=='function'then
  local ok,err=pcall(module[method])
  if not ok then print('[LEBControls] ERROR '..tostring(err))end
 end
end
function Controls.open()
 Controls.opens=Controls.opens+1
 if type(LEBWindow)=='table'and type(LEBWindow.toggle)=='function'then
  local ok,shown=pcall(LEBWindow.toggle)
  if ok and shown~=false then return end
 end
 print('[LEBControls] MOD SUMMARY / CARAVAN BULLETIN (log output)')
 invoke(KenshiNativeMarket,'report')
 invoke(LEBRestockGuard,'report')
 invoke(LEBSupplyRuntime,'report')
 invoke(LEBSupplyRuntime,'bulletin')
end
function Controls.key_down(_,key)
 if key==0x0D then
  if type(LEBIntel)=='table'and type(LEBIntel.open_resource)=='function'then pcall(LEBIntel.open_resource)end
  return
 end
 if key==Controls.key then
  local shift=false
  if type(MyGUI)=='table'and MyGUI.InputManager then
   local ok,value=pcall(function()return MyGUI.InputManager.getInstance():isShiftPressed()end)
   shift=ok and value==true
  end
  if shift then
   if type(LEBTest)=='table'and type(LEBTest.toggle)=='function'then pcall(LEBTest.toggle)end
  else Controls.open()end
 end
 -- Observer only; no camera keys are registered by this mod.
end
if type(Events)=='table'and type(Events.on)=='function'then
 Events.on('InputHandler::keyDownEvent',Controls.key_down)
 print('[LEBControls] READY main-row minus (12) panel; equals (13) item; Shift+minus records test; no camera bindings')
end
