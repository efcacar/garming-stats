using System.IO.Compression;
using System.Text.Json.Nodes;

namespace GarminStats.Api.Garmin;

/// <summary>
/// Minimal FIT reader: extracts the planned targets (pace / power / HR) of the structured workout embedded in an activity file,
/// keyed by lap through each lap's workout step index. Works even if the workout was removed from Garmin Connect.
/// </summary>
public static class FitWorkout
{
    private const int MesgLap = 19, MesgWorkoutStep = 27;

    private sealed record Field(int Num, int Size);
    private sealed record Definition(bool BigEndian, int Mesg, Field[] Fields, int DevSize);
    private sealed record Step(string Type, double Low, double High);

    /// <summary>The activity download is a zip holding the .fit file; a raw .fit is accepted too.</summary>
    public static byte[]? ExtractFit(byte[] download)
    {
        if (download.Length > 4 && download[0] == 'P' && download[1] == 'K')
        {
            using var zip = new ZipArchive(new MemoryStream(download));
            var entry = zip.Entries.FirstOrDefault(e => e.Name.EndsWith(".fit", StringComparison.OrdinalIgnoreCase));
            if (entry is null || entry.Length > 64 * 1024 * 1024) return null;
            using var ms = new MemoryStream();
            using (var s = entry.Open()) s.CopyTo(ms);
            return ms.ToArray();
        }
        return download;
    }

    /// <summary>[{lapIndex, stepIndex, type, low, high}] for laps whose workout step has a custom target. Empty if none.</summary>
    public static JsonArray ParseTargets(byte[] fit)
    {
        var result = new JsonArray();
        var steps = new Dictionary<int, Step>();
        var lapSteps = new List<int?>();
        try { Read(fit, steps, lapSteps); } catch (Exception e) when (e is IndexOutOfRangeException or ArgumentException or InvalidDataException) { return result; }

        for (var i = 0; i < lapSteps.Count; i++)
        {
            if (lapSteps[i] is not { } si || !steps.TryGetValue(si, out var step)) continue;
            result.Add(new JsonObject
            {
                ["lapIndex"] = i + 1, ["stepIndex"] = si, ["type"] = step.Type, ["low"] = step.Low, ["high"] = step.High,
            });
        }
        return result;
    }

    private static void Read(byte[] d, Dictionary<int, Step> steps, List<int?> lapSteps)
    {
        if (d.Length < 14) return;
        int pos = d[0];
        var end = Math.Min(d.Length - 2, pos + (int)BitConverter.ToUInt32(d, 4));
        var defs = new Definition?[16];
        while (pos < end)
        {
            var h = d[pos++];
            if ((h & 0x80) != 0) // compressed-timestamp data message
            {
                var def = defs[(h >> 5) & 3] ?? throw new InvalidDataException();
                Data(d, ref pos, def, steps, lapSteps);
            }
            else if ((h & 0x40) != 0) // definition
            {
                var dev = (h & 0x20) != 0;
                pos++; // reserved
                var big = d[pos++] == 1;
                var mesg = U(d, pos, 2, big); pos += 2;
                var n = d[pos++];
                var fields = new Field[n];
                for (var i = 0; i < n; i++) { fields[i] = new Field(d[pos], d[pos + 1]); pos += 3; }
                var devSize = 0;
                if (dev) { var nd = d[pos++]; for (var i = 0; i < nd; i++) { devSize += d[pos + 1]; pos += 3; } }
                defs[h & 0x0F] = new Definition(big, (int)mesg, fields, devSize);
            }
            else
            {
                var def = defs[h & 0x0F] ?? throw new InvalidDataException();
                Data(d, ref pos, def, steps, lapSteps);
            }
        }
    }

    private static void Data(byte[] d, ref int pos, Definition def, Dictionary<int, Step> steps, List<int?> lapSteps)
    {
        var start = pos;
        var total = def.Fields.Sum(f => f.Size) + def.DevSize;
        if (def.Mesg is MesgLap or MesgWorkoutStep)
        {
            var vals = new Dictionary<int, long>();
            foreach (var f in def.Fields)
            {
                if (f.Size is 1 or 2 or 4) vals[f.Num] = U(d, pos, f.Size, def.BigEndian);
                pos += f.Size;
            }
            if (def.Mesg == MesgLap)
                lapSteps.Add(vals.TryGetValue(71, out var s) && s != 0xFFFF ? (int)s : null);
            else
            {
                var index = vals.TryGetValue(254, out var mi) ? (int)mi : steps.Count;
                if (ToStep(vals) is { } step) steps[index] = step;
            }
        }
        pos = start + total;
    }

    private static Step? ToStep(Dictionary<int, long> v)
    {
        if (!v.TryGetValue(3, out var target) || !v.TryGetValue(5, out var lo) || !v.TryGetValue(6, out var hi)) return null;
        if (lo is 0 or 0xFFFFFFFF || hi is 0 or 0xFFFFFFFF) return null; // zone-based target: no explicit range
        switch (target)
        {
            case 0: // speed, mm/s → pace sec/km (faster speed = lower pace)
                var (a, b) = (Math.Min(lo, hi) / 1000.0, Math.Max(lo, hi) / 1000.0);
                return a > 0 ? new Step("pace", Math.Round(1000 / b), Math.Round(1000 / a)) : null;
            case 1 when lo > 100 && hi > 100: return new Step("hr", Math.Min(lo, hi) - 100, Math.Max(lo, hi) - 100);
            case 4 when lo > 1000 && hi > 1000: return new Step("power", Math.Min(lo, hi) - 1000, Math.Max(lo, hi) - 1000);
            default: return null;
        }
    }

    private static long U(byte[] d, int pos, int size, bool big)
    {
        long r = 0;
        for (var i = 0; i < size; i++) r |= (long)d[pos + (big ? size - 1 - i : i)] << (8 * i);
        return r;
    }
}
