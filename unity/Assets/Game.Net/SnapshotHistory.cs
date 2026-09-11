using Game.Protocol;

namespace Game.Net
{
    public sealed class SnapshotHistory
    {
        public const int Capacity = 32;
        readonly uint[] _ticks = new uint[Capacity];
        readonly SnapshotEntity[][] _ents = new SnapshotEntity[Capacity][];
        readonly int[] _counts = new int[Capacity];
        int _count;
        int _head;

        public SnapshotHistory()
        {
            for (int i = 0; i < Capacity; i++)
            {
                _ents[i] = new SnapshotEntity[128];
            }
        }

        public void Store(uint tick, SnapshotEntity[] src, int n)
        {
            int i = _head;
            _ticks[i] = tick;
            _counts[i] = n;
            for (int e = 0; e < n; e++)
            {
                _ents[i][e] = src[e];
            }
            _head = (_head + 1) % Capacity;
            if (_count < Capacity)
            {
                _count++;
            }
        }

        public bool TryGet(uint tick, SnapshotEntity[] dst, out int n)
        {
            n = 0;
            for (int i = 0; i < _count; i++)
            {
                if (_ticks[i] == tick)
                {
                    n = _counts[i];
                    for (int e = 0; e < n; e++)
                    {
                        dst[e] = _ents[i][e];
                    }
                    return true;
                }
            }
            return false;
        }

        public bool Contains(uint tick)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_ticks[i] == tick)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
