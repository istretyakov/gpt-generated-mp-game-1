using System;
using System.IO;
using Game.Sim;
using NUnit.Framework;

namespace Game.Sim.Tests
{
    public sealed class SimMathTests
    {
        [Test]
        public void Test015_SimMathBitsMatchTable()
        {
            var path = Path.Combine(RepoPaths.Vectors, "simmath", "simmath.json");
            var json = File.ReadAllText(path);
            var cases = SplitObjects(json);
            Assert.That(cases.Count, Is.GreaterThanOrEqualTo(20));
            foreach (var c in cases)
            {
                var fn = MiniJson.ReadString(c, "fn", "");
                var x = MiniJson.ReadFloat(c, "x", 0f);
                var y = MiniJson.ReadFloat(c, "y", 0f);
                var t = MiniJson.ReadFloat(c, "t", 0f);
                var want = MiniJson.ReadUInt(c, "bits", 0);
                var got = EvalFn(fn, x, y, t);
                Assert.AreEqual(want, got, fn + " x=" + x);
            }
        }

        internal static uint EvalFn(string fn, float x, float y, float t)
        {
            float v;
            switch (fn)
            {
                case "sin": v = SimMath.Sin(x); break;
                case "cos": v = SimMath.Cos(x); break;
                case "tan": v = SimMath.Tan(x); break;
                case "atan": v = SimMath.Atan(x); break;
                case "atan2": v = SimMath.Atan2(y, x); break;
                case "asin": v = SimMath.Asin(x); break;
                case "acos": v = SimMath.Acos(x); break;
                case "sqrt": v = SimMath.Sqrt(x); break;
                case "exp": v = SimMath.Exp(x); break;
                case "log": v = SimMath.Log(x); break;
                case "pow": v = SimMath.Pow(x, y); break;
                case "lerp": v = SimMath.Lerp(x, y, t); break;
                case "clamp": v = SimMath.Clamp(x, y, t); break;
                case "movetowards": v = SimMath.MoveTowards(x, y, t); break;
                case "floor": v = SimMath.Floor(x); break;
                case "length": v = SimMath.Length(new SimVec3(x, y, t)); break;
                case "normalize_x": v = SimMath.Normalize(new SimVec3(x, y, t)).X; break;
                case "slerp_x": v = SimMath.Slerp(new SimVec3(1f, 0f, 0f), new SimVec3(0f, 1f, 0f), x).X; break;
                default: return 0;
            }
            return SimMath.FloatToBits(v);
        }

        static System.Collections.Generic.List<string> SplitObjects(string json)
        {
            var outList = new System.Collections.Generic.List<string>();
            int start = -1;
            int depth = 0;
            bool inArr = false;
            for (int i = 0; i < json.Length; i++)
            {
                char c = json[i];
                if (c == '[')
                {
                    inArr = true;
                    continue;
                }
                if (!inArr)
                {
                    continue;
                }
                if (c == '{')
                {
                    if (depth == 0)
                    {
                        start = i;
                    }
                    depth++;
                }
                else if (c == '}')
                {
                    depth--;
                    if (depth == 0 && start >= 0)
                    {
                        outList.Add(json.Substring(start, i + 1 - start));
                        start = -1;
                    }
                }
            }
            return outList;
        }
    }

    public sealed class Pcg32Tests
    {
        [Test]
        public void Test014_Pcg32MatchesTable()
        {
            var path = Path.Combine(RepoPaths.Vectors, "simmath", "pcg32.json");
            var json = File.ReadAllText(path);
            ulong seed = MiniJson.ReadUInt(json, "seed", 42);
            ulong stream = MiniJson.ReadUInt(json, "stream", 54);
            var rng = Pcg32.Seed(seed, stream);
            var innerStart = json.IndexOf('[');
            var innerEnd = json.IndexOf(']');
            var parts = json.Substring(innerStart + 1, innerEnd - innerStart - 1).Split(',');
            Assert.AreEqual(32, parts.Length);
            for (int i = 0; i < 32; i++)
            {
                uint want = uint.Parse(parts[i].Trim(), System.Globalization.CultureInfo.InvariantCulture);
                uint got = rng.NextU32();
                Assert.AreEqual(want, got, "i=" + i);
            }
        }
    }
}
