using System;
using System.IO;
using TournoiDelom.Installer;
using TournoiDelom.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.Game
{
    /// <summary>Looks for a new version on GitHub, and lets the installer set it up once the game is closed.</summary>
    public sealed class Updates
    {
        private readonly Session _session;
        private bool _checked;

        /// <summary>Version newer than this one, or null.</summary>
        public Version Available { get; private set; }
        public bool IsDownloading { get; private set; }

        public Updates(Session session) { _session = session; }

        /// <summary>Once per run of the game. A development build is never replaced.</summary>
        public void Check()
        {
            if (_checked || GameServer.IsDevelopment) return;
            _checked = true;
            Get(Release.LatestUrl, 15, request =>
            {
                var latest = request == null ? null : Release.Parse(request.downloadHandler.text); // no network, no message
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
                    OutsideSteam.Start(installer);
                    Application.Quit();
                }
                catch (Exception e)
                {
                    Main.LogError(e);
                    _session.Notify("The update could not be downloaded. Try again later.");
                }
            });
        }

        /// <param name="done">Receives null on failure.</param>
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
