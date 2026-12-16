using System;
using System.IO;
using System.Linq;
using TournoiDelom.Net;
using TournoiDelom.Protocol;
using UnityEngine;
using UnityEngine.Networking;

namespace TournoiDelom.Game
{
    /// <summary>Sons de la salle d'attente : extrait de la map choisie, et signal quand tous les joueurs sont prêts.</summary>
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

        // ---- Tous prêts ----

        private void OnRoomChanged()
        {
            var room = _session.Room;
            bool ready = room != null && room.Phase == RoomPhase.Lobby && room.Map != null
                // L'host qui lance lui-même est prêt dès qu'il a la map : seul, il n'a personne à attendre.
                && room.Members.Exists(m => !m.IsSpectator && !(room.ManualStart && m.IsHost)) && room.Members.TrueForAll(m => m.IsSpectator || m.IsReady);
            if (ready && !_ready) _signal.Play();
            _ready = ready;
        }

        /// <summary>Deux notes de cloche, calculées : aucun fichier à fournir.</summary>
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
            Note(0, 783.99f);       // sol
            Note(second, 1174.66f); // ré
            int position = 0;
            return AudioClip.Create("TournoiDelom Ready", samples.Length, 1, rate, false, data =>
            {
                int count = Math.Min(data.Length, samples.Length - position);
                if (count > 0) Array.Copy(samples, position, data, 0, count);
                position += data.Length;
            }, to => position = to);
        }

        // ---- Extrait de la map ----

        /// <summary>À appeler à chaque image.</summary>
        /// <param name="path">Musique à jouer, ou null.</param>
        /// <param name="start">Début de l'extrait choisi par l'auteur de la map, en secondes.</param>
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
            if (play) _music.pitch = speed; // comme pendant la partie ; inchangée pendant le fondu de sortie
            float left = (_music.clip.length - _music.time) / Mathf.Max(0.1f, _music.pitch);
            _music.volume = Volume * _fade * Mathf.Clamp01(left / EndFade);
        }

        /// <summary>Le niveau va se charger : le jeu doit retrouver sa musique tout de suite.</summary>
        public void StopNow()
        {
            _fade = 0;
            _music.Stop();
            Silence(false);
        }

        /// <summary>Le jeu lance un niveau : il peut changer les réglages audio, et l'extrait déjà chargé n'y survivrait pas.</summary>
        public void Release()
        {
            if (_path != null) Unload();
        }

        private void Restart()
        {
            Silence(true);
            _music.clip = _clip;
            _music.volume = 0;
            // Même sortie que la musique du jeu : le réglage de volume du joueur s'applique.
            _music.outputAudioMixerGroup = ADOBase.conductor?.song != null ? ADOBase.conductor.song.outputAudioMixerGroup : null;
            _music.Play();
            _music.time = _start >= 0 && _start < _clip.length - MinSeconds ? _start : 0;
        }

        /// <summary>Coupe la musique du menu sans l'arrêter : le menu du jeu est calé dessus.</summary>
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
            ((DownloadHandlerAudioClip)request.downloadHandler).streamAudio = true; // décodée au fur et à mesure : pas de blocage
            request.SendWebRequest().completed += _ =>
            {
                if (request != _request) return; // une autre map a été choisie entre-temps
                _request = null;
                try
                {
                    var clip = request.result == UnityWebRequest.Result.Success ? DownloadHandlerAudioClip.GetContent(request) : null;
                    if (clip != null && clip.length >= MinSeconds) _clip = clip;
                    else if (clip != null) UnityEngine.Object.Destroy(clip);
                }
                catch (Exception e) { Main.LogError(e); } // fichier abîmé : la salle reste silencieuse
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
