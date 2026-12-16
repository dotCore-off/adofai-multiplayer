using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace TournoiDelom.Game.Tournament
{
    /// <summary>
    /// The screen filters of the game advance their clock at each render: a camera filmed several times per frame would run them too fast. Remembers
    /// their time, and restores it on demand or at the end.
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
