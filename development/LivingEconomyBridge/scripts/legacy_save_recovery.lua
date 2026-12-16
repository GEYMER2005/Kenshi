-- Recover a clipped native GameData string from its original length-prefixed
-- save field. Only a unique, matching, checksum-validated data envelope is used.
local Codec=require('state_codec')
local R={limit=64*1024*1024}
local function u32(s,p)
 local a,b,c,d=s:byte(p,p+3);if not d then return end
 return a+b*256+c*65536+d*16777216
end
local function pack(n)return string.char(n%256,math.floor(n/256)%256,math.floor(n/65536)%256,math.floor(n/16777216)%256)end
function R.extract(raw,key,clipped)
 if type(raw)~='string'or #raw>R.limit or type(key)~='string'or type(clipped)~='string'then return nil end
 local size,sum=clipped:match('^LEB_HEX_2\n(%d+):(%d+):')
 if not size then return nil end
 local marker=pack(#key)..key;local pos=1;local found
 while true do
  local start,finish=raw:find(marker,pos,true);if not start then break end;pos=finish+1
  local length=u32(raw,finish+1)
  if length and length<=8*1024*1024 and finish+4+length<=#raw then
   local value=raw:sub(finish+5,finish+4+length)
   local n,checksum=value:match('^LEB_HEX_2\n(%d+):(%d+):')
   if n==size and checksum==sum and value:sub(1,math.min(64,#clipped))==clipped:sub(1,64)and pcall(Codec.decode,value)then
    if found and found~=value then return nil end
    found=value
   end
  end
 end
 return found
end
function R.paths()
 if type(SaveManager)~='table'or type(SaveManager.getSingleton)~='function'then return{}end
 local sm=SaveManager.getSingleton();if not sm then return{}end
 local names={};for _,name in ipairs({sm.name or'',sm.currentGame or''})do
  if #name>0 and #name<=255 and name~='.'and name~='..'and not name:find('[/\\:%c]')then names[name]=true end
 end
 local paths,seen={},{}
 local function add(base,name)
  if type(base)~='string'or #base==0 or #base>2048 then return end
  local path=base:gsub('[/\\]+$','')..'/'..name..'/quick.save'
  if not seen[path]then seen[path]=true;paths[#paths+1]=path end
 end
 for name in pairs(names)do add(sm.localSavePath,name);add(sm.userSavePath,name);if type(sm.getSavePath)=='function'then add(sm:getSavePath(),name)end end
 return paths
end
function R.read(key,clipped,paths)
 local found
 for _,path in ipairs(paths or R.paths())do
  local file=io.open(path,'rb')
  if file then
   local size=file:seek('end');file:seek('set',0)
   local raw=size and size<=R.limit and file:read('*a');file:close()
   if raw then local value=R.extract(raw,key,clipped)
    if value then if found and found~=value then return nil end;found=value end
   end
  end
 end
 return found
end
return R
