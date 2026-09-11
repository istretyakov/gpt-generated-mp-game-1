using Game.Sim;
using UnityEngine;

namespace Game.Presentation
{
    public sealed class CombatFx
    {
        struct Pending
        {
            public SimEvent Ev;
            public bool Instant;
        }

        readonly Pending[] _q = new Pending[64];
        int _qn;
        readonly GameObject[] _tracers = new GameObject[16];
        readonly float[] _tracerUntil = new float[16];
        readonly GameObject[] _phantoms = new GameObject[8];
        readonly uint[] _phantomShot = new uint[8];
        readonly ushort[] _phantomShooter = new ushort[8];
        readonly Vector3[] _phantomVel = new Vector3[8];
        GameObject _burst;

        public void Push(in SimEvent e, bool localPredicted)
        {
            if (e.Replayed)
            {
                return;
            }
            if (_qn >= _q.Length)
            {
                return;
            }
            _q[_qn++] = new Pending { Ev = e, Instant = localPredicted };
        }

        public void Tick(uint renderTick, int localSlot, PresentEntity[] views, int viewCount, float dt)
        {
            int w = 0;
            for (int i = 0; i < _qn; i++)
            {
                var p = _q[i];
                bool due = p.Instant || unchecked((uint)p.Ev.Tick) <= renderTick;
                if (!due)
                {
                    _q[w++] = p;
                    continue;
                }
                Play(in p.Ev, localSlot);
            }
            _qn = w;
            StepPhantoms(views, viewCount, dt);
            float now = Time.unscaledTime;
            for (int i = 0; i < _tracers.Length; i++)
            {
                if (_tracers[i] != null && now >= _tracerUntil[i])
                {
                    _tracers[i].SetActive(false);
                }
            }
            if (_burst != null && now > _tracerUntil[0] + 0.2f)
            {
                _burst.SetActive(false);
            }
        }

        void Play(in SimEvent e, int localSlot)
        {
            if (e.Kind == SimEventKind.Shot)
            {
                if (e.Slot == localSlot)
                {
                    SpawnTracer(e.Ox, e.Oy, e.Oz, e.Dx, e.Dy, e.Dz, 0.06f);
                    if (e.Weapon == 3)
                    {
                        SpawnPhantom(e.Slot, e.ShotIndex, new Vector3(e.Ox, e.Oy, e.Oz), new Vector3(e.Dx, e.Dy, e.Dz) * 40f);
                    }
                }
                else
                {
                    SpawnTracer(e.Ox, e.Oy, e.Oz, e.Dx, e.Dy, e.Dz, 0.08f);
                }
            }
            else if (e.Kind == SimEventKind.Impact)
            {
                SpawnBurst(new Vector3(e.Ox, e.Oy, e.Oz), 0.12f, Color.yellow);
            }
            else if (e.Kind == SimEventKind.Explosion)
            {
                SpawnBurst(new Vector3(e.Ox, e.Oy, e.Oz), Mathf.Max(0.4f, e.Amount * 0.15f), new Color(1f, 0.45f, 0.1f));
            }
        }

        void SpawnTracer(float ox, float oy, float oz, float dx, float dy, float dz, float life)
        {
            int slot = -1;
            for (int i = 0; i < _tracers.Length; i++)
            {
                if (_tracers[i] == null || !_tracers[i].activeSelf)
                {
                    slot = i;
                    break;
                }
            }
            if (slot < 0)
            {
                slot = 0;
            }
            var go = _tracers[slot];
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                go.name = "Tracer";
                Object.Destroy(go.GetComponent<Collider>());
                _tracers[slot] = go;
            }
            Vector3 o = new Vector3(ox, oy, oz);
            Vector3 d = new Vector3(dx, dy, dz);
            if (d.sqrMagnitude < 1e-6f)
            {
                d = Vector3.forward;
            }
            d.Normalize();
            go.transform.position = o + d * 4f;
            go.transform.rotation = Quaternion.LookRotation(d);
            go.transform.localScale = new Vector3(0.04f, 0.04f, 8f);
            go.SetActive(true);
            _tracerUntil[slot] = Time.unscaledTime + life;
        }

        void SpawnBurst(Vector3 p, float s, Color c)
        {
            if (_burst == null)
            {
                _burst = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                _burst.name = "FxBurst";
                Object.Destroy(_burst.GetComponent<Collider>());
            }
            _burst.transform.position = p;
            _burst.transform.localScale = Vector3.one * s;
            var r = _burst.GetComponent<Renderer>();
            if (r != null)
            {
                var block = new MaterialPropertyBlock();
                block.SetColor("_BaseColor", c);
                block.SetColor("_Color", c);
                r.SetPropertyBlock(block);
            }
            _burst.SetActive(true);
            _tracerUntil[0] = Time.unscaledTime;
        }

        void SpawnPhantom(ushort shooter, uint shot, Vector3 pos, Vector3 vel)
        {
            int i = 0;
            for (; i < _phantoms.Length; i++)
            {
                if (_phantoms[i] == null || !_phantoms[i].activeSelf)
                {
                    break;
                }
            }
            if (i >= _phantoms.Length)
            {
                i = 0;
            }
            var go = _phantoms[i];
            if (go == null)
            {
                go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                go.name = "PhantomRocket";
                go.transform.localScale = Vector3.one * 0.2f;
                Object.Destroy(go.GetComponent<Collider>());
                _phantoms[i] = go;
            }
            go.transform.position = pos;
            go.SetActive(true);
            _phantomShot[i] = shot;
            _phantomShooter[i] = shooter;
            _phantomVel[i] = vel;
        }

        void StepPhantoms(PresentEntity[] views, int viewCount, float dt)
        {
            for (int i = 0; i < _phantoms.Length; i++)
            {
                var go = _phantoms[i];
                if (go == null || !go.activeSelf)
                {
                    continue;
                }
                bool matched = false;
                for (int v = 0; v < viewCount; v++)
                {
                    if (views[v].IsProjectile && views[v].Visible)
                    {
                        matched = true;
                        go.SetActive(false);
                        break;
                    }
                }
                if (matched)
                {
                    continue;
                }
                go.transform.position += _phantomVel[i] * dt;
            }
        }
    }
}
