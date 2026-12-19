using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace LivingEconomyBridge.Meitou;

// Startup guard only. Separate modules may share physical storage, but not an active character role.
internal static class ManagedJobClaims
{
    internal static string? Check(string folder)
    {
        try
        {
            string procurement=Path.Combine(folder,"procurement-order.json");
            string farm=Path.Combine(folder,"auto-haul.json");
            string shop=Path.Combine(folder,"qa-shop-porter.json");
            string shops=Path.Combine(folder,"qa-shop-porters.json");
            bool one=File.Exists(shop),many=File.Exists(shops);
            if(one&&many)return "choose either the single- or multi-shop policy, not both";
            bool hasFarm=File.Exists(farm),hasProcurement=File.Exists(procurement),hasShop=one||many;
            if((hasFarm?1:0)+(hasProcurement?1:0)+(hasShop?1:0)<2)return null;
            var actors=new Dictionary<ulong,string>();
            string? Claim(JsonElement config,string field,string role,bool optional=false)
            {
                if(!config.TryGetProperty(field,out var raw) || !raw.TryGetUInt64(out ulong id) || id==0)
                    return optional && (!config.TryGetProperty(field,out raw) || raw.TryGetUInt64(out id)&&id==0)
                        ? null : $"{role} must name a positive stable actor ID";
                if(actors.TryGetValue(id,out var prior))return $"actor {id} is claimed by both {prior} and {role}";
                actors.Add(id,role);return null;
            }
            static IEnumerable<JsonElement> Rows(JsonElement json) =>
                json.ValueKind==JsonValueKind.Array ? json.EnumerateArray().ToArray() : [json];
            if(hasProcurement)
            {
                using var d=Open(procurement);
                if(Claim(d.RootElement,"StableCarrier","procurement") is {} fault)return fault;
            }
            if(hasFarm)
            {
                using var d=Open(farm);
                foreach(var row in Rows(d.RootElement))
                    if(Claim(row,"Worker","farm supply") is {} fault)return fault;
            }
            if(hasShop)
            {
                using var d=Open(one?shop:shops);
                foreach(var row in Rows(d.RootElement))
                {
                    if(Claim(row,"Porter","shop porter") is {} fault)return fault;
                    if(Claim(row,"Seller","shop seller",optional:true) is {} conflict)return conflict;
                }
            }
            return null;
        }
        catch(Exception e) when(e is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            return "managed-role files could not be checked: "+e.GetType().Name;
        }
    }

    private static JsonDocument Open(string path)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length>65536)throw new IOException("Role configuration is too large.");
        return JsonDocument.Parse(stream,new JsonDocumentOptions{MaxDepth=20});
    }
}
