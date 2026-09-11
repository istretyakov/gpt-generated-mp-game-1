using Game.Protocol;
using NUnit.Framework;

namespace Game.Protocol.Tests
{
    public sealed class BitPackTests
    {
        [Test]
        public void ConnectRequestRoundTrip()
        {
            var msg = new ConnectRequest
            {
                ProtocolVersion = 1,
                ConfigHash = 0x1122334455667788UL,
                MapHash = 0x99aabbccddeeff00UL,
                ClientNonce = 0x0102030405060708UL,
                Nickname = "test"
            };
            var w = new BitWriter(64);
            msg.Encode(w);
            var r = new BitReader(w.ToArray());
            Assert.IsTrue(ConnectRequest.TryDecode(ref r, out var outMsg));
            Assert.AreEqual(msg.ProtocolVersion, outMsg.ProtocolVersion);
            Assert.AreEqual(msg.ConfigHash, outMsg.ConfigHash);
            Assert.AreEqual(msg.Nickname, outMsg.Nickname);
        }
    }
}
