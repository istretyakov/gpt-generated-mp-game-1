namespace Game.Sim
{
    [System.Flags]
    public enum ButtonFlags : ushort
    {
        None = 0,
        Jump = 1,
        Sprint = 2,
        Fire = 4,
        AltFire = 8,
        Reload = 16,
        Interact = 32,
        Handbrake = 64,
        Horn = 128,
        SwitchSeat = 256,
        Crouch = 512
    }

    public readonly struct InputCommand
    {
        public readonly int Tick;
        public readonly sbyte MoveX;
        public readonly sbyte MoveY;
        public readonly ushort YawQ;
        public readonly ushort PitchQ;
        public readonly ButtonFlags Buttons;
        public readonly byte WeaponSlot;

        public InputCommand(int tick, sbyte moveX, sbyte moveY, ushort yawQ, ushort pitchQ, ButtonFlags buttons)
            : this(tick, moveX, moveY, yawQ, pitchQ, buttons, 0)
        {
        }

        public InputCommand(int tick, sbyte moveX, sbyte moveY, ushort yawQ, ushort pitchQ, ButtonFlags buttons, byte weaponSlot)
        {
            Tick = tick;
            MoveX = moveX;
            MoveY = moveY;
            YawQ = yawQ;
            PitchQ = pitchQ;
            Buttons = buttons;
            WeaponSlot = weaponSlot;
        }
    }

    public struct SimInputSet
    {
        public int Count;
        public ushort[] Slots;
        public InputCommand[] Commands;

        public static SimInputSet Create()
        {
            return new SimInputSet
            {
                Slots = new ushort[SimLimits.MaxPlayers],
                Commands = new InputCommand[SimLimits.MaxPlayers]
            };
        }

        public void Clear()
        {
            Count = 0;
        }

        public void Add(ushort slot, in InputCommand cmd)
        {
            if (Slots == null)
            {
                Slots = new ushort[SimLimits.MaxPlayers];
                Commands = new InputCommand[SimLimits.MaxPlayers];
            }
            Slots[Count] = slot;
            Commands[Count] = cmd;
            Count++;
        }
    }
}
