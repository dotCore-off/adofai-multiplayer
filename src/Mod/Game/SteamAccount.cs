using System;
using Steamworks;
using Steamworks.Data;

namespace TournoiDelom.Game
{
    /// <summary>Steam account that runs the game.</summary>
    internal static class SteamAccount
    {
        public static string Name => SteamClient.Name;

        /// <summary>Proof that this account owns the game, for the server. Null without Steam.</summary>
        public static byte[] GetTicket()
        {
            if (!SteamMaps.Available) return null;
            try
            {
                var ticket = SteamUser.GetAuthSessionTicket(default(NetIdentity));
                var data = ticket?.Data;
                ticket?.Cancel(); // the server only reads the signature: the session itself is not used
                return data;
            }
            catch (Exception e)
            {
                Main.Log("No Steam ticket: " + e.Message);
                return null;
            }
        }
    }
}
