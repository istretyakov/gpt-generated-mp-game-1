namespace Game.Sim
{
    public static class Hitboxes
    {
        public static bool RayCapsule(in SimVec3 ro, in SimVec3 rd, float maxDist, in SimVec3 pa, in SimVec3 pb, float ra, out float tHit)
        {
            tHit = 2f;
            if (maxDist < SimMath.Epsilon || ra < SimMath.Epsilon)
            {
                return false;
            }
            SimVec3 ba = SimMath.Sub(pb, pa);
            SimVec3 oa = SimMath.Sub(ro, pa);
            float baba = SimMath.Dot(ba, ba);
            float bard = SimMath.Dot(ba, rd);
            float baoa = SimMath.Dot(ba, oa);
            float rdoa = SimMath.Dot(rd, oa);
            float oaoa = SimMath.Dot(oa, oa);
            float a = baba;
            a = a - bard * bard;
            float b = baba * rdoa;
            b = b - baoa * bard;
            float c = baba * oaoa;
            c = c - baoa * baoa;
            float ra2 = ra * ra;
            c = c - ra2 * baba;
            float t = -1f;
            if (a > SimMath.Epsilon)
            {
                float h = b * b;
                h = h - a * c;
                if (h >= 0f)
                {
                    float sh = SimMath.Sqrt(h);
                    t = -b;
                    t = t - sh;
                    t = t / a;
                    float y = baoa;
                    y = y + t * bard;
                    if (y > 0f && y < baba)
                    {
                        return AcceptT(t, maxDist, ref tHit);
                    }
                }
            }
            SimVec3 oc = oa;
            if (baoa + t * bard > baba)
            {
                oc = SimMath.Sub(ro, pb);
            }
            b = SimMath.Dot(rd, oc);
            c = SimMath.Dot(oc, oc);
            c = c - ra2;
            float hs = b * b;
            hs = hs - c;
            if (hs > 0f)
            {
                t = -b;
                t = t - SimMath.Sqrt(hs);
                return AcceptT(t, maxDist, ref tHit);
            }
            return false;
        }

        public static bool RaySphere(in SimVec3 ro, in SimVec3 rd, float maxDist, in SimVec3 c, float ra, out float tHit)
        {
            tHit = 2f;
            SimVec3 oc = SimMath.Sub(ro, c);
            float b = SimMath.Dot(rd, oc);
            float q = SimMath.Dot(oc, oc);
            q = q - ra * ra;
            float h = b * b;
            h = h - q;
            if (h < 0f)
            {
                return false;
            }
            float t = -b;
            t = t - SimMath.Sqrt(h);
            return AcceptT(t, maxDist, ref tHit);
        }

        public static bool RayObb(in SimVec3 ro, in SimVec3 rd, float maxDist, in SimVec3 center, in SimQuat q, in SimVec3 half, out float tHit)
        {
            tHit = 2f;
            SimVec3 o = SimMath.InverseRotate(q, SimMath.Sub(ro, center));
            SimVec3 d = SimMath.InverseRotate(q, rd);
            float tmin = 0f;
            float tmax = maxDist;
            if (!Slab(o.X, d.X, half.X, ref tmin, ref tmax))
            {
                return false;
            }
            if (!Slab(o.Y, d.Y, half.Y, ref tmin, ref tmax))
            {
                return false;
            }
            if (!Slab(o.Z, d.Z, half.Z, ref tmin, ref tmax))
            {
                return false;
            }
            if (tmin > maxDist || tmax < 0f)
            {
                return false;
            }
            float t = tmin;
            if (t < 0f)
            {
                t = tmax;
            }
            return AcceptT(t, maxDist, ref tHit);
        }

        public static bool RayAabb(in SimVec3 ro, in SimVec3 rd, float maxDist, in SimVec3 center, in SimVec3 half, out float tHit)
        {
            tHit = 2f;
            SimVec3 o = SimMath.Sub(ro, center);
            float tmin = 0f;
            float tmax = maxDist;
            if (!Slab(o.X, rd.X, half.X, ref tmin, ref tmax))
            {
                return false;
            }
            if (!Slab(o.Y, rd.Y, half.Y, ref tmin, ref tmax))
            {
                return false;
            }
            if (!Slab(o.Z, rd.Z, half.Z, ref tmin, ref tmax))
            {
                return false;
            }
            if (tmin > maxDist || tmax < 0f)
            {
                return false;
            }
            float t = tmin;
            if (t < 0f)
            {
                t = tmax;
            }
            return AcceptT(t, maxDist, ref tHit);
        }

        static bool Slab(float o, float d, float h, ref float tmin, ref float tmax)
        {
            if (SimMath.Abs(d) < SimMath.Epsilon)
            {
                return o >= -h && o <= h;
            }
            float inv = 1f / d;
            float t1 = (-h - o) * inv;
            float t2 = (h - o) * inv;
            if (t1 > t2)
            {
                float tmp = t1;
                t1 = t2;
                t2 = tmp;
            }
            if (t1 > tmin)
            {
                tmin = t1;
            }
            if (t2 < tmax)
            {
                tmax = t2;
            }
            return tmin <= tmax;
        }

        static bool AcceptT(float t, float maxDist, ref float tHit)
        {
            if (t < 0f || t > maxDist)
            {
                return false;
            }
            tHit = t / maxDist;
            return true;
        }
    }
}
