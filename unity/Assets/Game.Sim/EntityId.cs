namespace Game.Sim
{
    public readonly struct EntityId
    {
        public readonly ushort Slot;
        public readonly ushort Generation;

        public EntityId(ushort slot, ushort generation)
        {
            Slot = slot;
            Generation = generation;
        }
    }
}
