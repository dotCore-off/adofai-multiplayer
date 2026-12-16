using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// Les filtres d'écran du jeu avancent leur horloge à chaque rendu : une caméra filmée plusieurs fois par frame les
    /// ferait aller trop vite. Retient leur heure, et la remet en place à la demande ou à la fin.
    /// </summary>
    internal sealed class FilterClocks : IDisposable
    {
        private static readonly Dictionary<Type, FieldInfo> Clocks = new Dictionary<Type, FieldInfo>();

        private readonly List<(MonoBehaviour Filter, FieldInfo Clock, object Time)> _filters = new List<(MonoBehaviour, FieldInfo, object)>();

        public FilterClocks() { }

        public FilterClocks(Camera camera) { Add(camera); }

        public void Clear() => _filters.Clear();

        public void Add(Camera camera)
        {
            foreach (var filter in camera.GetComponents<MonoBehaviour>())
                if (filter != null && filter.enabled && ClockOf(filter.GetType()) is FieldInfo clock) _filters.Add((filter, clock, clock.GetValue(filter)));
        }

        public void Rewind()
        {
            foreach (var (filter, clock, time) in _filters) clock.SetValue(filter, time);
        }

        public void Dispose() => Rewind();

        private static FieldInfo ClockOf(Type type)
        {
            if (!Clocks.TryGetValue(type, out var field))
                Clocks[type] = field = type.GetField("TimeX", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field;
        }
    }
}
