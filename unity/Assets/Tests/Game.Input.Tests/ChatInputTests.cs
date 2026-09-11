using Game.Input;
using Game.Sim;
using NUnit.Framework;

namespace Game.Input.Tests
{
    public sealed class ChatInputTests
    {
        [Test]
        public void ChatOpenKeepsZeroMoveAndHeldAim()
        {
            var col = new InputCollector();
            var a = col.Collect(1);
            col.SetChatOpen(true);
            var b = col.Collect(2);
            Assert.AreEqual(0, b.MoveX);
            Assert.AreEqual(0, b.MoveY);
            Assert.AreEqual(a.YawQ, b.YawQ);
            Assert.AreEqual(a.PitchQ, b.PitchQ);
            Assert.AreEqual(ButtonFlags.None, b.Buttons);
            col.SetChatOpen(false);
            var c = col.Collect(3);
            Assert.AreEqual(a.YawQ, c.YawQ);
            col.Dispose();
        }
    }
}
