using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

// Parameter names are imposed by Harmony.
#pragma warning disable IDE1006

namespace TournoiDelom.Game
{
    /// <summary>
    /// Technical settings for spectators, removed as soon as they leave the level. The game mixes sound in blocks of 256 samples (5 ms) to reduce hit
    /// latency: filming several screens is enough to miss a deadline, and the music crackles. A spectator doesn't hit anything, so they can have a
    /// larger buffer, without touching the player's preferences.
    /// </summary>
    internal static class SpectatorComfort
    {
        private const int BufferSize = 1024;
        private const int MaxFrameRate = 120;

        private static int? _buffer, _frameRate;
        private static (int Own, int Shifted)? _offset;

        /// <summary>To call right before loading the level: changing the buffer stops every sound.</summary>
        public static void Enter()
        {
            if (_frameRate == null)
            {
                int current = Application.targetFrameRate;
                _frameRate = current;
                // Beyond that, extra frames only load the machine.
                if (current <= 0 || current > MaxFrameRate) Application.targetFrameRate = MaxFrameRate;
            }
            AudioSettings.GetDSPBufferSize(out int length, out int count);
            if (_buffer == null && length < BufferSize && SetBuffer(BufferSize))
            {
                _buffer = length;
                // A longer buffer is heard later: shift the picture as much (average latency: number of blocks - 1.5).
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
            // If the audio output changed in the meantime, the game already picked another calibration.
            if (_offset is (int, int) offset && scrConductor.currentPreset.inputOffset == offset.Shifted)
                scrConductor.currentPreset.inputOffset = offset.Own;
            _offset = null;
            if (!(_buffer is int length)) return;
            _buffer = null;
            SetBuffer(length);
            ForgetSongs();
        }

        /// <summary>False while the song of a custom map is loading: the game itself doesn't wait for it.</summary>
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
        /// The game keeps external songs by file name. They don't survive a buffer change, and two maps in a row may both have a "song.ogg".
        /// </summary>
        private static void ForgetSongs()
        {
            var songs = ADOBase.audioManager.audioLib;
            var conductor = ADOBase.conductor;
            foreach (string key in songs.Keys.Where(k => k.EndsWith("*external")).ToList())
            {
                // Nothing may be reading the file when it is closed.
                if (conductor != null && conductor.song != null && conductor.song.clip == songs[key]) conductor.song.Stop();
                songs.Remove(key);
            }
            // An MP3 keeps its file open until it has been read to the end: the game couldn't open it again.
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

    /// <summary>A spectator's song is fully loaded before the start, instead of being read from disk during the map.</summary>
    [HarmonyPatch(typeof(AudioManager), nameof(AudioManager.FindOrLoadAudioClipExternal))]
    internal static class SpectatorSongPatch
    {
        private static void Prefix(ref bool stream)
        {
            if (Main.Match.IsSpectating) stream = false;
        }
    }

    /// <summary>
    /// The game menu watches the audio clock for dropouts, then doubles the buffer in the player's preferences: our own buffer change must not be
    /// taken for one.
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
