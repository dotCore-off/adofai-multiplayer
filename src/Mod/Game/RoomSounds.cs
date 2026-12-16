using System;
using System.IO;
using System.Linq;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.Game
{
    /// <summary>Sounds of the waiting room: preview of the chosen map, and a chime when everyone is ready.</summary>
    internal sealed class RoomSounds
    {
        private const float Volume = 0.8f, FadeIn = 0.8f, FadeOut = 0.3f, EndFade = 2f, MinSeconds = 5f;

        private readonly Session _session;
        private readonly GameObject _root;
        private readonly AudioSource _music, _signal;
        private AudioClip _clip;
        private UnityWebRequest _request;
        private string _path;
        private float _start, _fade;
        private bool _ready;
        private AudioSource[] _silenced = new AudioSource[0];

        public RoomSounds(Session session)
        {
            _session = session;
            _root = new GameObject("TournoiDelom Sounds");
            UnityEngine.Object.DontDestroyOnLoad(_root);
            _music = Source();
            _signal = Source();
            _signal.clip = Chime();
            session.RoomChanged += OnRoomChanged;
        }

        private AudioSource Source()
        {
            var source = _root.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.ignoreListenerPause = true;
            return source;
        }

        public void Dispose()
        {
            _session.RoomChanged -= OnRoomChanged;
            Unload();
            UnityEngine.Object.Destroy(_signal.clip);
            UnityEngine.Object.Destroy(_root);
        }

        // ---- Everyone ready ----

        private void OnRoomChanged()
        {
            var room = _session.Room;
            bool ready = room != null && room.Phase == RoomPhase.Lobby && room.Map != null
                // A host who starts the match is ready as soon as they have the map: alone, there is no one to wait for.
                && room.Members.Exists(m => !m.IsSpectator && !(room.ManualStart && m.IsHost)) && room.Members.TrueForAll(m => m.IsSpectator || m.IsReady);
            if (ready && !_ready) _signal.Play();
            _ready = ready;
        }

        /// <summary>Two bell notes, computed so that there is no file to ship.</summary>
        private static AudioClip Chime()
        {
            const int rate = 44100;
            const float second = 0.11f, length = 0.9f;
            var samples = new float[(int)(rate * length)];
            void Note(float at, float frequency)
            {
                for (int i = (int)(at * rate); i < samples.Length; i++)
                {
                    float t = (float)i / rate - at, phase = 2 * Mathf.PI * frequency * t;
                    float tone = Mathf.Sin(phase) * Mathf.Exp(-5 * t) + 0.35f * Mathf.Sin(2 * phase) * Mathf.Exp(-9 * t) + 0.12f * Mathf.Sin(3 * phase) * Mathf.Exp(-14 * t);
                    samples[i] += 0.32f * tone * Mathf.Clamp01(t / 0.004f) * Mathf.Clamp01((length - (float)i / rate) / 0.05f);
                }
            }
            Note(0, 783.99f); // G
            Note(second, 1174.66f); // D
            int position = 0;
            return AudioClip.Create("TournoiDelom Ready", samples.Length, 1, rate, false, data =>
            {
                int count = Math.Min(data.Length, samples.Length - position);
                if (count > 0) Array.Copy(samples, position, data, 0, count);
                position += data.Length;
            }, to => position = to);
        }

        // ---- Map preview ----

        /// <summary>To call every frame.</summary>
        /// <param name="path">Song to play, or null.</param>
        /// <param name="start">Start of the preview chosen by the author of the map, in seconds.</param>
        public void Update(string path, float start, float speed)
        {
            if (path != null && path != _path && _fade <= 0)
            {
                Unload();
                _path = path;
                _start = start;
                Load(path);
            }
            bool play = path != null && path == _path && _clip != null;
            _fade = Mathf.MoveTowards(_fade, play ? 1 : 0, Time.unscaledDeltaTime / (play ? FadeIn : FadeOut));
            if (!play && _fade <= 0)
            {
                if (_music.isPlaying) _music.Stop();
                Silence(false);
                return;
            }
            if (play && !_music.isPlaying) Restart();
            if (play) _music.pitch = speed; // as in the match; unchanged while fading out
            float left = (_music.clip.length - _music.time) / Mathf.Max(0.1f, _music.pitch);
            _music.volume = Volume * _fade * Mathf.Clamp01(left / EndFade);
        }

        /// <summary>A level is about to load: the game must get its music back at once.</summary>
        public void StopNow()
        {
            _fade = 0;
            _music.Stop();
            Silence(false);
        }

        /// <summary>The game starts a level: it may change the audio settings, which the loaded preview wouldn't survive.</summary>
        public void Release()
        {
            if (_path != null) Unload();
        }

        private void Restart()
        {
            Silence(true);
            _music.clip = _clip;
            _music.volume = 0;
            // Same output as the game music, so that the player's volume applies.
            _music.outputAudioMixerGroup = ADOBase.conductor?.song != null ? ADOBase.conductor.song.outputAudioMixerGroup : null;
            _music.Play();
            _music.time = _start >= 0 && _start < _clip.length - MinSeconds ? _start : 0;
        }

        /// <summary>Mutes the menu music without stopping it: the menu is timed on it.</summary>
        private void Silence(bool on)
        {
            foreach (var source in _silenced)
                if (source != null) source.mute = false;
            _silenced = !on ? new AudioSource[0] : new[]
            {
                ADOBase.conductor?.song, ADOBase.conductor?.song2, ADOBase.conductor?.song3, ADOBase.cls?.previewSongPlayer?.audioSource
            }.Where(s => s != null && !s.mute).ToArray();
            foreach (var source in _silenced) source.mute = true;
        }

        private void Load(string path)
        {
            AudioType type;
            switch (Path.GetExtension(path).ToLowerInvariant())
            {
                case ".ogg": type = AudioType.OGGVORBIS; break;
                case ".mp3": type = AudioType.MPEG; break;
                case ".wav": type = AudioType.WAV; break;
                case ".aif":
                case ".aiff": type = AudioType.AIFF; break;
                default: return;
            }
            var request = _request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, type);
            ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true; // decoded on the fly, without freezing
            request.SendWebRequest().completed += _ =>
            {
                if (request != _request) return; // another map was chosen in the meantime
                _request = null;
                try
                {
                    var clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
                    if (clip != null && clip.length >= MinSeconds) _clip = clip;
                    else if (clip != null) UnityEngine.Object.Destroy(clip);
                }
                catch (Exception e) { Main.LogError(e); } // damaged file: the room stays silent
                finally { request.Dispose(); }
            };
        }

        private void Unload()
        {
            StopNow();
            var request = _request;
            _request = null;
            if (request != null)
            {
                request.Abort();
                request.Dispose();
            }
            _music.clip = null;
            if (_clip != null) UnityEngine.Object.Destroy(_clip);
            _clip = null;
            _path = null;
        }
    }
}
