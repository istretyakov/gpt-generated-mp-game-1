using UnityEngine;

namespace Game.Presentation
{
    public struct PresentEntity
    {
        public int Slot;
        public bool Visible;
        public bool Local;
        public bool IsVehicle;
        public bool IsProjectile;
        public bool IsProp;
        public Vector3 Position;
        public float Yaw;
        public float Qx, Qy, Qz, Qw;
        public float VelX, VelY, VelZ;
        public byte SeatIndex;
        public ushort SeatVehicleSlot;
        public byte MoveState;
    }

    public sealed class PresentationRoot : MonoBehaviour
    {
        readonly GameObject[] _players = new GameObject[64];
        readonly GameObject[] _vehicles = new GameObject[64];
        readonly GameObject[] _projectiles = new GameObject[32];
        readonly GameObject[] _props = new GameObject[32];
        readonly bool[] _usedP = new bool[64];
        readonly bool[] _usedV = new bool[64];
        readonly bool[] _usedPr = new bool[32];
        readonly bool[] _usedR = new bool[32];
        readonly CombatFx _fx = new CombatFx();
        readonly Vector3[] _vehPos = new Vector3[64];
        readonly Quaternion[] _vehRot = new Quaternion[64];
        readonly bool[] _hasVeh = new bool[64];
        Transform _cam;
        int _localSlot = -1;
        int _followKind; // 0 player 1 vehicle
        Vector3 _followPos;
        Quaternion _followRot;

        public void Initialize()
        {
            if (Camera.main == null)
            {
                var camGo = new GameObject("Main Camera");
                camGo.tag = "MainCamera";
                camGo.AddComponent<Camera>();
                camGo.AddComponent<AudioListener>();
                camGo.transform.position = new Vector3(0f, 4f, -8f);
            }
            _cam = Camera.main.transform;
            if (FindAnyObjectByType<Light>() == null)
            {
                var light = new GameObject("Directional Light");
                var l = light.AddComponent<Light>();
                l.type = LightType.Directional;
                light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            }
        }

        public CombatFx Fx => _fx;

        public void Apply(PresentEntity[] ents, int count)
        {
            for (int i = 0; i < 64; i++)
            {
                _usedP[i] = false;
                _usedV[i] = false;
                _hasVeh[i] = false;
            }
            for (int i = 0; i < 32; i++)
            {
                _usedPr[i] = false;
                _usedR[i] = false;
            }
            _localSlot = -1;
            _followKind = 0;

            // CLI-022: vehicles first.
            for (int i = 0; i < count; i++)
            {
                var e = ents[i];
                if (!e.Visible || !e.IsVehicle)
                {
                    continue;
                }
                int vs = e.Slot - 64;
                if (vs < 0 || vs >= 64)
                {
                    continue;
                }
                _usedV[vs] = true;
                var go = _vehicles[vs];
                if (go == null)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "Vehicle_" + vs;
                    go.transform.localScale = new Vector3(1.8f, 1.1f, 4.4f);
                    var r = go.GetComponent<Renderer>();
                    if (r != null)
                    {
                        var block = new MaterialPropertyBlock();
                        block.SetColor("_BaseColor", new Color(0.15f, 0.15f, 0.18f));
                        block.SetColor("_Color", new Color(0.15f, 0.15f, 0.18f));
                        r.SetPropertyBlock(block);
                    }
                    _vehicles[vs] = go;
                }
                go.SetActive(true);
                Quaternion rot;
                float qn = e.Qx * e.Qx + e.Qy * e.Qy + e.Qz * e.Qz + e.Qw * e.Qw;
                if (qn > 0.01f)
                {
                    rot = new Quaternion(e.Qx, e.Qy, e.Qz, e.Qw);
                }
                else
                {
                    rot = Quaternion.Euler(0f, e.Yaw * Mathf.Rad2Deg, 0f);
                }
                go.transform.SetPositionAndRotation(e.Position, rot);
                _vehPos[vs] = e.Position;
                _vehRot[vs] = rot;
                _hasVeh[vs] = true;
                if (e.Local)
                {
                    _followKind = 1;
                    _followPos = e.Position;
                    _followRot = rot;
                }
            }

            for (int i = 0; i < count; i++)
            {
                var e = ents[i];
                if (!e.Visible || !e.IsProjectile)
                {
                    continue;
                }
                int ps = e.Slot - 128;
                if (ps < 0 || ps >= 32)
                {
                    continue;
                }
                _usedPr[ps] = true;
                var go = _projectiles[ps];
                if (go == null)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                    go.name = "Projectile_" + ps;
                    go.transform.localScale = Vector3.one * 0.22f;
                    _projectiles[ps] = go;
                }
                go.SetActive(true);
                go.transform.position = e.Position;
            }

            for (int i = 0; i < count; i++)
            {
                var e = ents[i];
                if (!e.Visible || !e.IsProp)
                {
                    continue;
                }
                int rs = e.Slot - 160;
                if (rs < 0 || rs >= 32)
                {
                    continue;
                }
                _usedR[rs] = true;
                var go = _props[rs];
                if (go == null)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    go.name = "Prop_" + rs;
                    _props[rs] = go;
                }
                go.SetActive(true);
                float hx = Mathf.Max(0.1f, e.VelX);
                float hy = Mathf.Max(0.1f, e.VelY);
                float hz = Mathf.Max(0.1f, e.VelZ);
                go.transform.SetPositionAndRotation(e.Position, Quaternion.identity);
                go.transform.localScale = new Vector3(hx * 2f, hy * 2f, hz * 2f);
            }

            // Then characters; seated attach after vehicle pose (CLI-023).
            for (int i = 0; i < count; i++)
            {
                var e = ents[i];
                if (!e.Visible || e.IsVehicle || e.Slot < 0 || e.Slot >= 64)
                {
                    continue;
                }
                _usedP[e.Slot] = true;
                var go = _players[e.Slot];
                if (go == null)
                {
                    go = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                    go.name = "Player_" + e.Slot;
                    _players[e.Slot] = go;
                }
                go.SetActive(true);
                Vector3 pos = e.Position;
                Quaternion rot = Quaternion.Euler(0f, e.Yaw * Mathf.Rad2Deg, 0f);
                if (e.MoveState == 5 && e.SeatVehicleSlot != 0xFFFF && e.SeatVehicleSlot < 64 && _hasVeh[e.SeatVehicleSlot])
                {
                    Vector3 localSeat = SeatLocal(e.SeatIndex);
                    pos = _vehPos[e.SeatVehicleSlot] + _vehRot[e.SeatVehicleSlot] * localSeat;
                    rot = _vehRot[e.SeatVehicleSlot];
                }
                go.transform.SetPositionAndRotation(pos, rot);
                if (e.Local)
                {
                    _localSlot = e.Slot;
                    if (_followKind == 0)
                    {
                        _followPos = pos;
                        _followRot = rot;
                    }
                    var r = go.GetComponent<Renderer>();
                    if (r != null)
                    {
                        var block = new MaterialPropertyBlock();
                        r.GetPropertyBlock(block);
                        block.SetColor("_BaseColor", new Color(0.2f, 0.6f, 1f));
                        block.SetColor("_Color", new Color(0.2f, 0.6f, 1f));
                        r.SetPropertyBlock(block);
                    }
                }
            }
            for (int i = 0; i < 64; i++)
            {
                if (_players[i] != null && !_usedP[i])
                {
                    _players[i].SetActive(false);
                }
                if (_vehicles[i] != null && !_usedV[i])
                {
                    _vehicles[i].SetActive(false);
                }
            }
            for (int i = 0; i < 32; i++)
            {
                if (_projectiles[i] != null && !_usedPr[i])
                {
                    _projectiles[i].SetActive(false);
                }
                if (_props[i] != null && !_usedR[i])
                {
                    _props[i].SetActive(false);
                }
            }
        }

        static Vector3 SeatLocal(byte seat)
        {
            switch (seat)
            {
                case 0: return new Vector3(-0.40f, 0.12f, 0.20f);
                case 1: return new Vector3(0.40f, 0.12f, 0.20f);
                case 2: return new Vector3(-0.40f, 0.12f, -0.75f);
                default: return new Vector3(0.40f, 0.12f, -0.75f);
            }
        }

        void LateUpdate()
        {
            if (_cam == null || (_localSlot < 0 && _followKind == 0))
            {
                return;
            }
            float dist = _followKind == 1 ? 8.5f : 5.5f;
            float height = _followKind == 1 ? 2.2f : 1.6f;
            Vector3 back = _followRot * new Vector3(0f, height, -dist);
            _cam.position = _followPos + back;
            _cam.LookAt(_followPos + Vector3.up * 1.2f);
        }
    }
}
