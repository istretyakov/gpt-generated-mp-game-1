namespace Game.App
{
    public enum GameMode
    {
        SinglePlayer = 0,
        NetworkClient = 1,
        DedicatedServer = 2
    }

    public sealed class LaunchArgs
    {
        public GameMode Mode;
        public string Address = "127.0.0.1:7777";
        public string Nickname = "player";
        public string Password = "";
        public string MapName = "empty";
        public byte Skin;
    }

    public static class LaunchRequest
    {
        public static LaunchArgs Pending;
    }
}
