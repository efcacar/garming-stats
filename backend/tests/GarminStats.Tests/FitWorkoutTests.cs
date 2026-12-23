using System.Text.Json.Nodes;
using GarminStats.Api.Garmin;

namespace GarminStats.Tests;

public class FitWorkoutTests
{
    // Builds a tiny little-endian FIT: workout_step x2 (pace target, HR target) and three laps pointing at steps.
    private static byte[] BuildFit()
    {
        var body = new List<byte>();
        void Def(int local, int mesg, params (int num, int size, int type)[] fields)
        {
            body.Add((byte)(0x40 | local)); body.Add(0); body.Add(0);
            body.AddRange(BitConverter.GetBytes((ushort)mesg)); body.Add((byte)fields.Length);
            foreach (var f in fields) { body.Add((byte)f.num); body.Add((byte)f.size); body.Add((byte)f.type); }
        }
        void Step(ushort index, uint target, uint lo, uint hi)
        {
            body.Add(0);
            body.AddRange(BitConverter.GetBytes(index)); body.AddRange(BitConverter.GetBytes(target));
            body.AddRange(BitConverter.GetBytes(lo)); body.AddRange(BitConverter.GetBytes(hi));
        }
        void Lap(ushort step) { body.Add(1); body.AddRange(BitConverter.GetBytes(step)); }

        Def(0, 27, (254, 2, 0x84), (3, 4, 0x86), (5, 4, 0x86), (6, 4, 0x86));
        Step(0, 0, 3300, 4000);      // speed 3.3–4.0 m/s → pace 250–303 s/km
        Step(1, 1, 150 + 100, 160 + 100); // HR 150–160 bpm
        Def(1, 19, (71, 2, 0x84));
        Lap(0); Lap(1); Lap(0xFFFF);

        var header = new byte[14];
        header[0] = 14;
        BitConverter.GetBytes((uint)body.Count).CopyTo(header, 4);
        return [.. header, .. body, 0, 0];
    }

    [Fact]
    public void ParseTargets_MapsLapsToTheirWorkoutStep()
    {
        var t = FitWorkout.ParseTargets(BuildFit());
        Assert.Equal(2, t.Count); // the lap without a step has no target
        var first = t[0]!.AsObject();
        Assert.Equal(1, first["lapIndex"]!.GetValue<int>());
        Assert.Equal("pace", first["type"]!.GetValue<string>());
        Assert.Equal(250, first["low"]!.GetValue<double>());
        Assert.Equal(303, first["high"]!.GetValue<double>());
        var second = t[1]!.AsObject();
        Assert.Equal("hr", second["type"]!.GetValue<string>());
        Assert.Equal(150, second["low"]!.GetValue<double>());
        Assert.Equal(160, second["high"]!.GetValue<double>());
    }

    [Fact]
    public void ParseTargets_IgnoresGarbage() => Assert.Empty(FitWorkout.ParseTargets([1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15]));
}
