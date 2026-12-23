using Basis.Scripts.BasisSdk;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking;
using GatorDragonGames.JigglePhysics;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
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
            public IBasisPlayer Player;
            public Transform Root, Probe;
            public float ProbeHeight, Exposure = 1f;
            public double NextProbe;
            public bool Seen;
            public int[] JiggleRoots;
            public Vector4 SentWind = new Vector4(float.NaN, 0f, 0f, 0f);
        }
        public struct Conditions
        {
            public Vector3 WindDirection;
            public float WindSpeed, Gust, Rain;
            public double Time;
        }
        public const float HoldSeconds = 1.5f, MaxWindSpeed = 40f, ProbeInterval = 0.4f, ProbeDistance = 80f, RefreshInterval = 0.5f, ShelteredWind = 0.15f, ResendSpeedSquared = 0.0025f, ResendGust = 0.02f;
        public const int MaxRaysPerFrame = 128, RayMaxHits = 4;
        public static bool WindMovesJiggle = true;
        public static Vector3 WindDirection = Vector3.forward;
        public static float WindSpeed, Gust, Rain;
        public static double LastSetTime = double.NegativeInfinity;
        public static readonly List<Subject> Subjects = new();
        static readonly Dictionary<Object, Subject> subjectsByKey = new();
        static readonly Dictionary<IBasisPlayer, Conditions> playerWeather = new();
        static readonly List<IBasisPlayer> expiredPlayers = new();
        static readonly List<int> rootScratch = new();
        static readonly List<JiggleRig> rigScratch = new();
        static readonly Dictionary<IBasisPlayer, Subject> subjectsByPlayer = new();
        static readonly List<Subject> raySubjects = new();
        [NoAutoStaticsCleanup] static NativeArray<RaycastCommand> rayCommands;
        [NoAutoStaticsCleanup] static NativeArray<RaycastHit> rayHits;
        [NoAutoStaticsCleanup] static JobHandle rayHandle;
        [NoAutoStaticsCleanup] static bool rayPending, quitHooked;
        static int sentGeneration = -1;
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
        static Vector3 SafeDirection(Vector3 direction, Vector3 fallback)
        {
            return float.IsFinite(direction.x) && float.IsFinite(direction.y) && float.IsFinite(direction.z) && direction.sqrMagnitude > 1e-8f ? direction.normalized : fallback;
        }
        public static void SetPlayer(IBasisPlayer player, Vector3 windDirection, float windSpeed, float gust, float rain)
        {
            if (player == null)
            {
                return;
            }
            playerWeather[player] = new Conditions
            {
                WindDirection = SafeDirection(windDirection, WindDirection),
                WindSpeed = float.IsFinite(windSpeed) ? Mathf.Clamp(windSpeed, 0f, MaxWindSpeed) : 0f,
                Gust = float.IsFinite(gust) ? Mathf.Clamp01(gust) : 0f,
                Rain = float.IsFinite(rain) ? Mathf.Clamp01(rain) : 0f,
                Time = Time.realtimeSinceStartupAsDouble,
            };
        }
        public static void ClearPlayer(IBasisPlayer player)
        {
            if (player != null)
            {
                playerWeather.Remove(player);
            }
        }
        public static bool TryGetPlayerOverride(IBasisPlayer player, out Conditions conditions)
        {
            if (player != null && playerWeather.TryGetValue(player, out conditions) && Time.realtimeSinceStartupAsDouble - conditions.Time < HoldSeconds)
            {
                return true;
            }
            conditions = default;
            return false;
        }
        public static Conditions GetPlayer(IBasisPlayer player)
        {
            if (TryGetPlayerOverride(player, out Conditions conditions))
            {
                return conditions;
            }
            float exposure = player != null && subjectsByPlayer.TryGetValue(player, out Subject subject) ? subject.Exposure : 1f;
            bool active = IsActive;
            return new Conditions
            {
                WindDirection = WindDirection,
                WindSpeed = active ? WindSpeed * Mathf.Lerp(ShelteredWind, 1f, exposure) : 0f,
                Gust = active ? Gust : 0f,
                Rain = active ? Rain * exposure : 0f,
            };
        }
        static bool HasPlayerOverrides => playerWeather.Count > 0;
        static void ExpirePlayerOverrides()
        {
            if (playerWeather.Count == 0)
            {
                return;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            expiredPlayers.Clear();
            foreach (var pair in playerWeather)
            {
                if (now - pair.Value.Time >= HoldSeconds)
                {
                    expiredPlayers.Add(pair.Key);
                }
            }
            for (int i = 0; i < expiredPlayers.Count; i++)
            {
                playerWeather.Remove(expiredPlayers[i]);
            }
            expiredPlayers.Clear();
        }
        public static void Clear()
        {
            WindSpeed = 0f;
            Gust = 0f;
            Rain = 0f;
            LastSetTime = double.NegativeInfinity;
            playerWeather.Clear();
        }
        public static void Simulate()
        {
            bool active = WindMovesJiggle && ((IsActive && WindSpeed > 0f) || HasPlayerOverrides);
            if (!active)
            {
                SendWind(false);
                DisposeRays();
                if (Subjects.Count > 0)
                {
                    Subjects.Clear();
                    subjectsByKey.Clear();
                    subjectsByPlayer.Clear();
                }
                return;
            }
            double now = Time.realtimeSinceStartupAsDouble;
            if (now >= nextRefresh)
            {
                nextRefresh = now + RefreshInterval;
                RefreshSubjects();
                ExpirePlayerOverrides();
            }
            Probe(now, Time.unscaledDeltaTime);
            SendWind(active);
        }
        static void SendWind(bool active)
        {
            if (!active)
            {
                if (windSent)
                {
                    windSent = false;
                    JigglePhysics.SetWind(Vector3.zero, 0f);
                    JigglePhysics.ClearTreeWinds();
                    for (int i = 0; i < Subjects.Count; i++)
                    {
                        Subjects[i].SentWind.x = float.NaN;
                    }
                }
                return;
            }
            int generation = JigglePhysics.JobsGeneration;
            if (generation != sentGeneration)
            {
                sentGeneration = generation;
                for (int i = 0; i < Subjects.Count; i++)
                {
                    Subjects[i].SentWind.x = float.NaN;
                }
            }
            bool global = IsActive;
            Vector3 globalWind = global ? WindDirection * WindSpeed : Vector3.zero;
            float globalGust = global ? Gust : 0f;
            for (int i = 0; i < Subjects.Count; i++)
            {
                Subject subject = Subjects[i];
                Vector4 wind;
                if (TryGetPlayerOverride(subject.Player, out Conditions conditions))
                {
                    Vector3 velocity = conditions.WindDirection * conditions.WindSpeed;
                    wind = new Vector4(velocity.x, velocity.y, velocity.z, conditions.Gust);
                }
                else
                {
                    Vector3 velocity = globalWind * Mathf.Lerp(ShelteredWind, 1f, subject.Exposure);
                    wind = new Vector4(velocity.x, velocity.y, velocity.z, globalGust);
                }
                Vector4 sent = subject.SentWind;
                if (float.IsNaN(sent.x) || ((Vector3)(wind - sent)).sqrMagnitude > ResendSpeedSquared || Mathf.Abs(wind.w - sent.w) > ResendGust)
                {
                    SendSubjectWind(subject, wind);
                }
            }
            windSent = true;
            JigglePhysics.SetWind(globalWind, globalGust);
        }
        static void SendSubjectWind(Subject subject, Vector4 wind)
        {
            subject.SentWind = wind;
            int[] roots = subject.JiggleRoots;
            Vector3 velocity = wind;
            for (int i = 0; i < roots.Length; i++)
            {
                JigglePhysics.SetTreeWind(roots[i], velocity, wind.w);
            }
        }
        static void ClearSubjectWind(Subject subject)
        {
            int[] roots = subject.JiggleRoots;
            for (int i = 0; i < roots.Length; i++)
            {
                JigglePhysics.ClearTreeWind(roots[i]);
            }
        }
        static Vector3 ProbeOrigin(Subject subject)
        {
            return subject.Probe != null ? subject.Probe.position : subject.Root.position + Vector3.up * subject.ProbeHeight;
        }
        static void Probe(double now, float deltaTime)
        {
            CompleteRays();
            int count = Subjects.Count;
            if (count == 0)
            {
                return;
            }
            int want = Mathf.Clamp(Mathf.CeilToInt(count * Mathf.Max(deltaTime, 0.001f) / ProbeInterval), 1, MaxRaysPerFrame);
            if (!rayCommands.IsCreated)
            {
                rayCommands = new NativeArray<RaycastCommand>(MaxRaysPerFrame, Allocator.Persistent);
                rayHits = new NativeArray<RaycastHit>(MaxRaysPerFrame * RayMaxHits, Allocator.Persistent);
                if (!quitHooked)
                {
                    quitHooked = true;
                    Application.quitting += DisposeRays;
                }
            }
            QueryParameters query = new QueryParameters(Physics.DefaultRaycastLayers, false, QueryTriggerInteraction.Ignore, false);
            raySubjects.Clear();
            for (int step = 0; step < count && raySubjects.Count < want; step++)
            {
                probeCursor = (probeCursor + 1) % count;
                Subject subject = Subjects[probeCursor];
                if (now < subject.NextProbe || subject.Root == null || TryGetPlayerOverride(subject.Player, out _))
                {
                    continue;
                }
                subject.NextProbe = now + ProbeInterval;
                rayCommands[raySubjects.Count] = new RaycastCommand(ProbeOrigin(subject) + Vector3.up * 0.05f, Vector3.up, query, ProbeDistance);
                raySubjects.Add(subject);
            }
            int rays = raySubjects.Count;
            if (rays == 0)
            {
                return;
            }
            rayHandle = RaycastCommand.ScheduleBatch(rayCommands.GetSubArray(0, rays), rayHits.GetSubArray(0, rays * RayMaxHits), 16, RayMaxHits);
            rayPending = true;
            JobHandle.ScheduleBatchedJobs();
        }
        static void CompleteRays()
        {
            if (!rayPending)
            {
                return;
            }
            rayPending = false;
            rayHandle.Complete();
            for (int i = 0; i < raySubjects.Count; i++)
            {
                Subject subject = raySubjects[i];
                if (subject.Root == null)
                {
                    continue;
                }
                bool open = true;
                for (int k = 0; k < RayMaxHits; k++)
                {
                    RaycastHit hit = rayHits[i * RayMaxHits + k];
                    if (!hit.colliderEntityId.IsValid())
                    {
                        break;
                    }
                    Collider collider = hit.collider;
                    if (collider != null && !collider.transform.IsChildOf(subject.Root))
                    {
                        open = false;
                        break;
                    }
                }
                subject.Exposure = Mathf.MoveTowards(subject.Exposure, open ? 1f : 0f, ProbeInterval * 2f);
            }
            raySubjects.Clear();
        }
        static void DisposeRays()
        {
            if (rayPending)
            {
                rayHandle.Complete();
                rayPending = false;
            }
            raySubjects.Clear();
            if (rayCommands.IsCreated)
            {
                rayCommands.Dispose();
            }
            if (rayHits.IsCreated)
            {
                rayHits.Dispose();
            }
        }
        static void RefreshSubjects()
        {
            for (int i = 0; i < Subjects.Count; i++)
            {
                Subjects[i].Seen = false;
            }
            BasisLocalPlayer local = BasisLocalPlayer.Instance;
            if (local != null)
            {
                TrackAvatar(local.BasisAvatar, local);
            }
            foreach (KeyValuePair<ushort, BasisRemotePlayer> pair in BasisNetworkPlayers.RemotePlayers)
            {
                if (pair.Value != null)
                {
                    TrackAvatar(pair.Value.BasisAvatar, pair.Value);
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
                        ClearSubjectWind(subject);
                    }
                    if (subject.Player != null && subjectsByPlayer.TryGetValue(subject.Player, out Subject owned) && ReferenceEquals(owned, subject))
                    {
                        subjectsByPlayer.Remove(subject.Player);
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
        static void TrackAvatar(BasisAvatar avatar, IBasisPlayer player)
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
            subject.Player = player;
            if (player != null)
            {
                subjectsByPlayer[player] = subject;
            }
            subject.Seen = true;
        }
        static Subject Add(Object key, Transform root, Transform probe, float probeHeight)
        {
            Subject subject = new Subject { Key = key, Root = root, Probe = probe, ProbeHeight = probeHeight, NextProbe = 0d };
            CaptureJiggle(subject);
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
