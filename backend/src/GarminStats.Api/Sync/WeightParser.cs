using System.Globalization;
using System.Text.Json.Nodes;
using static GarminStats.Api.Garmin.GarminNormalizer;

namespace GarminStats.Api.Sync;

/// <summary>Port of the weight/body-composition extraction heuristics in fetch/sync.py (Garmin payloads vary by endpoint).</summary>
public static class WeightParser
{
    public static double? NormalizeWeightKg(double? v)
    {
        if (v is not > 0) return null;
        if (v is >= 20 and <= 250) return Math.Round(v.Value, 2);
        if (v > 250) foreach (var div in new[] { 1000.0, 100.0, 10.0 }) { var c = v.Value / div; if (c is >= 20 and <= 250) return Math.Round(c, 2); }
        return null;
    }

    public static double? NormalizeBoneKg(double? v)
    {
        if (v is not > 0) return null;
        if (v is >= 1 and <= 15) return Math.Round(v.Value, 2);
        if (v is > 15 and <= 150) return Math.Round(v.Value / 10, 2);
        if (v is >= 1000 and <= 15000) return Math.Round(v.Value / 1000, 2);
        return null;
    }

    private static string? ToIsoDate(JsonNode? n)
    {
        if (n is null) return null;
        if (n is JsonValue v && !v.TryGetValue<string>(out _) && Num(n) is { } ts)
        {
            if (ts > 10_000_000_000) ts /= 1000;
            return DateTimeOffset.FromUnixTimeSeconds((long)ts).ToLocalTime().ToString("yyyy-MM-dd");
        }
        var s = Str(n)?.Trim();
        if (string.IsNullOrEmpty(s)) return null;
        if (s.Length >= 10 && DateOnly.TryParseExact(s[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return s[..10];
        return DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd") : null;
    }

    private static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    private static double? Pick(JsonObject d, params string[] keys)
    {
        foreach (var k in keys)
        {
            if (!d.ContainsKey(k)) continue;
            var v = d[k];
            if (v is JsonObject o) { foreach (var sub in new[] { "value", "weight", "kg", "kgs", "amount" }) if (o.ContainsKey(sub) && Num(o[sub]) is { } f) return f; }
            else if (Num(v) is { } f2) return f2;
        }
        return null;
    }

    public static List<JsonObject> Extract(JsonNode? raw)
    {
        var outMap = new Dictionary<string, JsonObject>();
        void Walk(JsonNode? node)
        {
            if (node is JsonArray arr) { foreach (var i in arr) Walk(i); return; }
            if (node is not JsonObject o) return;
            var date = new[] { "calendarDate", "date", "measurementDate", "startDate", "day", "dateTimestamp", "measurementTimeGMT" }
                .Select(k => ToIsoDate(o[k])).FirstOrDefault(d => d is not null);
            var weight = NormalizeWeightKg(Pick(o, "weight", "weightInKg", "weightKg", "bodyWeight", "mass"));
            if (date is not null && weight is not null)
            {
                var ts = Num(o["measurementTimeGMT"]) ?? Num(o["dateTimestamp"]) ?? Num(o["calendarDateTime"]);
                if (ts is < 10_000_000_000) ts *= 1000;
                var entry = new JsonObject
                {
                    ["date"] = date, ["weightKg"] = weight, ["bmi"] = Val(Num(o["bmi"])), ["bodyFatPct"] = Val(Num(o["bodyFat"])),
                    ["muscleMassKg"] = Val(NormalizeWeightKg(Pick(o, "muscleMass", "muscleMassInKg"))), ["bodyWaterPct"] = Val(Num(o["bodyWater"])),
                    ["boneMassKg"] = Val(NormalizeBoneKg(Pick(o, "boneMass", "boneMassInKg"))), ["visceralFat"] = Val(Num(o["visceralFat"])),
                    ["metabolicAge"] = Val(Num(o["metabolicAge"])), ["timestamp"] = ts is > 0 ? (long)ts.Value : null,
                };
                outMap.TryGetValue(date, out var prev);
                var prevTs = prev is null ? null : Num(prev["timestamp"]);
                var cur = Num(entry["timestamp"]);
                if (prev is null || (cur is not null && (prevTs is null || cur >= prevTs))) outMap[date] = entry;
            }
            foreach (var kv in o) if (kv.Value is JsonObject or JsonArray) Walk(kv.Value);
        }
        Walk(raw);
        return outMap.Values.OrderBy(e => Str(e["date"])).ToList();
    }

    private static JsonNode? Val(double? v) => v is null ? null : JsonValue.Create(v.Value);

    public static void Merge(Dictionary<string, JsonObject> existing, IEnumerable<JsonObject> incoming)
    {
        foreach (var entry in incoming)
        {
            var date = Str(entry["date"]);
            if (date is null) continue;
            if (!existing.TryGetValue(date, out var prev)) { existing[date] = (JsonObject)entry.DeepClone(); continue; }
            var prevTs = Num(prev["timestamp"]); var curTs = Num(entry["timestamp"]);
            var newer = curTs is not null && (prevTs is null || curTs >= prevTs);
            var merged = new JsonObject();
            var (first, second) = newer ? (prev, entry) : (entry, prev);
            foreach (var kv in first) merged[kv.Key] = kv.Value?.DeepClone();
            foreach (var kv in second) merged[kv.Key] = kv.Value?.DeepClone();
            foreach (var key in merged.Select(k => k.Key).ToList())
                if (merged[key] is null) merged[key] = (prev[key] ?? entry[key])?.DeepClone();
            existing[date] = merged;
        }
    }
}
