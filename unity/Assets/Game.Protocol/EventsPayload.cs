using Game.Sim;

namespace Game.Protocol
{
    public static class EventsPayload
    {
        public const int Max = 32;

        public static void Write(BitWriter w, SimEvent[] evs, int count, bool reliableOnly)
        {
            int n = 0;
            for (int i = 0; i < count; i++)
            {
                if (Include(evs[i].Kind, reliableOnly))
                {
                    n++;
                }
            }
            if (n > Max)
            {
                n = Max;
            }
            w.WriteBits(MessageId.GameEvents, 8);
            var h = new GameEvents { Count = (byte)n };
            h.Encode(w);
            int written = 0;
            for (int i = 0; i < count && written < n; i++)
            {
                if (!Include(evs[i].Kind, reliableOnly))
                {
                    continue;
                }
                WriteOne(w, in evs[i]);
                written++;
            }
        }

        public static bool TryRead(ref BitReader r, SimEvent[] dst, out int count)
        {
            count = 0;
            if (!r.TryReadBits(8, out var id) || id != MessageId.GameEvents)
            {
                return false;
            }
            if (!GameEvents.TryDecode(ref r, out var h))
            {
                return false;
            }
            int n = h.Count;
            if (n > dst.Length)
            {
                return false;
            }
            for (int i = 0; i < n; i++)
            {
                if (!TryReadOne(ref r, out dst[i]))
                {
                    return false;
                }
            }
            count = n;
            return true;
        }

        static bool Include(SimEventKind k, bool reliable)
        {
            bool sig = k == SimEventKind.Died || k == SimEventKind.HitConfirm ||
                       k == SimEventKind.SeatChanged || k == SimEventKind.VehicleDestroyed ||
                       k == SimEventKind.PropDestroyed;
            return reliable ? sig : !sig;
        }

        static void WriteOne(BitWriter w, in SimEvent e)
        {
            w.WriteBits((byte)e.Kind, 8);
            w.WriteBits(unchecked((uint)e.Tick), 32);
            w.WriteBits(e.Slot, 16);
            w.WriteBits(e.Target, 16);
            w.WriteBits(e.Weapon, 8);
            w.WriteBits(e.Zone, 8);
            w.WriteBits(Quantize.Hp(e.Amount), Quantize.HpBits);
            w.WriteBits(e.ShotIndex, 16);
            w.WriteBits(Quantize.PosXZ(e.Ox), Quantize.PosXzBits);
            w.WriteBits(Quantize.PosY(e.Oy), Quantize.PosYBits);
            w.WriteBits(Quantize.PosXZ(e.Oz), Quantize.PosXzBits);
            w.WriteBits(Quantize.Vel(e.Dx), Quantize.VelBits);
            w.WriteBits(Quantize.Vel(e.Dy), Quantize.VelBits);
            w.WriteBits(Quantize.Vel(e.Dz), Quantize.VelBits);
        }

        static bool TryReadOne(ref BitReader r, out SimEvent e)
        {
            e = default;
            if (!r.TryReadBits(8, out var kind) || !r.TryReadBits(32, out var tick) ||
                !r.TryReadBits(16, out var slot) || !r.TryReadBits(16, out var target) ||
                !r.TryReadBits(8, out var wpn) || !r.TryReadBits(8, out var zone) ||
                !r.TryReadBits(Quantize.HpBits, out var amt) || !r.TryReadBits(16, out var si) ||
                !r.TryReadBits(Quantize.PosXzBits, out var ox) || !r.TryReadBits(Quantize.PosYBits, out var oy) ||
                !r.TryReadBits(Quantize.PosXzBits, out var oz) ||
                !r.TryReadBits(Quantize.VelBits, out var dx) || !r.TryReadBits(Quantize.VelBits, out var dy) ||
                !r.TryReadBits(Quantize.VelBits, out var dz))
            {
                return false;
            }
            e.Kind = (SimEventKind)kind;
            e.Tick = unchecked((int)tick);
            e.Slot = (ushort)slot;
            e.Target = (ushort)target;
            e.Weapon = (byte)wpn;
            e.Zone = (byte)zone;
            e.Amount = Quantize.HpFrom(amt);
            e.ShotIndex = (uint)si;
            e.Ox = Quantize.PosXZFrom(ox);
            e.Oy = Quantize.PosYFrom(oy);
            e.Oz = Quantize.PosXZFrom(oz);
            e.Dx = Quantize.VelFrom(dx);
            e.Dy = Quantize.VelFrom(dy);
            e.Dz = Quantize.VelFrom(dz);
            return true;
        }
    }
}
