using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Noms de paramètres imposés par Harmony.
#pragma warning disable IDE1006

namespace TournoiDelom.Game
{
    /// <summary>
    /// Réglages techniques propres au spectateur, retirés dès qu'il quitte le niveau. Le jeu mixe le son par blocs de
    /// 256 échantillons (5 ms) pour réduire la latence des frappes ; filmer plusieurs écrans suffit à manquer une échéance,
    /// et la musique craque. Un spectateur ne frappe pas : il peut avoir un tampon plus grand, sans toucher aux préférences du joueur.
    /// </summary>
    internal static class SpectatorComfort
    {
        private const int BufferSize = 1024;
        private const int MaxFrameRate = 120;

        private static int? _buffer, _frameRate;
        private static (int Own, int Shifted)? _offset;

        /// <summary>À appeler juste avant de charger le niveau : changer de tampon coupe tous les sons en cours.</summary>
        public static void Enter()
        {
            if (_frameRate == null)
            {
                int current = Application.targetFrameRate;
                _frameRate = current;
                // Au-delà, les images supplémentaires ne font que charger la machine.
                if (current <= 0 || current > MaxFrameRate) Application.targetFrameRate = MaxFrameRate;
            }
            AudioSettings.GetDSPBufferSize(out int length, out int count);
            if (_buffer == null && length < BufferSize && SetBuffer(BufferSize))
            {
                _buffer = length;
                // Un tampon plus long s'entend plus tard : l'image est décalée d'autant (latence moyenne : nombre de blocs - 1,5).
                int own = scrConductor.currentPreset.inputOffset;
                int shifted = own + Mathf.RoundToInt((BufferSize - length) * Mathf.Max(0, count - 1.5f) * 1000f / AudioSettings.outputSampleRate);
                scrConductor.currentPreset.inputOffset = shifted;
                _offset = (own, shifted);
            }
            ForgetSongs();
        }

        public static void Exit()
        {
            if (_frameRate is int rate) Application.targetFrameRate = rate;
            _frameRate = null;
            // Si la sortie audio a changé entre-temps, le jeu a déjà choisi un autre calibrage.
            if (_offset is (int, int) offset && scrConductor.currentPreset.inputOffset == offset.Shifted)
                scrConductor.currentPreset.inputOffset = offset.Own;
            _offset = null;
            if (!(_buffer is int length)) return;
            _buffer = null;
            SetBuffer(length);
            ForgetSongs();
        }

        /// <summary>Faux tant que la musique d'une map custom se charge : le jeu, lui, n'attend pas qu'elle soit prête.</summary>
        public static bool SongReady
        {
            get
            {
                var level = ADOBase.customLevel;
                if (level == null || level.levelData == null || string.IsNullOrEmpty(level.levelData.songFilename)) return true;
                var clip = ADOBase.conductor.song.clip;
                return clip != null && clip.loadState != AudioDataLoadState.Loading;
            }
        }

        private static bool SetBuffer(int length)
        {
            try
            {
                var configuration = AudioSettings.GetConfiguration();
                configuration.dspBufferSize = length;
                return AudioSettings.Reset(configuration);
            }
            catch (Exception e)
            {
                Main.LogError(e);
                return false;
            }
        }

        /// <summary>
        /// Le jeu garde les musiques externes par nom de fichier. Elles ne survivent pas à un changement de tampon, et deux maps
        /// qui s'enchaînent peuvent toutes deux avoir un « song.ogg ».
        /// </summary>
        private static void ForgetSongs()
        {
            var songs = ADOBase.audioManager.audioLib;
            var conductor = ADOBase.conductor;
            foreach (string key in songs.Keys.Where(k => k.EndsWith("*external")).ToList())
            {
                // Plus rien ne doit lire le fichier au moment où il est fermé.
                if (conductor != null && conductor.song != null && conductor.song.clip == songs[key]) conductor.song.Stop();
                songs.Remove(key);
            }
            // Un MP3 garde son fichier ouvert tant qu'il n'a pas été lu jusqu'au bout : le jeu ne pourrait plus le rouvrir.
            foreach (var mp3 in ADOBase.audioManager.rdMP3Streams)
            {
                try
                {
                    if (Mp3Stream.GetValue(mp3) != null) CloseMp3.Invoke(mp3, null);
                }
                catch (Exception e) { Main.LogError(e); }
            }
            ADOBase.audioManager.rdMP3Streams.Clear();
        }

        private static readonly FieldInfo Mp3Stream = AccessTools.Field(typeof(RDMP3Stream), "stream");
        private static readonly MethodInfo CloseMp3 = AccessTools.Method(typeof(RDMP3Stream), "Unload");
    }

    /// <summary>La musique d'un spectateur est chargée entièrement avant le départ, au lieu d'être lue sur le disque pendant la map.</summary>
    [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.FindOrLoadAudioClipExternal))]
    internal static class SpectatorSongPatch
    {
        private static void Prefix(ref bool stream)
        {
            if (Main.Match.IsSpectating) stream = false;
        }
    }

    /// <summary>
    /// Le menu du jeu mesure l'horloge audio pour détecter les coupures et double alors le tampon dans les préférences du joueur :
    /// notre propre changement de tampon ne doit pas être pris pour une coupure.
    /// </summary>
    [HarmonyPatch(typeof(scnLevelSelect), "CheckAudioBreak")]
    internal static class AudioBreakPatch
    {
        private static bool Prefix(ref double ____audioBufferCheckTime)
        {
            if (!Main.Match.OwnsLevel) return true;
            ____audioBufferCheckTime = 0;
            return false;
        }
    }
}
