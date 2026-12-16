using System;
using System.Diagnostics;
using System.IO;
using TournoiDelom.Installer;
using TournoiDelom.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.Game
{
    /// <summary>Cherche une nouvelle version sur GitHub, et laisse l'installeur la mettre en place une fois le jeu fermé.</summary>
    public sealed class Updates
    {
        private readonly Session _session;
        private bool _checked;

        /// <summary>Version plus récente que celle-ci, ou null.</summary>
        public Version Available { get; private set; }
        public bool IsDownloading { get; private set; }

        public Updates(Session session) { _session = session; }

        /// <summary>Une seule fois par lancement du jeu. Une compilation de développement n'est jamais remplacée.</summary>
        public void Check()
        {
            if (_checked || GameServer.IsDevelopment) return;
            _checked = true;
            Get(Release.LatestUrl, 15, request =>
            {
                var latest = request == null ? null : Release.Parse(request.downloadHandler.text); // sans réseau, on ne dit rien
                if (latest > new Version(Main.Version)) Available = latest;
            });
        }

        public void Install()
        {
            if (Available == null || IsDownloading) return;
            IsDownloading = true;
            Get(Release.InstallerUrl(Available), 120, request =>
            {
                IsDownloading = false;
                try
                {
                    if (request == null) throw new IOException("The download failed.");
                    string game = Path.GetFullPath(Path.GetDirectoryName(Application.dataPath));
                    string installer = Release.Save(Release.Folder, Available, request.downloadHandler.data, game);
                    // Par l'explorateur : lancé directement, l'installeur ferait croire à Steam que le jeu tourne encore.
                    Process.Start("explorer.exe", "\"" + installer + "\"");
                    Application.Quit();
                }
                catch (Exception e)
                {
                    Main.LogError(e);
                    _session.Notify("The update could not be downloaded. Try again later.");
                }
            });
        }

        /// <param name="done">Reçoit null en cas d'échec.</param>
        private static void Get(string url, int timeout, Action<UnityWebRequest> done)
        {
            var request = UnityWebRequest.Get(url);
            request.timeout = timeout;
            request.SendWebRequest().completed += _ =>
            {
                using (request) done(request.result == UnityWebRequest.Result.Success ? request : null);
            };
        }
    }
}
