using System;

namespace Game.Net
{
    public enum ConnectionState
    {
        Disconnected = 0,
        Connecting = 1,
        Connected = 2,
        Rejected = 3
    }

    public struct TransportStats
    {
        public float RttMs;
        public float Loss;
        public float JitterMs;
        public int BytesIn;
        public int BytesOut;
        public int PacketsIn;
        public int PacketsOut;
    }

    public interface ITransport
    {
        void Send(int channel, ReadOnlySpan<byte> payload);
        bool TryReceive(out int channel, out ReadOnlySpan<byte> payload);
        TransportStats Stats { get; }
        ConnectionState State { get; }
        void Close();
    }
}
