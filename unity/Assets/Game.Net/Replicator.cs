using System;
using Game.Protocol;
using Game.Sim;

namespace Game.Net
{
    public sealed class Replicator
    {
        readonly SnapshotEntity[] _scratch = new SnapshotEntity[SimLimits.MaxEntities];
        readonly SnapshotEntity[] _baseline = new SnapshotEntity[SimLimits.MaxEntities];
        readonly SnapshotEntity[] _store = new SnapshotEntity[SimLimits.MaxEntities];
        readonly SnapshotMessage _msg = new SnapshotMessage();
        readonly BitWriter _writer = new BitWriter(1200);

        public int MaxPacketBytes = 1200;

        public ReadOnlySpan<byte> Encode(in WorldState world, ushort localSlot, uint ackedInputTick,
            sbyte bufferHealth, uint ackSnapshotTick, SnapshotHistory history, bool forceFull)
        {
            int baseCount = 0;
            bool haveBase = ackSnapshotTick != 0 && history.TryGet(ackSnapshotTick, _baseline, out baseCount);
            bool full = forceFull || ackSnapshotTick == 0 || !haveBase;
            _msg.Clear();
            _msg.ServerTick = unchecked((uint)world.Tick);
            _msg.BaselineTick = full ? 0u : ackSnapshotTick;
            _msg.AckedInputTick = ackedInputTick;
            _msg.InputBufferHealth = bufferHealth;
            _msg.Flags = full ? SnapshotFlags.Full : (byte)0;

            int n = 0;
            for (int a = 0; a < world.ActivePlayerCount; a++)
            {
                ushort slot = world.ActivePlayerSlots[a];
                ref readonly PlayerState p = ref world.Players[slot];
                if (!p.Occupied)
                {
                    continue;
                }
                var ent = EntityMapper.FromPlayer(in p, slot == localSlot, false);
                if (full)
                {
                    _scratch[n++] = ent;
                }
                else
                {
                    if (!Find(slot, _baseline, baseCount, out var prev))
                    {
                        _scratch[n++] = ent;
                    }
                    else
                    {
                        byte mask = SnapshotPayload.DiffMask(in prev, in ent);
                        if (slot == localSlot)
                        {
                            mask = SnapshotFlags.AllGroups;
                            ent.Flags |= SnapshotFlags.EntController;
                        }
                        if (mask != 0)
                        {
                            ent.ChangeMask = mask;
                            _scratch[n++] = ent;
                        }
                    }
                }
            }

            for (int a = 0; a < world.ActiveVehicleCount; a++)
            {
                ushort slot = world.ActiveVehicleSlots[a];
                ref readonly VehicleState vv = ref world.Vehicles[slot];
                if (!vv.Occupied)
                {
                    continue;
                }
                bool localDriver = vv.Seat0 == localSlot;
                var vent = EntityMapper.FromVehicle(in vv, slot, localDriver);
                if (full)
                {
                    _scratch[n++] = vent;
                    continue;
                }
                if (!Find(vent.EntityId, _baseline, baseCount, out var prevV))
                {
                    _scratch[n++] = vent;
                }
                else
                {
                    byte mask = SnapshotPayload.DiffMask(in prevV, in vent);
                    if (localDriver)
                    {
                        mask = SnapshotFlags.AllGroups;
                        vent.Flags |= SnapshotFlags.EntController;
                    }
                    if (mask != 0)
                    {
                        vent.ChangeMask = mask;
                        _scratch[n++] = vent;
                    }
                }
            }

            for (int a = 0; a < world.ActiveProjectileCount; a++)
            {
                ushort slot = world.ActiveProjectileSlots[a];
                if (slot >= SimLimits.MaxNetProjectiles)
                {
                    continue;
                }
                ref readonly ProjectileState pr = ref world.Projectiles[slot];
                if (!pr.Occupied)
                {
                    continue;
                }
                var pent = EntityMapper.FromProjectile(in pr, slot);
                AppendEntity(pent, full, _baseline, baseCount, ref n);
            }

            for (int a = 0; a < world.ActivePropCount; a++)
            {
                ushort slot = world.ActivePropSlots[a];
                if (slot >= SimLimits.MaxNetProps)
                {
                    continue;
                }
                ref readonly PropState rp = ref world.Props[slot];
                if (!rp.Occupied)
                {
                    continue;
                }
                var rent = EntityMapper.FromProp(in rp, slot);
                AppendEntity(rent, full, _baseline, baseCount, ref n);
            }

            if (!full)
            {
                for (int i = 0; i < baseCount; i++)
                {
                    ushort id = _baseline[i].EntityId;
                    bool still = false;
                    if (SimLimits.IsVehicleEntity(id))
                    {
                        ushort vs = SimLimits.VehicleSlotFromEntity(id);
                        still = vs < SimLimits.MaxVehicles && world.Vehicles[vs].Occupied;
                    }
                    else if (SimLimits.IsProjectileEntity(id))
                    {
                        ushort ps = SimLimits.ProjectileSlotFromEntity(id);
                        still = ps < SimLimits.MaxProjectiles && world.Projectiles[ps].Occupied;
                    }
                    else if (SimLimits.IsPropEntity(id))
                    {
                        ushort rs = SimLimits.PropSlotFromEntity(id);
                        still = rs < SimLimits.MaxProps && world.Props[rs].Occupied;
                    }
                    else
                    {
                        for (int a = 0; a < world.ActivePlayerCount; a++)
                        {
                            if (world.ActivePlayerSlots[a] == id && world.Players[id].Occupied)
                            {
                                still = true;
                                break;
                            }
                        }
                    }
                    if (!still && _msg.RemovedCount < _msg.Removed.Length)
                    {
                        _msg.Removed[_msg.RemovedCount++] = new SnapshotRemoved
                        {
                            EntityId = id,
                            Generation = _baseline[i].Generation,
                            Reason = SnapshotFlags.RemovedDestroyed
                        };
                    }
                }
            }

            _msg.EntityCount = n;
            for (int i = 0; i < n; i++)
            {
                _msg.Entities[i] = _scratch[i];
            }

            _writer.Reset();
            SnapshotPayload.WriteMessage(_writer, _msg);
            if (_writer.ByteCount > MaxPacketBytes)
            {
                _msg.EntityCount = 1;
                for (int i = 0; i < n; i++)
                {
                    if (_scratch[i].EntityId == localSlot)
                    {
                        _msg.Entities[0] = _scratch[i];
                        _msg.Entities[0].ChangeMask = SnapshotFlags.AllGroups;
                        break;
                    }
                }
                _msg.RemovedCount = 0;
                _writer.Reset();
                SnapshotPayload.WriteMessage(_writer, _msg);
            }

            int storeN = 0;
            for (int a = 0; a < world.ActivePlayerCount; a++)
            {
                ushort slot = world.ActivePlayerSlots[a];
                _store[storeN++] = EntityMapper.FromPlayer(in world.Players[slot], slot == localSlot, false);
            }
            for (int a = 0; a < world.ActiveVehicleCount; a++)
            {
                ushort slot = world.ActiveVehicleSlots[a];
                _store[storeN++] = EntityMapper.FromVehicle(in world.Vehicles[slot], slot, world.Vehicles[slot].Seat0 == localSlot);
            }
            for (int a = 0; a < world.ActiveProjectileCount; a++)
            {
                ushort slot = world.ActiveProjectileSlots[a];
                if (slot < SimLimits.MaxNetProjectiles && world.Projectiles[slot].Occupied)
                {
                    _store[storeN++] = EntityMapper.FromProjectile(in world.Projectiles[slot], slot);
                }
            }
            for (int a = 0; a < world.ActivePropCount; a++)
            {
                ushort slot = world.ActivePropSlots[a];
                if (slot < SimLimits.MaxNetProps && world.Props[slot].Occupied)
                {
                    _store[storeN++] = EntityMapper.FromProp(in world.Props[slot], slot);
                }
            }
            history.Store(_msg.ServerTick, _store, storeN);
            return _writer.WrittenSpan();
        }

        void AppendEntity(SnapshotEntity ent, bool full, SnapshotEntity[] baseline, int baseCount, ref int n)
        {
            if (full)
            {
                _scratch[n++] = ent;
                return;
            }
            if (!Find(ent.EntityId, baseline, baseCount, out var prev))
            {
                _scratch[n++] = ent;
                return;
            }
            byte mask = SnapshotPayload.DiffMask(in prev, in ent);
            if (mask != 0)
            {
                ent.ChangeMask = mask;
                _scratch[n++] = ent;
            }
        }

        static bool Find(ushort slot, SnapshotEntity[] arr, int n, out SnapshotEntity e)
        {
            for (int i = 0; i < n; i++)
            {
                if (arr[i].EntityId == slot)
                {
                    e = arr[i];
                    return true;
                }
            }
            e = default;
            return false;
        }
    }
}
