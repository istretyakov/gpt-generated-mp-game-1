using System;

namespace Game.Protocol
{
    // Field quantization from docs/architecture/protocol.md, section 5 (PROTO-040). Do not change scales without a protocol bump.
    public static class Quantize
    {
        public const float Tau = 6.283185307179586f;
        public const float Pi = 3.14159274f;
        public const float HalfPi = 1.57079637f;

        public const int PosXzBits = 18;
        public const int PosYBits = 16;
        public const int PosXzCoarseBits = 12;
        public const int VelBits = 14;
        public const int YawBits = 12;
        public const int PitchBits = 10;
        public const int HpBits = 7;
        public const int MoveBits = 3;
        public const int SeatBits = 3;
        public const int AngVelBits = 11;
        public const int QuatCompBits = 11;
        public const int SteerBits = 8;
        public const int VehHpBits = 8;
        public const int VehicleSlotBits = 6;
        public const float AngVelRange = 16f;
        public const float AngVelScale = 32f;
        public const float QuatMaxComp = 0.70710678f;
        public const float SteerMaxDeg = 40f;

        public const float PosScale = 128f;
        public const float PosCoarseScale = 16f;
        public const float VelScale = 64f;
        public const float WorldHalfXz = 1024f;
        public const float WorldHalfY = 256f;
        public const float VelRange = 128f;

        public static uint PosXZ(float x)
        {
            return ClampU((int)Math.Round((x + WorldHalfXz) * PosScale), (1 << PosXzBits) - 1);
        }

        public static float PosXZFrom(uint q)
        {
            return q / PosScale - WorldHalfXz;
        }

        public static float PosXZFrom(ulong q) => PosXZFrom((uint)q);

        public static uint PosXZCoarse(float x)
        {
            return ClampU((int)Math.Round((x + WorldHalfXz) * PosCoarseScale), (1 << PosXzCoarseBits) - 1);
        }

        public static float PosXZCoarseFrom(uint q)
        {
            return q / PosCoarseScale - WorldHalfXz;
        }

        public static float PosXZCoarseFrom(ulong q) => PosXZCoarseFrom((uint)q);

        public static uint PosY(float y)
        {
            return ClampU((int)Math.Round((y + WorldHalfY) * PosScale), (1 << PosYBits) - 1);
        }

        public static float PosYFrom(uint q)
        {
            return q / PosScale - WorldHalfY;
        }

        public static float PosYFrom(ulong q) => PosYFrom((uint)q);

        public static uint Vel(float v)
        {
            return ClampU((int)Math.Round((v + VelRange) * VelScale), (1 << VelBits) - 1);
        }

        public static float VelFrom(uint q)
        {
            return q / VelScale - VelRange;
        }

        public static float VelFrom(ulong q) => VelFrom((uint)q);

        public static uint Yaw12(float yawRad)
        {
            float t = yawRad / Tau;
            t -= (float)Math.Floor(t);
            return (uint)((int)Math.Round(t * 4096f) & 4095);
        }

        public static float Yaw12From(uint q)
        {
            return q * (Tau / 4096f);
        }

        public static float Yaw12From(ulong q) => Yaw12From((uint)q);

        public static uint Pitch10(float pitchRad)
        {
            float n = (pitchRad + HalfPi) / Pi;
            return ClampU((int)Math.Round(n * 1023f), 1023);
        }

        public static float Pitch10From(uint q)
        {
            return q * (Pi / 1023f) - HalfPi;
        }

        public static float Pitch10From(ulong q) => Pitch10From((uint)q);

        public static uint Hp(float hp)
        {
            int v = (int)Math.Round(hp);
            if (v < 0)
            {
                v = 0;
            }
            if (v > 100)
            {
                v = 100;
            }
            return (uint)v;
        }

        public static float HpFrom(uint q)
        {
            return q;
        }

        public static float HpFrom(ulong q) => HpFrom((uint)q);

        public static uint Time8(float seconds)
        {
            return ClampU((int)Math.Round(seconds * 1000f), 255);
        }

        public static float Time8From(uint q)
        {
            return q / 1000f;
        }

        public static float Time8From(ulong q) => Time8From((uint)q);

        public static uint Speed14(float speed)
        {
            if (speed < 0f)
            {
                speed = 0f;
            }
            return ClampU((int)Math.Round(speed * VelScale), (1 << VelBits) - 1);
        }

        public static float Speed14From(uint q)
        {
            return q / VelScale;
        }

        public static float Speed14From(ulong q) => Speed14From((uint)q);

        public static float SnapPosX(float x) => PosXZFrom(PosXZ(x));
        public static float SnapPosY(float y) => PosYFrom(PosY(y));
        public static float SnapPosZ(float z) => PosXZFrom(PosXZ(z));
        public static float SnapVel(float v) => VelFrom(Vel(v));
        public static float SnapYaw(float y) => Yaw12From(Yaw12(y));
        public static float SnapPitch(float p) => Pitch10From(Pitch10(p));

        public static uint AngVel(float w)
        {
            return ClampU((int)Math.Round((w + AngVelRange) * AngVelScale), (1 << AngVelBits) - 1);
        }

        public static float AngVelFrom(uint q)
        {
            return q / AngVelScale - AngVelRange;
        }

        public static float AngVelFrom(ulong q) => AngVelFrom((uint)q);

        public static float SnapAngVel(float w) => AngVelFrom(AngVel(w));

        public static uint Steer8(float rad)
        {
            float deg = rad * (180f / Pi);
            float n = (deg + SteerMaxDeg) * 2f;
            return ClampU((int)Math.Round(n), 160);
        }

        public static float Steer8From(uint q)
        {
            float deg = q * 0.5f - SteerMaxDeg;
            return deg * (Pi / 180f);
        }

        public static float Steer8From(ulong q) => Steer8From((uint)q);

        public static uint VehHp(float hp)
        {
            int v = (int)Math.Round(hp / 4f);
            if (v < 0)
            {
                v = 0;
            }
            if (v > 250)
            {
                v = 250;
            }
            return (uint)v;
        }

        public static float VehHpFrom(uint q)
        {
            return q * 4f;
        }

        public static float VehHpFrom(ulong q) => VehHpFrom((uint)q);

        public static void QuatSmallestThree(float x, float y, float z, float w, out uint index, out uint a, out uint b, out uint c)
        {
            float ax = Math.Abs(x);
            float ay = Math.Abs(y);
            float az = Math.Abs(z);
            float aw = Math.Abs(w);
            int idx = 3;
            float m = aw;
            if (ax > m)
            {
                m = ax;
                idx = 0;
            }
            if (ay > m)
            {
                m = ay;
                idx = 1;
            }
            if (az > m)
            {
                idx = 2;
            }
            if (idx == 0 && x < 0f)
            {
                x = -x;
                y = -y;
                z = -z;
                w = -w;
            }
            else if (idx == 1 && y < 0f)
            {
                x = -x;
                y = -y;
                z = -z;
                w = -w;
            }
            else if (idx == 2 && z < 0f)
            {
                x = -x;
                y = -y;
                z = -z;
                w = -w;
            }
            else if (idx == 3 && w < 0f)
            {
                x = -x;
                y = -y;
                z = -z;
                w = -w;
            }
            index = (uint)idx;
            if (idx == 0)
            {
                a = MapQuat(y);
                b = MapQuat(z);
                c = MapQuat(w);
            }
            else if (idx == 1)
            {
                a = MapQuat(x);
                b = MapQuat(z);
                c = MapQuat(w);
            }
            else if (idx == 2)
            {
                a = MapQuat(x);
                b = MapQuat(y);
                c = MapQuat(w);
            }
            else
            {
                a = MapQuat(x);
                b = MapQuat(y);
                c = MapQuat(z);
            }
        }

        public static void QuatFromSmallestThree(uint index, uint a, uint b, uint c, out float x, out float y, out float z, out float w)
        {
            float u = UnmapQuat(a);
            float v = UnmapQuat(b);
            float t = UnmapQuat(c);
            float s = 1f - u * u - v * v - t * t;
            if (s < 0f)
            {
                s = 0f;
            }
            float m = (float)Math.Sqrt(s);
            if (index == 0)
            {
                x = m;
                y = u;
                z = v;
                w = t;
            }
            else if (index == 1)
            {
                x = u;
                y = m;
                z = v;
                w = t;
            }
            else if (index == 2)
            {
                x = u;
                y = v;
                z = m;
                w = t;
            }
            else
            {
                x = u;
                y = v;
                z = t;
                w = m;
            }
        }

        public static void QuatFromSmallestThree(ulong index, ulong a, ulong b, ulong c, out float x, out float y, out float z, out float w)
        {
            QuatFromSmallestThree((uint)index, (uint)a, (uint)b, (uint)c, out x, out y, out z, out w);
        }

        static uint MapQuat(float v)
        {
            float n = (v + QuatMaxComp) / (2f * QuatMaxComp);
            return ClampU((int)Math.Round(n * 2047f), 2047);
        }

        static float UnmapQuat(uint q)
        {
            return q / 2047f * (2f * QuatMaxComp) - QuatMaxComp;
        }

        static uint ClampU(int v, int max)
        {
            if (v < 0)
            {
                return 0;
            }
            if (v > max)
            {
                return (uint)max;
            }
            return (uint)v;
        }
    }
}
