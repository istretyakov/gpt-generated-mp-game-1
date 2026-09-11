namespace Game.Protocol
{
    public static class ChatCodec
    {
        public static byte[] EncodeSend(ChatScope scope, ushort target, string text)
        {
            var w = new BitWriter(256);
            w.WriteBits(MessageId.ChatSend, 8);
            var m = new ChatSend { Scope = (byte)scope, TargetClientId = target, Text = text ?? "" };
            m.Encode(w);
            return w.ToArray();
        }

        public static byte[] EncodeMessage(ushort from, ChatScope scope, uint tick, string text)
        {
            var w = new BitWriter(256);
            w.WriteBits(MessageId.ChatMessage, 8);
            var m = new ChatMessage { FromClientId = from, Scope = (byte)scope, ServerTick = tick, Text = text ?? "" };
            m.Encode(w);
            return w.ToArray();
        }

        public static byte[] EncodeSystem(ChatSystemCode code, ushort actor, ushort arg)
        {
            var w = new BitWriter(32);
            w.WriteBits(MessageId.ChatSystem, 8);
            var m = new ChatSystem { Code = (byte)code, ActorClientId = actor, Arg = arg };
            m.Encode(w);
            return w.ToArray();
        }

        public static byte[] EncodePlayerJoined(ushort id, string nick)
        {
            var w = new BitWriter(64);
            w.WriteBits(MessageId.PlayerJoined, 8);
            var m = new PlayerJoined { ClientId = id, Nickname = nick ?? "" };
            m.Encode(w);
            return w.ToArray();
        }

        public static byte[] EncodePlayerLeft(ushort id, byte reason)
        {
            var w = new BitWriter(16);
            w.WriteBits(MessageId.PlayerLeft, 8);
            var m = new PlayerLeft { ClientId = id, Reason = reason };
            m.Encode(w);
            return w.ToArray();
        }

        public static byte[] EncodePlayerList(ushort[] ids, string[] nicks, int count)
        {
            var w = new BitWriter(32 + count * 40);
            w.WriteBits(MessageId.PlayerList, 8);
            var h = new PlayerList { Count = (byte)count };
            h.Encode(w);
            for (int i = 0; i < count; i++)
            {
                w.WriteBits(ids[i], 16);
                w.WriteString(i < nicks.Length ? nicks[i] : "", 24);
            }
            return w.ToArray();
        }

        public static bool TryDecodePlayerList(ref BitReader r, ushort[] ids, string[] nicks, out int count)
        {
            count = 0;
            if (!PlayerList.TryDecode(ref r, out var h))
            {
                return false;
            }
            count = h.Count;
            if (count > ids.Length || count > nicks.Length)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (!r.TryReadBits(16, out var id))
                {
                    return false;
                }
                if (!r.TryReadString(24, out var nick))
                {
                    return false;
                }
                ids[i] = (ushort)id;
                nicks[i] = nick;
            }
            return true;
        }
    }
}
