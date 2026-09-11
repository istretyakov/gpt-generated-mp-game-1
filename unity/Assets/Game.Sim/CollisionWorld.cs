namespace Game.Sim
{
    public struct SimPlane
    {
        public float Nx;
        public float Ny;
        public float Nz;
        public float D;
    }

    public struct HitInfo
    {
        public bool Hit;
        public float T;
        public float Nx;
        public float Ny;
        public float Nz;
        public int PlaneIndex;
    }

    public sealed class CollisionWorld
    {
        public int PlaneCount;
        public readonly SimPlane[] Planes = new SimPlane[SimLimits.MaxCollisionPlanes];

        public static CollisionWorld FlatGround()
        {
            var w = new CollisionWorld();
            w.AddPlane(0f, 1f, 0f, 0f);
            return w;
        }

        public static CollisionWorld SlopeAlongZ(float angleDeg)
        {
            var w = new CollisionWorld();
            float rad = SimMath.DegToRad(angleDeg);
            float ny = SimMath.Cos(rad);
            float nz = -SimMath.Sin(rad);
            w.AddPlane(0f, ny, nz, 0f);
            return w;
        }

        public void AddPlane(float nx, float ny, float nz, float d)
        {
            SimVec3 n = SimMath.Normalize(new SimVec3(nx, ny, nz));
            Planes[PlaneCount] = new SimPlane { Nx = n.X, Ny = n.Y, Nz = n.Z, D = d };
            PlaneCount++;
        }

        public static CollisionWorld FlatGroundWithWallZ(float z)
        {
            var w = FlatGround();
            w.AddPlane(0f, 0f, -1f, -z);
            return w;
        }

        public HitInfo Raycast(in SimVec3 origin, in SimVec3 dir, float maxDist)
        {
            HitInfo best = default;
            best.T = 2f;
            float dl = SimMath.Length(dir);
            if (dl < SimMath.Epsilon || maxDist < SimMath.Epsilon)
            {
                return best;
            }
            SimVec3 nd = SimMath.Scale(dir, 1f / dl);
            SimVec3 disp = SimMath.Scale(nd, maxDist);
            for (int i = 0; i < PlaneCount; i++)
            {
                SimPlane p = Planes[i];
                SimVec3 pn = new SimVec3(p.Nx, p.Ny, p.Nz);
                float denom = SimMath.Dot(pn, disp);
                if (denom >= -SimMath.Epsilon)
                {
                    continue;
                }
                float sd = SimMath.Dot(pn, origin);
                sd = sd - p.D;
                float t = -sd / denom;
                if (t >= 0f && t <= 1f && t < best.T)
                {
                    best.Hit = true;
                    best.T = t;
                    best.Nx = p.Nx;
                    best.Ny = p.Ny;
                    best.Nz = p.Nz;
                    best.PlaneIndex = i;
                }
            }
            return best;
        }

        public HitInfo SweepCapsule(in SimVec3 pos, in SimVec3 disp, float radius, float height)
        {
            HitInfo best = default;
            best.T = 2f;
            float halfH = height * 0.5f;
            float inner = halfH - radius;
            if (inner < 0f)
            {
                inner = 0f;
            }
            for (int i = 0; i < PlaneCount; i++)
            {
                SimPlane p = Planes[i];
                float cy;
                if (p.Ny >= 0f)
                {
                    cy = pos.Y - inner;
                }
                else
                {
                    cy = pos.Y + inner;
                }
                SimVec3 support = new SimVec3(pos.X, cy, pos.Z);
                SimVec3 pn = new SimVec3(p.Nx, p.Ny, p.Nz);
                float sd = SimMath.Dot(pn, support);
                sd = sd - p.D;
                float denom = SimMath.Dot(pn, disp);
                bool hit = false;
                float t = 0f;
                if (sd < radius)
                {
                    hit = true;
                    t = 0f;
                }
                else if (denom < -SimMath.Epsilon)
                {
                    t = (radius - sd) / denom;
                    if (t >= 0f && t <= 1f)
                    {
                        hit = true;
                    }
                }
                if (hit && t < best.T)
                {
                    best.Hit = true;
                    best.T = t;
                    best.Nx = p.Nx;
                    best.Ny = p.Ny;
                    best.Nz = p.Nz;
                    best.PlaneIndex = i;
                }
            }
            return best;
        }

        public void Depenetrate(ref SimVec3 pos, float radius, float height)
        {
            float halfH = height * 0.5f;
            float inner = halfH - radius;
            if (inner < 0f)
            {
                inner = 0f;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < PlaneCount; i++)
                {
                    SimPlane p = Planes[i];
                    float cy;
                    if (p.Ny >= 0f)
                    {
                        cy = pos.Y - inner;
                    }
                    else
                    {
                        cy = pos.Y + inner;
                    }
                    SimVec3 support = new SimVec3(pos.X, cy, pos.Z);
                    SimVec3 pn = new SimVec3(p.Nx, p.Ny, p.Nz);
                    float sd = SimMath.Dot(pn, support);
                    sd = sd - p.D;
                    float pen = radius - sd;
                    if (pen > 0f)
                    {
                        pos = SimMath.Add(pos, SimMath.Scale(pn, pen));
                    }
                }
            }
        }
    }
}
