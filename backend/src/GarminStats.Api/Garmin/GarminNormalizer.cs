using System.Text.Json.Nodes;

namespace GarminStats.Api.Garmin;

/// <summary>Port of fetch/normalizer.py: raw Garmin payloads → the JSON shapes in src/types/garmin.ts.</summary>
public static class GarminNormalizer
{
    private static readonly Dictionary<string, string> SportMap = BuildSportMap();

    private static Dictionary<string, string> BuildSportMap()
    {
        var m = new Dictionary<string, string>();
        void Add(string sport, params string[] keys) { foreach (var k in keys) m[k] = sport; }
        Add("running", "running", "trail_running", "treadmill_running", "indoor_running", "track_running", "ultra_running", "obstacle_run", "virtual_run");
        Add("cycling", "cycling", "road_biking", "road_cycling", "mountain_biking", "indoor_cycling", "indoor_biking", "virtual_ride", "gravel_cycling",
            "cyclocross", "track_cycling", "recumbent_cycling", "ebike_road", "ebike_mountain", "bmx", "bike_commuting");
        Add("swimming", "swimming", "open_water_swimming", "pool_swimming");
        Add("walking", "walking", "indoor_walking", "hiking", "casual_walking", "speed_walking");
        Add("strength", "strength_training", "indoor_cardio", "cardio_training", "gym", "bouldering", "pilates", "yoga");
        Add("padel", "padel", "racket_sports", "squash", "tennis", "table_tennis");
        return m;
    }

    private static readonly (string Sport, string[] Words)[] TitleHints =
    [
        ("cycling", ["ciclismo", "cycling", " bici", "bike", "gravel", "mtb"]),
        ("running", ["running", "correr", "carrera", "trail", "maratón", "marathon"]),
        ("swimming", ["natación", "swimming", "nadar", "piscina", "swim"]),
        ("walking", ["caminar", "caminata", "senderismo", "hiking", "trekking", "marcha"]),
        ("strength", ["fuerza", "strength", "gym", "crossfit", "musculación", "pesas"]),
        ("padel", ["pádel", "padel", "tenis", "tennis", "squash"]),
    ];

    // ---- JSON helpers -------------------------------------------------------------------------------------------
    public static double? Num(JsonNode? n)
    {
        if (n is not JsonValue v) return null;
        if (v.TryGetValue<double>(out var d)) return double.IsFinite(d) ? d : null;
        if (v.TryGetValue<long>(out var l)) return l;
        if (v.TryGetValue<string>(out var s) && double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var p)) return p;
        return null;
    }

    private static double? N(JsonNode? obj, string key) => obj is JsonObject o ? Num(o[key]) : null;
    /// <summary>Python's `x or 0`: null and 0 both fall through.</summary>
    private static double Or(params double?[] values) { foreach (var v in values) if (v is not null and not 0) return v.Value; return 0; }
    private static double R(double v) => Math.Round(v, MidpointRounding.ToEven);
    private static double R(double v, int digits) => Math.Round(v, digits, MidpointRounding.ToEven);
    public static JsonNode? Val(double? v) => v is null ? null : JsonValue.Create(v.Value);
    private static JsonNode? ValOrNull(double v) => v == 0 ? null : JsonValue.Create(v);
    public static string? Str(JsonNode? n) => n is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;

    // ---- Summary ------------------------------------------------------------------------------------------------
    public static string Sport(JsonNode activity)
    {
        var raw = (Str(activity["activityType"]?["typeKey"]) ?? "other").ToLowerInvariant();
        if (SportMap.TryGetValue(raw, out var s)) return s;
        var title = (Str(activity["activityName"]) ?? "").ToLowerInvariant();
        foreach (var (sport, words) in TitleHints) if (words.Any(title.Contains)) return sport;
        return "other";
    }

    public static JsonObject NormalizeSummary(JsonNode a)
    {
        var sport = Sport(a);
        var avgSpeed = N(a, "averageSpeed") ?? 0;
        var summary = new JsonObject
        {
            ["id"] = Val(N(a, "activityId")),
            ["title"] = Str(a["activityName"]) ?? "Untitled",
            ["sport"] = sport,
            ["startTime"] = Str(a["startTimeLocal"]) ?? Str(a["startTimeGMT"]),
            ["distance"] = R((N(a, "distance") ?? 0) / 1000, 2),
            ["duration"] = R(N(a, "duration") ?? 0),
            ["movingTime"] = R(Or(N(a, "movingDuration"), N(a, "duration"))),
            ["elevationGain"] = R(N(a, "elevationGain") ?? 0),
            ["elevationLoss"] = R(Or(N(a, "elevationLoss"), N(a, "totalDescent"), N(a, "totalDescentInMeters"))),
            ["maxElevation"] = ValOrNull(R(Or(N(a, "maxElevation"), N(a, "maximumElevation"), N(a, "maxElevationInMeters")))),
            ["avgHR"] = R(N(a, "averageHR") ?? 0),
            ["maxHR"] = R(N(a, "maxHR") ?? 0),
            ["avgTemperature"] = Val(N(a, "averageTemperature")),
            ["calories"] = R(N(a, "calories") ?? 0),
            ["tss"] = Val(N(a, "trainingStressScore")),
            ["avgPace"] = avgSpeed > 0 ? R(1000 / avgSpeed) : null,
            ["avgSpeed"] = avgSpeed != 0 ? R(avgSpeed * 3.6, 1) : null,
            ["avgPower"] = ValOrNull(R(N(a, "avgPower") ?? 0)),
            ["normalizedPower"] = ValOrNull(R(N(a, "normPower") ?? 0)),
            ["avgCadence"] = ValOrNull(R(Or(N(a, "averageRunningCadenceInStepsPerMinute"), N(a, "averageBikingCadenceInRevPerMinute")))),
            ["vo2max"] = Val(N(a, "vO2MaxValue")),
            ["aerobicTE"] = Val(N(a, "aerobicTrainingEffect")),
            ["anaerobicTE"] = Val(N(a, "anaerobicTrainingEffect")),
        };
        if (N(a, "workoutId") is > 0 and var workoutId) summary["workoutId"] = Val(workoutId);
        if (sport == "swimming")
        {
            summary["swolf"] = Val(N(a, "averageSwolf"));
            summary["avgStrokesPerLength"] = Val(N(a, "averageStrokeDistance"));
        }
        return summary;
    }

    // ---- Detail sections ----------------------------------------------------------------------------------------
    public static JsonArray NormalizeSamples(JsonNode details)
    {
        var indexes = new Dictionary<string, int>();
        foreach (var d in details["metricDescriptors"]?.AsArray() ?? [])
            if (Str(d?["key"]) is { } k && N(d, "metricsIndex") is { } i) indexes[k] = (int)i;

        double? Value(JsonArray metrics, string key) =>
            indexes.TryGetValue(key, out var i) && i < metrics.Count ? Num(metrics[i]) : null;

        var samples = new List<(double time, JsonObject obj)>();
        foreach (var row in details["activityDetailMetrics"]?.AsArray() ?? [])
        {
            var metrics = row?["metrics"] as JsonArray ?? [];
            var elapsed = Value(metrics, "sumElapsedDuration");
            if (elapsed is null) continue;
            var speed = Value(metrics, "directSpeed");
            var dist = Value(metrics, "sumDistance");
            samples.Add((elapsed.Value, new JsonObject
            {
                ["time"] = elapsed.Value,
                ["distance"] = dist is null ? null : dist / 1000,
                ["elevation"] = Val(Value(metrics, "directElevation")),
                ["pace"] = speed is > 0 ? 1000 / speed : null,
                ["heartRate"] = Val(Value(metrics, "directHeartRate")),
                ["power"] = Val(Value(metrics, "directPower")),
                ["latitude"] = Val(Value(metrics, "directLatitude")),
                ["longitude"] = Val(Value(metrics, "directLongitude")),
            }));
        }
        var arr = new JsonArray();
        foreach (var (_, o) in samples.OrderBy(s => s.time)) arr.Add(o);
        return arr;
    }

    public static JsonArray NormalizeLaps(JsonArray? lapsData)
    {
        var laps = new JsonArray();
        var i = 0;
        foreach (var lap in lapsData ?? [])
        {
            i++;
            if (lap is not JsonObject l) continue;
            var isDto = l.ContainsKey("lapIndex") || l.ContainsKey("distance");
            var m = isDto ? l : l["metrics"] as JsonObject ?? new JsonObject();
            var speed = N(m, "averageSpeed") ?? 0;
            var loss = N(m, "elevationLoss");
            laps.Add(new JsonObject
            {
                ["index"] = isDto ? N(l, "lapIndex") ?? i : i,
                ["intensityType"] = Str(l["intensityType"]),
                ["distance"] = R((N(m, "distance") ?? 0) / 1000, 3),
                ["duration"] = R(isDto ? Or(N(l, "duration"), N(l, "elapsedDuration")) : N(m, "duration") ?? 0),
                ["avgHR"] = ValOrNull(R(N(m, "averageHR") ?? 0)),
                ["avgPace"] = speed > 0 ? R(1000 / speed) : null,
                ["avgSpeed"] = speed != 0 ? R(speed * 3.6, 1) : null,
                ["avgPower"] = ValOrNull(R(N(m, "avgPower") ?? 0)),
                ["elevationGain"] = R(N(m, "elevationGain") ?? 0),
                ["elevationLoss"] = loss is null ? null : R(loss.Value),
            });
        }
        return laps;
    }

    public static JsonArray NormalizeHrZones(JsonArray? zones)
    {
        var result = new JsonArray();
        foreach (var z in zones ?? [])
        {
            if (z is not JsonObject zone) continue;
            var num = N(zone, "zoneNumber") ?? N(zone, "zone");
            var seconds = Or(N(zone, "secsInZone"), N(zone, "seconds"));
            result.Add(new JsonObject
            {
                ["zone"] = Val(num),
                ["name"] = Str(zone["zoneName"]) ?? Str(zone["name"]) ?? $"Zona {num}",
                ["seconds"] = R(seconds),
                ["lowBPM"] = Val(N(zone, "zoneLowBoundary") ?? N(zone, "lowBPM")),
                ["highBPM"] = Val(N(zone, "zoneHighBoundary") ?? N(zone, "highBPM")),
            });
        }
        return result;
    }

    public static JsonArray NormalizeWorkoutBlocks(JsonNode raw)
    {
        var blocks = new JsonArray();
        foreach (var split in raw["splits"]?.AsArray() ?? [])
        {
            if (split?["lapIndexes"] is not JsonArray lapIndexes || lapIndexes.Count == 0) continue;
            var metrics = NormalizeLaps(new JsonArray(split.DeepClone()))[0]!.AsObject();
            metrics = (JsonObject)metrics.DeepClone(); // detach from the temporary array
            metrics["index"] = N(split, "messageIndex") ?? blocks.Count + 1;
            metrics["type"] = Str(split["type"]);
            metrics["lapIndexes"] = lapIndexes.DeepClone();
            blocks.Add(metrics);
        }
        return blocks;
    }

    /// <summary>
    /// Flattens a Garmin workout definition into execution-ordered steps with their target (pace sec/km, power W or HR bpm).
    /// Repeat groups are expanded so the list lines up with the activity's interval blocks.
    /// </summary>
    public static JsonArray NormalizeWorkoutTargets(JsonNode? workout)
    {
        var steps = new JsonArray();
        void Walk(JsonNode? node, int depth)
        {
            if (depth > 8) return;
            foreach (var step in node?.AsArray() ?? [])
            {
                if (step is not JsonObject s) continue;
                if (s["workoutSteps"] is JsonArray children)
                {
                    var times = (int)Math.Clamp(N(s, "numberOfIterations") ?? 1, 1, 100);
                    for (var i = 0; i < times; i++) Walk(children, depth + 1);
                    continue;
                }
                var key = Str(s["targetType"]?["workoutTargetTypeKey"]) ?? "no.target";
                var one = N(s, "targetValueOne");
                var two = N(s, "targetValueTwo");
                string? type = null;
                double? low = null, high = null;
                if (one is > 0 && two is > 0)
                {
                    var (a, b) = (Math.Min(one.Value, two.Value), Math.Max(one.Value, two.Value));
                    if (key is "pace.zone" or "speed.zone") { type = "pace"; low = R(1000 / b); high = R(1000 / a); } // m/s → sec/km
                    else if (key.StartsWith("power")) { type = "power"; low = R(a); high = R(b); }
                    else if (key.StartsWith("heart.rate")) { type = "hr"; low = R(a); high = R(b); }
                }
                steps.Add(new JsonObject
                {
                    ["stepType"] = Str(s["stepType"]?["stepTypeKey"]),
                    ["type"] = type,
                    ["low"] = Val(low),
                    ["high"] = Val(high),
                });
            }
        }
        var segments = workout?["workoutSegments"]?.AsArray() ?? [];
        foreach (var seg in segments) Walk(seg?["workoutSteps"], 0);
        return steps;
    }

    public static JsonArray NormalizeGear(JsonArray raw)
    {
        var arr = new JsonArray();
        foreach (var g in raw) if (g is JsonObject o) arr.Add(NormalizeGearItem(o));
        return arr;
    }

    public static JsonObject NormalizeGearItem(JsonNode g)
    {
        var dateEnd = (Str(g["dateEnd"]) ?? "");
        return new JsonObject
        {
            ["uuid"] = Str(g["uuid"]) ?? "",
            ["name"] = Str(g["customMakeModel"]) is { Length: > 0 } cm ? cm : Str(g["displayName"]) ?? "",
            ["type"] = Str(g["gearTypeName"]) ?? "",
            ["status"] = Str(g["gearStatusName"]) ?? "",
            ["dateBegin"] = (Str(g["dateBegin"]) ?? "")[..Math.Min(10, (Str(g["dateBegin"]) ?? "").Length)],
            ["dateEnd"] = dateEnd.Length == 0 ? null : dateEnd[..Math.Min(10, dateEnd.Length)],
            ["maxMeters"] = Val(N(g, "maximumMeters")),
            ["totalDistance"] = Val(N(g, "totalDistance")),
            ["totalActivities"] = Val(N(g, "totalActivities")),
        };
    }

    /// <summary>Returns [[lat, lon, ele?], ...] from a GPX document, thinned to ~500 points.</summary>
    public static JsonArray ParseGpx(string gpx)
    {
        var coords = new JsonArray();
        try
        {
            var settings = new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit, XmlResolver = null };
            using var reader = System.Xml.XmlReader.Create(new StringReader(gpx), settings);
            var doc = System.Xml.Linq.XDocument.Load(reader);
            foreach (var pt in doc.Descendants().Where(e => e.Name.LocalName == "trkpt"))
            {
                if (!double.TryParse(pt.Attribute("lat")?.Value, System.Globalization.CultureInfo.InvariantCulture, out var lat) ||
                    !double.TryParse(pt.Attribute("lon")?.Value, System.Globalization.CultureInfo.InvariantCulture, out var lon)) continue;
                var point = new JsonArray(lat, lon);
                var ele = pt.Elements().FirstOrDefault(e => e.Name.LocalName == "ele")?.Value;
                if (double.TryParse(ele, System.Globalization.CultureInfo.InvariantCulture, out var e2)) point.Add(R(e2, 1));
                coords.Add(point);
            }
        }
        catch (System.Xml.XmlException) { return new JsonArray(); }

        if (coords.Count > 500)
        {
            var step = coords.Count / 500;
            var thinned = new JsonArray();
            for (var i = 0; i < coords.Count; i += step) thinned.Add(coords[i]!.DeepClone());
            return thinned;
        }
        return coords;
    }
}
