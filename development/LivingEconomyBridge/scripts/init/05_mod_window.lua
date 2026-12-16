local UI=require('mod_window');_G.LEBWindow=UI
if type(Events)=='table'and type(Events.on)=='function'then
 Events.on('PlayerInterface::_CONSTRUCTOR',UI.dispose)
 Events.on('PlayerInterface::loadFromSerialise',UI.dispose)
 print('[LEBWindow] READY native MyGUI window; main-row minus key opens panel')
end
