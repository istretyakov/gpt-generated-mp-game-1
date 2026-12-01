using UnityEngine;

namespace Game.Presentation
{
    public struct PresentEntity
    {
        public int Slot;
        public byte Skin;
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
        readonly GameObject[,] _skinViews = new GameObject[64, 3];
        readonly int[] _activeSkins = new int[64];
        readonly AangAnimationView[] _aangAnimations = new AangAnimationView[64];
        readonly GameObject[] _vehicles = new GameObject[64];
        readonly Vector3[] _seatOffsets = new Vector3[4];
        Vector3 _vehicleCameraPosition;
        Vector3 _vehicleCameraTarget;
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
        Quaternion _lookRotation;
        bool _hasLook;
        [SerializeField] Vector3 _characterCameraPivot = new Vector3(0f, 1.6f, 0f);
        [SerializeField] float _characterCameraDistance = 5.5f;

        public void SetLook(float yawRadians, float pitchRadians)
        {
            _lookRotation = Quaternion.Euler(-pitchRadians * Mathf.Rad2Deg, yawRadians * Mathf.Rad2Deg, 0f);
            _hasLook = true;
        }

        public void Initialize()
        {
            var paths = new[] { "Characters/Aang", "Characters/Sokka", "Characters/Katara" };
            var prefabs = new GameObject[paths.Length];
            for (int skin = 0; skin < paths.Length; skin++)
            {
                prefabs[skin] = Resources.Load<GameObject>(paths[skin]);
                if (prefabs[skin] == null)
                    throw new System.InvalidOperationException("Build character prefabs using Tools/Build Prefabs/All Character Skins.");
            }
            // CLI-024: prepare character views before the first simulation frame.
            for (int i = 0; i < _players.Length; i++)
            {
                if (_players[i] != null) continue;
                var player = new GameObject("Player_" + i);
                player.transform.SetParent(transform, false);
                player.SetActive(false);
                _players[i] = player;
                _activeSkins[i] = -1;
                for (int skin = 0; skin < prefabs.Length; skin++)
                {
                    var view = Instantiate(prefabs[skin], player.transform);
                    view.name = prefabs[skin].name;
                    view.SetActive(false);
                    _skinViews[i, skin] = view;
                    if (skin == 0) _aangAnimations[i] = view.GetComponent<AangAnimationView>();
                }
            }
            var vehiclePrefab = Resources.Load<GameObject>("Vehicles/Appa");
            if (vehiclePrefab == null)
                throw new System.InvalidOperationException("Build Appa using Tools/Build Prefabs/Appa Vehicle.");
            var cameraPosition = vehiclePrefab.transform.Find("CameraPosition");
            var cameraTarget = vehiclePrefab.transform.Find("CameraTarget");
            if (cameraPosition == null || cameraTarget == null)
                throw new System.InvalidOperationException("Appa camera anchors are missing; rebuild the prefab.");
            _vehicleCameraPosition = cameraPosition.localPosition;
            _vehicleCameraTarget = cameraTarget.localPosition;
            for (int seat = 0; seat < _seatOffsets.Length; seat++)
            {
                var anchor = vehiclePrefab.transform.Find("Seats/Seat_" + seat);
                if (anchor == null) throw new System.InvalidOperationException("Appa seat anchor is missing.");
                _seatOffsets[seat] = anchor.localPosition;
            }
            for (int i = 0; i < _vehicles.Length; i++)
            {
                if (_vehicles[i] != null) continue;
                var vehicle = Instantiate(vehiclePrefab, transform);
                vehicle.name = "Vehicle_" + i;
                vehicle.SetActive(false);
                _vehicles[i] = vehicle;
            }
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
                int skin = e.Skin < _skinViews.GetLength(1) ? e.Skin : 0;
                if (_activeSkins[e.Slot] != skin)
                {
                    if (_activeSkins[e.Slot] >= 0) _skinViews[e.Slot, _activeSkins[e.Slot]].SetActive(false);
                    _skinViews[e.Slot, skin].SetActive(true);
                    _activeSkins[e.Slot] = skin;
                }
                go.SetActive(true);
                if (skin == 0 && _aangAnimations[e.Slot] != null)
                    _aangAnimations[e.Slot].Present(e.MoveState, Mathf.Sqrt(e.VelX * e.VelX + e.VelZ * e.VelZ), e.VelY);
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

        Vector3 SeatLocal(byte seat)
        {
            return _seatOffsets[Mathf.Min(seat, _seatOffsets.Length - 1)];
        }

        void LateUpdate()
        {
            PresentCamera();
        }

        public void PresentCamera()
        {
            if (_cam == null || (_localSlot < 0 && _followKind == 0))
            {
                return;
            }
            if (_followKind == 0)
            {
                Quaternion rotation = _hasLook ? _lookRotation : _followRot;
                Vector3 pivot = _followPos + _characterCameraPivot;
                _cam.SetPositionAndRotation(pivot - rotation * Vector3.forward * _characterCameraDistance, rotation);
                return;
            }
            Vector3 offset = _vehicleCameraPosition;
            Vector3 target = _vehicleCameraTarget;
            Vector3 back = _followRot * offset;
            _cam.position = _followPos + back;
            _cam.LookAt(_followPos + _followRot * target);
        }
    }
}
