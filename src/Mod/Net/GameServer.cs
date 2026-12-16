using TournoiDelom.Protocol;

namespace TournoiDelom.Net
{
    /// <summary>
    /// The game server. Its address is written here and the player can't choose another, except in a Debug build, which shows a "Server" field and
    /// accepts any address.
    /// </summary>
    public static class GameServer
    {
        private static readonly string Official = "57.128.22.118:" + ProtocolInfo.DefaultPort;

#if DEBUG
        public static bool IsDevelopment => true;
#else
        public static bool IsDevelopment => false;
#endif

        public static string Address => IsDevelopment ? Main.Settings.Server : Official;

        /// <summary>An invitation must not take a player to another server.</summary>
        public static bool Accepts(string address) => IsDevelopment ? Session.TryParseAddress(address, out _, out _) : address == Official;
    }
}
