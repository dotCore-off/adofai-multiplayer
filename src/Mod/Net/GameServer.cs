using TournoiDelom.Protocol;

namespace TournoiDelom.Net
{
    /// <summary>
    /// Le serveur de jeu. Son adresse est écrite ici, et rien ne permet au joueur d'en choisir une autre.
    /// Seule exception, le développement local : une compilation Debug affiche un champ « Server » et accepte toutes les adresses.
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

        /// <summary>Une invitation ne doit pas emmener un joueur sur un autre serveur.</summary>
        public static bool Accepts(string address) => IsDevelopment ? Session.TryParseAddress(address, out _, out _) : address == Official;
    }
}
