using System;
using ADOFAI;
using TournoiDelom.Protocol;
using UnityEngine;

namespace TournoiDelom.Game
{
    /// <summary>Lance un niveau du jeu avec les paramètres de la room, et remet le jeu en état ensuite.</summary>
    internal static class LevelLauncher
    {
        public static void Launch(MapInfo map, string levelPath, RoomSettings settings, bool spectating)
        {
            ResetPause();
            scrPlayerManager.SetPlayerCount(1);
            GCS.practiceMode = false;
            GCS.checkpointNum = 0;
            GCS.savedCheckpointNum = 0;
            GCS.wasInCalibration = false;
            GCS.useUnlockKeyLimiter = false;
            GCS.loadCustomFromBundle = false;
            GCS.customLevelIndex = 0;
            GCS.useNoFail = settings.NoFail || spectating; // la vue du spectateur ne doit jamais s'arrêter
            GCS.hitMarginLimit = (HitMarginLimit)settings.Limit;
            GCS.speedTrialMode = !Mathf.Approximately(settings.Speed, 1f);
            GCS.nextSpeedRun = GCS.currentSpeedTrial = settings.Speed;
            Enforce(settings, autoplay: false); // l'autoplay actif au chargement supprimerait le décompte, et donc la synchro

            if (map.Kind == MapKind.Official)
            {
                bool inScnGame = scrController.IsWorldAndLevelInternalLevel(map.Id);
                GCS.customLevelPaths = null;
                GCS.customLevelId = null;
                GCS.internalLevelName = inScnGame ? map.Id : null;
                GCS.sceneToLoad = inScnGame ? "scnGame" : map.Id;
            }
            else
            {
                GCS.internalLevelName = null;
                GCS.customLevelPaths = new[] { levelPath };
                GCS.customLevelId = map.WorkshopId != 0 ? map.WorkshopId.ToString() : map.Id;
                GCS.sceneToLoad = "scnGame";
            }
            ADOBase.audioManager.StopLoadingMP3File();
            if (spectating) SpectatorComfort.Enter();
            else SpectatorComfort.Exit();
            LoadScene();
        }

        public static void LoadScene() => ADOBase.loader.LoadSceneWithTransition(WipeDirection.StartsFromRight);

        /// <summary>Réapplique chaque frame ce que le jeu ou le joueur pourrait changer en cours de partie.</summary>
        public static void Enforce(RoomSettings settings, bool autoplay)
        {
            GCS.difficulty = (Difficulty)settings.Difficulty;
            RDC.auto = autoplay;
            if (autoplay) RDC.useOldAuto = false;
            RDC.debug = false;
        }

        public static void ReturnToMenu()
        {
            ResetPause();
            RDC.auto = false;
            GCS.customLevelPaths = null;
            GCS.customLevelId = null;
            GCS.internalLevelName = null;
            GCS.checkpointNum = 0;
            GCS.speedTrialMode = false;
            GCS.nextSpeedRun = GCS.currentSpeedTrial = 1f;
            GCS.useNoFail = false;
            GCS.hitMarginLimit = Persistence.hitMarginLimit;
            GCS.difficulty = Persistence.GetDefaultDifficulty();
            if (ADOBase.controller != null) ADOBase.controller.exitingToMainMenu = true;
            GCS.sceneToLoad = GCNS.sceneLevelSelect;
            SpectatorComfort.Exit();
            LoadScene();
        }

        private static void ResetPause()
        {
            Time.timeScale = 1f;
            AudioListener.pause = false;
        }
    }
}
