using System.Text;

namespace LivingEconomyBridge.Meitou;

// Recent observed flow, not a warehouse. Positive = city sold units to customers.
// All arithmetic and save ordering are deterministic; previews never mutate state.
internal sealed class CityFlow(int retentionHours, int pressureUnits, int maxChange)
{
    internal const int MaxRows = 8192;
    internal const int MaxPerBucket = 100_000;
    internal const int MaxKeyLength = 256;
    private readonly Dictionary<(string Town, string Item, long Hour), int> flow = new();
    private InvalidDataException? readFailure;
    internal bool Disabled => readFailure is not null;
    internal static bool ValidKey(string key) =>
        !string.IsNullOrWhiteSpace(key) && key.Length <= MaxKeyLength && !key.Any(char.IsControl);
    internal static long Hour(double hours) =>
        double.IsFinite(hours) && hours >= 0 && hours <= int.MaxValue ? (long)Math.Floor(hours) : -1;
    private bool Fresh(long now, long then) => then >= 0 && now >= then && now - then < retentionHours;
    internal decimal Factor(string town, string item, long hour)
    {
        if (Disabled || hour is < 0 or > int.MaxValue) return 1m;
        long weighted = 0;
        for (long offset = 0; offset < retentionHours && offset <= hour; offset++)
            if (flow.TryGetValue((town, item, hour - offset), out int units))
                weighted += units * (retentionHours - offset);
        decimal pressure = Math.Clamp((decimal)weighted / (retentionHours * (decimal)pressureUnits), -1m, 1m);
        return 1m + pressure * maxChange / 100m;
    }

    internal bool Commit(string town, string item, long hour, int signedUnits)
    {
        if (Disabled || hour is < 0 or > int.MaxValue || !ValidKey(town) || !ValidKey(item) ||
            signedUnits == 0 || signedUnits < -MaxPerBucket || signedUnits > MaxPerBucket)
            return false;
        var key = (town, item, hour);
        flow.TryGetValue(key, out int before);
        int next = before + signedUnits;
        if (next is < -MaxPerBucket or > MaxPerBucket) return false;
        if (next == 0) flow.Remove(key);
        else if (before != 0 || flow.Count < MaxRows) flow[key] = next;
        else
        {
            foreach (var old in flow.Keys.Where(x => !Fresh(hour, x.Hour)).ToArray()) flow.Remove(old);
            if (flow.Count == MaxRows) return false;
            flow.Add(key, next);
        }
        return true;
    }

    internal IEnumerable<(string Town, string Item, long Hour, int Units)> Rows() =>
        flow.OrderBy(x => x.Key.Town, StringComparer.Ordinal).ThenBy(x => x.Key.Item, StringComparer.Ordinal)
            .ThenBy(x => x.Key.Hour).Select(x => (x.Key.Town, x.Key.Item, x.Key.Hour, x.Value));

    internal byte[] Serialize(string signature)
    {
        using var buffer = new MemoryStream();
        using var writer = new BinaryWriter(buffer, Encoding.UTF8, true);
        writer.Write(1);
        writer.Write(signature);
        writer.Write(Disabled);
        writer.Write(flow.Count);
        foreach (var (town, item, hour, units) in Rows())
        {
            writer.Write(town);
            writer.Write(item);
            writer.Write(hour);
            writer.Write(units);
        }
        writer.Flush();
        return buffer.ToArray();
    }

    internal void Deserialize(Stream stream, string signature, IReadOnlySet<string> allowed)
    {
        flow.Clear();
        readFailure = null;
        try
        {
            const int MaxPayload = 16 * 1024 * 1024;
            using var owned = new MemoryStream();
            var chunk = new byte[8192];
            int n;
            while ((n = stream.Read(chunk)) > 0)
            {
                if (owned.Length + n > MaxPayload) throw new InvalidDataException("Market save exceeds size bound.");
                owned.Write(chunk, 0, n);
            }
            owned.Position = 0;
            using var reader = new BinaryReader(owned, new UTF8Encoding(false, true), true);
            if (reader.ReadInt32() != 1 || reader.ReadString() != signature || reader.ReadBoolean())
                throw new InvalidDataException("Incompatible or disabled city market save.");
            int rows = reader.ReadInt32();
            if (rows is < 0 or > MaxRows) throw new InvalidDataException("Bad city market row count.");
            for (int i = 0; i < rows; i++)
            {
                string town = reader.ReadString(), item = reader.ReadString();
                long hour = reader.ReadInt64();
                int units = reader.ReadInt32();
                if (!ValidKey(town) || !allowed.Contains(town) || !ValidKey(item) || hour is < 0 or > int.MaxValue ||
                    units == 0 || units is < -MaxPerBucket or > MaxPerBucket || !flow.TryAdd((town, item, hour), units))
                    throw new InvalidDataException("Bad city market row.");
            }
            if (owned.Position != owned.Length) throw new InvalidDataException("Unexpected trailing city market bytes.");
        }
        catch (Exception ex) when (ex is IOException or FormatException or ArgumentException or InvalidDataException)
        {
            flow.Clear();
            readFailure = new InvalidDataException("City market has reverted to the engine price.", ex);
        }
    }
}
