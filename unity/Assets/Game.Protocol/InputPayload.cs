namespace Game.Protocol
{
    public struct WireInput
    {
        public sbyte MoveX;
        public sbyte MoveY;
        public ushort YawQ;
        public ushort PitchQ;
        public ushort Buttons;
        public byte WeaponSlot;
    }

    public static class InputPayload
    {
        public const int MaxCount = 4;
        public const ushort OneShotMask = 1 | 4 | 16 | 32 | 256; // Jump, Fire, Reload, Interact, SwitchSeat

        public static void WriteCommand(BitWriter w, in WireInput cmd)
        {
            w.WriteBits(unchecked((byte)cmd.MoveX), 8);
            w.WriteBits(unchecked((byte)cmd.MoveY), 8);
            w.WriteBits(cmd.YawQ, 16);
            w.WriteBits(cmd.PitchQ, 16);
            w.WriteBits(cmd.Buttons, 16);
            w.WriteBits(cmd.WeaponSlot, 8);
        }

        public static bool TryReadCommand(ref BitReader r, out WireInput cmd)
        {
            cmd = default;
            if (!r.TryReadBits(8, out var mx))
            {
                return false;
            }
            if (!r.TryReadBits(8, out var my))
            {
                return false;
            }
            if (!r.TryReadBits(16, out var yaw))
            {
                return false;
            }
            if (!r.TryReadBits(16, out var pitch))
            {
                return false;
            }
            if (!r.TryReadBits(16, out var buttons))
            {
                return false;
            }
            if (!r.TryReadBits(8, out var weapon))
            {
                return false;
            }
            cmd.MoveX = unchecked((sbyte)mx);
            cmd.MoveY = unchecked((sbyte)my);
            cmd.YawQ = (ushort)yaw;
            cmd.PitchQ = (ushort)pitch;
            cmd.Buttons = (ushort)buttons;
            cmd.WeaponSlot = (byte)weapon;
            return true;
        }

        public static void WriteMessage(BitWriter w, in ClientInput header, WireInput[] cmds, int count)
        {
            w.WriteBits(MessageId.ClientInput, 8);
            var h = header;
            if (count < 1)
            {
                count = 1;
            }
            if (count > MaxCount)
            {
                count = MaxCount;
            }
            h.Count = (byte)count;
            h.Encode(w);
            for (int i = 0; i < count; i++)
            {
                WriteCommand(w, in cmds[i]);
            }
        }

        public static bool TryReadMessage(ref BitReader r, out ClientInput header, WireInput[] cmds, out int count)
        {
            header = default;
            count = 0;
            if (!r.TryReadBits(8, out var id) || id != MessageId.ClientInput)
            {
                return false;
            }
            if (!ClientInput.TryDecode(ref r, out header))
            {
                return false;
            }
            count = header.Count;
            if (count < 1 || count > MaxCount)
            {
                return false;
            }
            if (cmds == null || cmds.Length < count)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (!TryReadCommand(ref r, out cmds[i]))
                {
                    return false;
                }
            }
            return true;
        }

        public static WireInput RepeatHeld(in WireInput last)
        {
            var c = last;
            c.Buttons = (ushort)(c.Buttons & ~OneShotMask);
            return c;
        }
    }
}
