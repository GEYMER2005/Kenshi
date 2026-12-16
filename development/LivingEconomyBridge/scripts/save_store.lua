-- Bounded single-line chunks for GameData transport; legacy strings remain readable.
-- A failed/incomplete write is rejected, never mistaken for an empty economy.
local S={chunkSize=2048,limit=8*1024*1024}
local function checksum(s)
 local a,b=1,0;for i=1,#s do a=(a+s:byte(i))%65521;b=(b+a)%65521 end
 return string.format('%.0f',b*65536+a)
end
local function chunkKey(key,i)return key..'.chunk.'..i end
function S.write(data,key,blob)
 assert(type(blob)=='string'and #blob<=S.limit,'invalid saved string')
 local hex=blob:gsub('.',function(c)return string.format('%02x',c:byte())end)
 local n=math.ceil(#hex/S.chunkSize)
 -- Mark incomplete before replacing any existing chunks.
 data:addString(key,'LEB_STORE_PENDING','LivingEconomyBridge',false)
 for i=1,n do
  local part=hex:sub((i-1)*S.chunkSize+1,i*S.chunkSize)
  data:addString(chunkKey(key,i),part,'LivingEconomyBridge',false)
  assert(data.sdata[chunkKey(key,i)]==part,'save transport altered chunk '..i)
 end
 local header=table.concat({'LEB_STORE_1',#blob,checksum(blob),n},'|')
 data:addString(key,header,'LivingEconomyBridge',false)
 assert(data.sdata[key]==header,'save transport altered manifest')
end
function S.read(data,key)
 local header=data.sdata[key]
 if header==nil or header==''then return header end
 assert(type(header)=='string','invalid save manifest')
 assert(header~='LEB_STORE_PENDING','incomplete save write')
 if header:sub(1,12)~='LEB_STORE_1|'then
  if header:sub(1,10)=='LEB_HEX_2\n'and not pcall(require('state_codec').decode,header)then
   local ok,recovered=pcall(require('legacy_save_recovery').read,key,header)
   if ok and recovered then
    print('[LEBStore] RECOVERED legacy field '..key..' native_bytes='..#header..' file_bytes='..#recovered)
    return recovered
   end
   print('[LEBStore] INVALID_LEGACY field='..key..' native_bytes='..#header..'; original file recovery unavailable or ambiguous')
  end
  return header
 end
 local size,sum,n=header:match('^LEB_STORE_1|(%d+)|(%d+)|(%d+)$')
 assert(size and #size<=8 and #sum<=10 and #n<=5,'invalid save manifest')
 size,n=tonumber(size),tonumber(n)
 assert(size<=S.limit and n==math.ceil(size*2/S.chunkSize),'invalid save chunk count')
 local chunks={}
 for i=1,n do
  local part=data.sdata[chunkKey(key,i)]
  local expected=math.min(S.chunkSize,size*2-(i-1)*S.chunkSize)
  assert(type(part)=='string'and #part==expected and not part:find('[^0-9a-f]'),'missing or damaged save chunk '..i)
  chunks[i]=part
 end
 local blob=table.concat(chunks):gsub('..',function(pair)return string.char(tonumber(pair,16))end)
 assert(checksum(blob)==sum,'save checksum mismatch')
 return blob
end
return S
