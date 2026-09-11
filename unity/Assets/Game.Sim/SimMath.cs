using System;
using System.Runtime.CompilerServices;

namespace Game.Sim
{
    public static class SimMath
    {
        public const float Epsilon = 1e-6f;

        public static readonly float Pi = BitsToFloat(0x40490FDB);
        public static readonly float Tau = BitsToFloat(0x40C90FDB);
        public static readonly float HalfPi = BitsToFloat(0x3FC90FDB);
        public static readonly float Ln2 = BitsToFloat(0x3F317218);
        public static readonly float InvLn2 = BitsToFloat(0x3FB8AA3B);
        public static readonly float Deg2Rad = BitsToFloat(0x3C8EFA35);
        public static readonly float Inv127 = BitsToFloat(0x3C010204);
        public static readonly float Inv16777216 = BitsToFloat(0x33800000);

        static readonly float SinC3 = BitsToFloat(0xB94CA1F9);
        static readonly float SinC2 = BitsToFloat(0x3C08839E);
        static readonly float SinC1 = BitsToFloat(0xBE2AAAA3);
        static readonly float AtanC8 = BitsToFloat(0x3B3BD74A);
        static readonly float AtanC7 = BitsToFloat(0xBC846E02);
        static readonly float AtanC6 = BitsToFloat(0x3D2FC1FE);
        static readonly float AtanC5 = BitsToFloat(0xBD9A3174);
        static readonly float AtanC4 = BitsToFloat(0x3DDA3D83);
        static readonly float AtanC3 = BitsToFloat(0xBE117FC7);
        static readonly float AtanC2 = BitsToFloat(0x3E4C5522);
        static readonly float AtanC1 = BitsToFloat(0xBEAAAA6C);
        static readonly float ExpC5 = BitsToFloat(0x3C088889);
        static readonly float ExpC4 = BitsToFloat(0x3D2AAAAB);
        static readonly float ExpC3 = BitsToFloat(0x3E2AAAAB);
        static readonly float OneHalf = BitsToFloat(0x3F000000);
        static readonly float LogC4 = BitsToFloat(0x3E4CCCCD);
        static readonly float LogC3 = BitsToFloat(0xBE800000);
        static readonly float LogC2 = BitsToFloat(0x3EAAAAAB);
        static readonly float NegHalf = BitsToFloat(0xBF000000);

        public static float BitsToFloat(uint bits)
        {
            return BitConverter.Int32BitsToSingle(unchecked((int)bits));
        }

        public static uint FloatToBits(float x)
        {
            return unchecked((uint)BitConverter.SingleToInt32Bits(x));
        }

        public static float Abs(float x)
        {
            return x < 0f ? -x : x;
        }

        public static float Min(float a, float b)
        {
            return a < b ? a : b;
        }

        public static float Max(float a, float b)
        {
            return a > b ? a : b;
        }

        public static float Sign(float x)
        {
            if (x > 0f)
            {
                return 1f;
            }
            if (x < 0f)
            {
                return -1f;
            }
            return 0f;
        }

        public static float Clamp(float x, float lo, float hi)
        {
            if (x < lo)
            {
                return lo;
            }
            if (x > hi)
            {
                return hi;
            }
            return x;
        }

        public static float Clamp01(float x)
        {
            return Clamp(x, 0f, 1f);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        public static float Madd(float a, float b, float c)
        {
            float t = a * b;
            uint bits = FloatToBits(t);
            t = BitsToFloat(bits);
            return t + c;
        }

        public static float Sqrt(float x)
        {
            if (x <= 0f)
            {
                return 0f;
            }
            uint i = FloatToBits(x);
            i = (i >> 1) + 0x1FC00000u;
            float y = BitsToFloat(i);
            float half = OneHalf;
            float t = x / y;
            t = y + t;
            y = t * half;
            t = x / y;
            t = y + t;
            y = t * half;
            t = x / y;
            t = y + t;
            y = t * half;
            t = x / y;
            t = y + t;
            y = t * half;
            return y;
        }

        public static float Floor(float x)
        {
            if (x >= 0f)
            {
                return (float)(int)x;
            }
            float t = (float)(int)x;
            if (t == x)
            {
                return t;
            }
            return t - 1f;
        }

        public static float Mod(float x, float y)
        {
            if (Abs(y) < Epsilon)
            {
                return 0f;
            }
            float q = Floor(x / y);
            float r = x - q * y;
            return r;
        }

        public static float Sin(float x)
        {
            float y = Mod(x, Tau);
            if (y < 0f)
            {
                y = y + Tau;
            }
            if (y > Pi)
            {
                y = y - Tau;
            }
            if (y > HalfPi)
            {
                y = Pi - y;
            }
            else if (y < -HalfPi)
            {
                y = -Pi - y;
            }
            float z = y * y;
            float p = SinC3;
            p = Madd(p, z, SinC2);
            p = Madd(p, z, SinC1);
            p = p * z;
            p = p * y;
            p = p + y;
            return p;
        }

        public static float Cos(float x)
        {
            return Sin(x + HalfPi);
        }

        public static float Tan(float x)
        {
            float s = Sin(x);
            float c = Cos(x);
            if (Abs(c) < Epsilon)
            {
                return Sign(s) * (1f / Epsilon);
            }
            return s / c;
        }

        public static float Atan(float x)
        {
            if (x < 0f)
            {
                return -AtanPositive(-x);
            }
            return AtanPositive(x);
        }

        static float AtanPositive(float x)
        {
            if (x > 1f)
            {
                float inv = 1f / x;
                float a = AtanPositiveLe1(inv);
                return HalfPi - a;
            }
            return AtanPositiveLe1(x);
        }

        static float AtanPositiveLe1(float x)
        {
            float z = x * x;
            float p = AtanC8;
            p = Madd(p, z, AtanC7);
            p = Madd(p, z, AtanC6);
            p = Madd(p, z, AtanC5);
            p = Madd(p, z, AtanC4);
            p = Madd(p, z, AtanC3);
            p = Madd(p, z, AtanC2);
            p = Madd(p, z, AtanC1);
            p = Madd(p, z, 1f);
            return x * p;
        }

        public static float Atan2(float y, float x)
        {
            if (Abs(x) < Epsilon)
            {
                if (y > Epsilon)
                {
                    return HalfPi;
                }
                if (y < -Epsilon)
                {
                    return -HalfPi;
                }
                return 0f;
            }
            float a = Atan(y / x);
            if (x > 0f)
            {
                return a;
            }
            if (y >= 0f)
            {
                return a + Pi;
            }
            return a - Pi;
        }

        public static float Asin(float x)
        {
            float c = Clamp(x, -1f, 1f);
            float oneMinus = 1f - c;
            float onePlus = 1f + c;
            float prod = oneMinus * onePlus;
            float s = Sqrt(prod);
            return Atan2(c, s);
        }

        public static float Acos(float x)
        {
            float c = Clamp(x, -1f, 1f);
            float oneMinus = 1f - c;
            float onePlus = 1f + c;
            float prod = oneMinus * onePlus;
            float s = Sqrt(prod);
            return Atan2(s, c);
        }

        public static float Ldexp(float x, int n)
        {
            if (x == 0f)
            {
                return 0f;
            }
            int bits = BitConverter.SingleToInt32Bits(x);
            int exp = ((bits >> 23) & 255) + n;
            if (exp <= 0)
            {
                return 0f;
            }
            if (exp >= 255)
            {
                if (x < 0f)
                {
                    return BitsToFloat(0xFF800000);
                }
                return BitsToFloat(0x7F800000);
            }
            int mag = bits & unchecked((int)0x807FFFFF);
            bits = mag | (exp << 23);
            return BitConverter.Int32BitsToSingle(bits);
        }

        public static float Exp(float x)
        {
            if (x > 80f)
            {
                return BitsToFloat(0x7F800000);
            }
            if (x < -80f)
            {
                return 0f;
            }
            float n = Floor(x * InvLn2);
            float nl = n * Ln2;
            float f = x - nl;
            float p = ExpC5;
            p = Madd(p, f, ExpC4);
            p = Madd(p, f, ExpC3);
            p = Madd(p, f, OneHalf);
            p = Madd(p, f, 1f);
            p = Madd(p, f, 1f);
            int ni = (int)n;
            return Ldexp(p, ni);
        }

        public static float Log(float x)
        {
            if (x <= Epsilon)
            {
                return -87f;
            }
            uint bits = FloatToBits(x);
            int e = (int)((bits >> 23) & 255) - 127;
            uint mant = bits & 0x7FFFFF;
            uint packed = mant | 0x3F800000;
            float m = BitsToFloat(packed);
            float z = m - 1f;
            float p = LogC4;
            p = Madd(p, z, LogC3);
            p = Madd(p, z, LogC2);
            p = Madd(p, z, NegHalf);
            p = Madd(p, z, 1f);
            p = p * z;
            float ef = (float)e;
            float eLn2 = ef * Ln2;
            return p + eLn2;
        }

        public static float Pow(float x, float y)
        {
            if (x <= 0f)
            {
                return 0f;
            }
            float l = Log(x);
            float m = y * l;
            return Exp(m);
        }

        public static float Lerp(float a, float b, float t)
        {
            float d = b - a;
            return Madd(d, t, a);
        }

        public static SimVec3 Lerp(in SimVec3 a, in SimVec3 b, float t)
        {
            return new SimVec3(
                Lerp(a.X, b.X, t),
                Lerp(a.Y, b.Y, t),
                Lerp(a.Z, b.Z, t));
        }

        public static float MoveTowards(float a, float b, float maxDelta)
        {
            float d = b - a;
            float ad = Abs(d);
            if (ad <= maxDelta)
            {
                return b;
            }
            return Madd(Sign(d), maxDelta, a);
        }

        public static SimVec3 MoveTowards(in SimVec3 a, in SimVec3 b, float maxDelta)
        {
            SimVec3 d = Sub(b, a);
            float dist = Length(d);
            if (dist <= maxDelta || dist < Epsilon)
            {
                return b;
            }
            float s = maxDelta / dist;
            return Add(a, Scale(d, s));
        }

        public static SimVec3 Add(in SimVec3 a, in SimVec3 b)
        {
            return new SimVec3(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
        }

        public static SimVec3 Sub(in SimVec3 a, in SimVec3 b)
        {
            return new SimVec3(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
        }

        public static SimVec3 Scale(in SimVec3 a, float s)
        {
            return new SimVec3(a.X * s, a.Y * s, a.Z * s);
        }

        public static float Dot(in SimVec3 a, in SimVec3 b)
        {
            float x = a.X * b.X;
            float y = a.Y * b.Y;
            float z = a.Z * b.Z;
            float s = x + y;
            s = s + z;
            return s;
        }

        public static float LengthSq(in SimVec3 a)
        {
            return Dot(a, a);
        }

        public static float Length(in SimVec3 a)
        {
            return Sqrt(LengthSq(a));
        }

        public static SimVec3 Normalize(in SimVec3 a)
        {
            float ls = LengthSq(a);
            float lim = Epsilon * Epsilon;
            if (ls < lim)
            {
                return new SimVec3(0f, 0f, 0f);
            }
            float inv = 1f / Sqrt(ls);
            return Scale(a, inv);
        }

        public static SimVec3 Slerp(in SimVec3 a, in SimVec3 b, float t)
        {
            SimVec3 na = Normalize(a);
            SimVec3 nb = Normalize(b);
            float d = Dot(na, nb);
            d = Clamp(d, -1f, 1f);
            float theta = Acos(d);
            if (Abs(theta) < Epsilon)
            {
                return Normalize(Lerp(na, nb, t));
            }
            float st = Sin(theta);
            if (Abs(st) < Epsilon)
            {
                return Normalize(Lerp(na, nb, t));
            }
            float w0 = Sin((1f - t) * theta) / st;
            float w1 = Sin(t * theta) / st;
            SimVec3 r = Add(Scale(na, w0), Scale(nb, w1));
            return Normalize(r);
        }

        public static float YawFromQuant(ushort q)
        {
            return (float)q * (Tau / 65536f);
        }

        public static float PitchFromQuant(ushort q)
        {
            return (float)q * (Pi / 65535f) - HalfPi;
        }

        public static float DegToRad(float deg)
        {
            return deg * Deg2Rad;
        }

        public static float HorizLength(in SimVec3 v)
        {
            float x = v.X * v.X;
            float z = v.Z * v.Z;
            float s = x + z;
            return Sqrt(s);
        }

        public static SimVec3 Cross(in SimVec3 a, in SimVec3 b)
        {
            float x = a.Y * b.Z;
            x = x - a.Z * b.Y;
            float y = a.Z * b.X;
            y = y - a.X * b.Z;
            float z = a.X * b.Y;
            z = z - a.Y * b.X;
            return new SimVec3(x, y, z);
        }

        public static SimQuat QuatMul(in SimQuat a, in SimQuat b)
        {
            float x0 = a.W * b.X;
            float x1 = a.X * b.W;
            float x2 = a.Y * b.Z;
            float x3 = a.Z * b.Y;
            float x = x0 + x1;
            x = x + x2;
            x = x - x3;
            float y0 = a.W * b.Y;
            float y1 = a.Y * b.W;
            float y2 = a.Z * b.X;
            float y3 = a.X * b.Z;
            float y = y0 + y1;
            y = y + y2;
            y = y - y3;
            float z0 = a.W * b.Z;
            float z1 = a.Z * b.W;
            float z2 = a.X * b.Y;
            float z3 = a.Y * b.X;
            float z = z0 + z1;
            z = z + z2;
            z = z - z3;
            float w0 = a.W * b.W;
            float w1 = a.X * b.X;
            float w2 = a.Y * b.Y;
            float w3 = a.Z * b.Z;
            float w = w0 - w1;
            w = w - w2;
            w = w - w3;
            return new SimQuat(x, y, z, w);
        }

        public static SimVec3 Rotate(in SimQuat q, in SimVec3 v)
        {
            SimVec3 u = new SimVec3(q.X, q.Y, q.Z);
            SimVec3 t = Cross(u, v);
            t = Scale(t, 2f);
            SimVec3 a = Scale(t, q.W);
            SimVec3 b = Cross(u, t);
            SimVec3 r = Add(v, a);
            r = Add(r, b);
            return r;
        }

        public static SimVec3 InverseRotate(in SimQuat q, in SimVec3 v)
        {
            return Rotate(new SimQuat(-q.X, -q.Y, -q.Z, q.W), v);
        }

        public static SimQuat NormalizeQuat(in SimQuat q)
        {
            float ls = q.X * q.X;
            ls = ls + q.Y * q.Y;
            ls = ls + q.Z * q.Z;
            ls = ls + q.W * q.W;
            float lim = Epsilon * Epsilon;
            if (ls < lim)
            {
                return SimQuat.Identity;
            }
            float inv = 1f / Sqrt(ls);
            return new SimQuat(q.X * inv, q.Y * inv, q.Z * inv, q.W * inv);
        }

        public static SimQuat IntegrateQuat(in SimQuat q, in SimVec3 omega, float dt)
        {
            SimQuat wq = new SimQuat(omega.X, omega.Y, omega.Z, 0f);
            SimQuat dq = QuatMul(wq, q);
            float h = dt * 0.5f;
            SimQuat n = new SimQuat(
                Madd(dq.X, h, q.X),
                Madd(dq.Y, h, q.Y),
                Madd(dq.Z, h, q.Z),
                Madd(dq.W, h, q.W));
            return NormalizeQuat(n);
        }

        public static SimQuat SlerpQuat(in SimQuat a, in SimQuat b, float t)
        {
            float d = a.X * b.X;
            d = d + a.Y * b.Y;
            d = d + a.Z * b.Z;
            d = d + a.W * b.W;
            SimQuat bb = b;
            if (d < 0f)
            {
                bb = new SimQuat(-b.X, -b.Y, -b.Z, -b.W);
                d = -d;
            }
            if (d > 0.9995f)
            {
                SimQuat l = new SimQuat(
                    Lerp(a.X, bb.X, t),
                    Lerp(a.Y, bb.Y, t),
                    Lerp(a.Z, bb.Z, t),
                    Lerp(a.W, bb.W, t));
                return NormalizeQuat(l);
            }
            d = Clamp(d, -1f, 1f);
            float theta = Acos(d);
            float st = Sin(theta);
            if (Abs(st) < Epsilon)
            {
                return NormalizeQuat(a);
            }
            float w0 = Sin((1f - t) * theta) / st;
            float w1 = Sin(t * theta) / st;
            return NormalizeQuat(new SimQuat(
                a.X * w0 + bb.X * w1,
                a.Y * w0 + bb.Y * w1,
                a.Z * w0 + bb.Z * w1,
                a.W * w0 + bb.W * w1));
        }

        public static float YawFromQuat(in SimQuat q)
        {
            SimVec3 f = Rotate(q, new SimVec3(0f, 0f, 1f));
            return Atan2(f.X, f.Z);
        }

        public static SimQuat QuatFromYaw(float yaw)
        {
            float h = yaw * 0.5f;
            return new SimQuat(0f, Sin(h), 0f, Cos(h));
        }

        public static SimVec3 AimDir(float yaw, float pitch)
        {
            float cp = Cos(pitch);
            float sp = Sin(pitch);
            float sy = Sin(yaw);
            float cy = Cos(yaw);
            return Normalize(new SimVec3(sy * cp, sp, cy * cp));
        }

        public static SimVec3 YawRotate(in SimVec3 local, float yaw)
        {
            float s = Sin(yaw);
            float c = Cos(yaw);
            float x = c * local.X;
            x = Madd(s, local.Z, x);
            float z = c * local.Z;
            float t = s * local.X;
            z = z - t;
            return new SimVec3(x, local.Y, z);
        }

        public static ushort YawToQuant(float yaw)
        {
            float t = yaw / Tau;
            t = t - Floor(t);
            int q = (int)(t * 65536f + 0.5f);
            return (ushort)(q & 65535);
        }

        public static ushort PitchToQuant(float pitch)
        {
            float n = (pitch + HalfPi) / Pi;
            if (n < 0f)
            {
                n = 0f;
            }
            if (n > 1f)
            {
                n = 1f;
            }
            int q = (int)(n * 65535f + 0.5f);
            if (q < 0)
            {
                q = 0;
            }
            if (q > 65535)
            {
                q = 65535;
            }
            return (ushort)q;
        }

        public static float Hermite(float p0, float v0, float p1, float v1, float t, float dt)
        {
            float t2 = t * t;
            float t3 = t2 * t;
            float h00 = 2f * t3;
            h00 = h00 - 3f * t2;
            h00 = h00 + 1f;
            float h10 = t3;
            h10 = h10 - 2f * t2;
            h10 = h10 + t;
            float h01 = -2f * t3;
            h01 = h01 + 3f * t2;
            float h11 = t3;
            h11 = h11 - t2;
            float a = p0 * h00;
            float b = (v0 * dt) * h10;
            float c = p1 * h01;
            float d = (v1 * dt) * h11;
            float s = a + b;
            s = s + c;
            s = s + d;
            return s;
        }

        public static SimVec3 Hermite(in SimVec3 p0, in SimVec3 v0, in SimVec3 p1, in SimVec3 v1, float t, float dt)
        {
            return new SimVec3(
                Hermite(p0.X, v0.X, p1.X, v1.X, t, dt),
                Hermite(p0.Y, v0.Y, p1.Y, v1.Y, t, dt),
                Hermite(p0.Z, v0.Z, p1.Z, v1.Z, t, dt));
        }
    }
}
