using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using GatorDragonGames.JigglePhysics;
using System.Collections.Generic;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Scripts.Weather
{
    [AutoStaticsCleanup]
    public static partial class BasisWeather
    {
        public sealed class Subject
        {
            public Object Key;
            public Transform Root, Probe;
            public float ProbeHeight, Exposure = 1f;
            public double NextProbe;
            public bool Seen;
            public int[] JiggleRoots;
            public float SentWindScale = -1f;
        }
        public const float HoldSeconds = 1.5f, MaxWindSpeed = 40f, ProbeInterval = 0.4f, ProbeDistance = 80f, RefreshInterval = 0.5f, ShelteredWind = 0.15f;
        public const int ProbesPerFrame = 6;
        public static bool WindMovesJiggle = true;
        public static Vector3 WindDirection = Vector3.forward;
        public static float WindSpeed, Gust, Rain;
        public static double LastSetTime = double.NegativeInfinity;
        public static readonly List<Subject> Subjects = new();
        static readonly Dictionary<Object, Subject> subjectsByKey = new();
        static readonly List<int> rootScratch = new();
        static readonly List<JiggleRig> rigScratch = new();
        [NoAutoStaticsCleanup] static readonly RaycastHit[] hits = new RaycastHit[8];
        static double nextRefresh;
        static int probeCursor;
        static bool windSent;
        public static bool IsActive => Time.realtimeSinceStartupAsDouble - LastSetTime < HoldSeconds;
        public static void Set(Vector3 windDirection, float windSpeed, float gust, float rain)
        {
            if (float.IsFinite(windDirection.x) && float.IsFinite(windDirection.y) && float.IsFinite(windDirection.z) && windDirection.sqrMagnitude > 1e-8f)
            {
                WindDirection = windDirection.normalized;
            }
            WindSpeed = float.IsFinite(windSpeed) ? Mathf.Clamp(windSpeed, 0f, MaxWindSpeed) : 0f;
            Gust = float.IsFinite(gust) ? Mathf.Clamp01(gust) : 0f;
            Rain = float.IsFinite(rain) ? Mathf.Clamp01(rain) : 0f;
            LastSetTime = Time.realtimeSinceStartupAsDouble;
        }
        public static void Clear()
        {
            WindSpeed = 0f;
            Gust = 0f;
            Rain = 0f;
            LastSetTime = double.NegativeInfinity;
        }
        public static void Simulate()
        {
            bool active = IsActive && WindMovesJiggle && WindSpeed > 0f;
            if (!active)
            {
                SendWind(false);
                if (Subjects.Count > 0)
                {
                    Subjects.Clear();
                    subjectsByKey.Clear();
                }
                return;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= nextRefresh)
            {
                nextRefresh = now + RefreshInterval;
                RefreshSubjects();
            }
            Probe(now);
            SendWind(active);
        }
        static void SendWind(bool active)
        {
            if (!active || !WindMovesJiggle || WindSpeed <= 0f)
            {
                if (windSent)
                {
                    windSent = false;
                    JigglePhysics.SetWind(Vector3.zero, 0f);
                    JigglePhysics.ClearWindScales();
                    for (int i = 0; i < Subjects.Count; i++)
                    {
                        Subjects[i].SentWindScale = -1f;
                    }
                }
                return;
            }
            for (int i = 0; i < Subjects.Count; i++)
            {
                Subject subject = Subjects[i];
                float scale = Mathf.Lerp(ShelteredWind, 1f, subject.Exposure);
                if (Mathf.Abs(scale - subject.SentWindScale) > 0.01f)
                {
                    SendWindScale(subject, scale);
                }
            }
            windSent = true;
            JigglePhysics.SetWind(WindDirection * WindSpeed, Gust);
        }
        static void SendWindScale(Subject subject, float scale)
        {
            subject.SentWindScale = scale;
            int[] roots = subject.JiggleRoots;
            for (int i = 0; i < roots.Length; i++)
            {
                JigglePhysics.SetWindScale(roots[i], scale);
            }
        }
        static Vector3 ProbeOrigin(Subject subject)
        {
            return subject.Probe != null ? subject.Probe.position : subject.Root.position + Vector3.up * subject.ProbeHeight;
        }
        static void Probe(double now)
        {
            int count = Subjects.Count;
            if (count == 0)
            {
                return;
            }
            int budget = Mathf.Min(ProbesPerFrame, count);
            for (int step = 0; step < count && budget > 0; step++)
            {
                probeCursor = (probeCursor + 1) % count;
                Subject subject = Subjects[probeCursor];
                if (now < subject.NextProbe || subject.Root == null)
                {
                    continue;
                }
                budget--;
                subject.NextProbe = now + ProbeInterval;
                float target = IsOpenToSky(subject) ? 1f : 0f;
                subject.Exposure = Mathf.MoveTowards(subject.Exposure, target, ProbeInterval * 2f);
            }
        }
        static bool IsOpenToSky(Subject subject)
        {
            Vector3 origin = ProbeOrigin(subject) + Vector3.up * 0.05f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.up, hits, ProbeDistance, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider collider = hits[i].collider;
                if (collider != null && !collider.transform.IsChildOf(subject.Root))
                {
                    return false;
                }
            }
            return true;
        }
        static void RefreshSubjects()
        {
            for (int i = 0; i < Subjects.Count; i++)
            {
                Subjects[i].Seen = false;
                Subjects[i].SentWindScale = -1f;
            }
            BasisLocalPlayer local = BasisLocalPlayer.Instance;
            if (local != null)
            {
                TrackAvatar(local.BasisAvatar);
            }
            foreach (KeyValuePair<ushort, BasisRemotePlayer> pair in BasisNetworkPlayers.RemotePlayers)
            {
                if (pair.Value != null)
                {
                    TrackAvatar(pair.Value.BasisAvatar);
                }
            }
            foreach (KeyValuePair<string, GameObject> pair in BasisRuntimeSpawnRegistry.SpawnedGameobjects)
            {
                GameObject prop = pair.Value;
                if (prop == null)
                {
                    continue;
                }
                if (!subjectsByKey.TryGetValue(prop, out Subject existing))
                {
                    existing = Add(prop, prop.transform, null, 0.25f);
                }
                existing.Seen = true;
            }
            for (int i = Subjects.Count - 1; i >= 0; i--)
            {
                Subject subject = Subjects[i];
                if (!subject.Seen || subject.Key == null || subject.Root == null)
                {
                    if (windSent)
                    {
                        SendWindScale(subject, 1f);
                    }
                    if (subject.Key != null)
                    {
                        subjectsByKey.Remove(subject.Key);
                    }
                    else
                    {
                        RemoveDeadKeys();
                    }
                    Subjects.RemoveAt(i);
                }
            }
            if (probeCursor >= Subjects.Count)
            {
                probeCursor = 0;
            }
        }
        static void RemoveDeadKeys()
        {
            List<Object> dead = null;
            foreach (KeyValuePair<Object, Subject> pair in subjectsByKey)
            {
                if (pair.Key == null)
                {
                    dead ??= new List<Object>();
                    dead.Add(pair.Key);
                }
            }
            if (dead != null)
            {
                for (int i = 0; i < dead.Count; i++)
                {
                    subjectsByKey.Remove(dead[i]);
                }
            }
        }
        static void TrackAvatar(BasisAvatar avatar)
        {
            if (avatar == null)
            {
                return;
            }
            if (!subjectsByKey.TryGetValue(avatar, out Subject subject))
            {
                Transform head = avatar.Animator != null && avatar.Animator.isHuman ? avatar.Animator.GetBoneTransform(HumanBodyBones.Head) : null;
                subject = Add(avatar, avatar.transform, head, 1.5f);
            }
            subject.Seen = true;
        }
        static Subject Add(Object key, Transform root, Transform probe, float probeHeight)
        {
            Subject subject = new Subject { Key = key, Root = root, Probe = probe, ProbeHeight = probeHeight, NextProbe = 0d };
            CaptureJiggle(subject);
            subject.Exposure = IsOpenToSky(subject) ? 1f : 0f;
            Subjects.Add(subject);
            subjectsByKey[key] = subject;
            return subject;
        }
        static void CaptureJiggle(Subject subject)
        {
            subject.Root.GetComponentsInChildren(true, rigScratch);
            rootScratch.Clear();
            for (int i = 0; i < rigScratch.Count; i++)
            {
                Transform rootBone = rigScratch[i].GetJiggleRigData().rootBone;
                if (rootBone != null)
                {
                    rootScratch.Add(JiggleTree.GetRootID(rootBone));
                }
            }
            rigScratch.Clear();
            subject.JiggleRoots = rootScratch.ToArray();
            rootScratch.Clear();
        }
    }
}
