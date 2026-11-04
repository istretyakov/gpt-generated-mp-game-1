namespace Game.Protocol
{
    public static class AppearanceCodec
    {
        public static bool IsValid(byte skin) => skin <= (byte)SkinId.Katara;

        public static byte[] Encode(ushort clientId, byte skin)
        {
            var w = new BitWriter(4);
            w.WriteBits(MessageId.PlayerAppearance, 8);
            new PlayerAppearance { ClientId = clientId, Skin = skin }.Encode(w);
            return w.ToArray();
        }
    }
}
