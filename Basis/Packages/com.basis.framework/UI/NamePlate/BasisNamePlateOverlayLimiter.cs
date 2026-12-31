using Unity.Scripting.LifecycleManagement;
using System.Collections.Generic;
using UnityEngine;

namespace Basis.Scripts.UI.NamePlate
{
    /// <summary>
    /// Bounds the per-frame cost of the nameplates' chat bubbles, which are TMP objects of their
    /// own, regardless of player count: only the <see cref="MaxVisibleChatBubbles"/> nearest
    /// to the viewer actually render; the rest keep their state but their objects are
    /// deactivated and skip every text/mesh write. Fed each frame by
    /// <see cref="BasisRemoteNamePlateDriver.CompleteNamePlates"/> (BeginFrame → Consider over
    /// the driver's chat plate list → Apply), so only plates that actually carry an
    /// overlay are visited. Selection math lives in <see cref="BasisNamePlateOverlayCore"/>.
    /// </summary>
    [AutoStaticsCleanup]
    public static partial class BasisNamePlateOverlayLimiter
    {
        /// <summary>Chat bubbles rendered at once — the nearest win.</summary>
        public static int MaxVisibleChatBubbles = 24;

        /// <summary>
        /// Seconds a created-but-empty chat display may idle before its TMP + bubble objects
        /// are destroyed (they lazily re-create on the next message). Bounds the old
        /// "every player who ever chatted keeps a TMP forever" accumulation.
        /// </summary>
        public static double ChatDisplayIdleReleaseSeconds = 30.0;

        private static readonly List<BasisRemoteNamePlate> _chat = new List<BasisRemoteNamePlate>(64);
        private static readonly List<float> _distances = new List<float>(64);
        private static readonly List<int> _indexScratch = new List<int>(64);
        private static readonly List<bool> _visible = new List<bool>(64);
        private static readonly HashSet<int> _trackedKeys = new HashSet<int>();
        private static readonly HashSet<int> _trackedScratch = new HashSet<int>();

        internal static void BeginFrame()
        {
            _chat.Clear();
        }

        internal static void Consider(BasisRemoteNamePlate plate)
        {
            if (plate.HasActiveChatOverlay)
            {
                _chat.Add(plate);
            }
        }

        internal static void Apply(Vector3 viewerPosition)
        {
            int chatCount = _chat.Count;
            if (chatCount > 0)
            {
                RankDistances(_chat, viewerPosition);
                BasisNamePlateOverlayCore.SelectNearest(_distances, MaxVisibleChatBubbles, _indexScratch, _visible);
                for (int i = 0; i < chatCount; i++)
                {
                    _chat[i].SetChatOverlayCulled(!_visible[i]);
                    if (_visible[i]) TrackPlate(_chat[i]);
                }
            }

            foreach (int key in _trackedKeys)
            {
                if (!_trackedScratch.Contains(key)) RemoteBoneJobSystem.SetNamePlateTracked(key, false);
            }
            _trackedKeys.Clear();
            _trackedKeys.UnionWith(_trackedScratch);
            _trackedScratch.Clear();
        }

        private static void TrackPlate(BasisRemoteNamePlate plate)
        {
            var receiver = plate.BasisRemotePlayer != null ? plate.BasisRemotePlayer.NetworkReceiver : null;
            if (receiver == null) return;
            int key = receiver.playerId;
            if (_trackedScratch.Add(key) && !_trackedKeys.Contains(key)) RemoteBoneJobSystem.SetNamePlateTracked(key, true);
        }

        private static void RankDistances(List<BasisRemoteNamePlate> plates, Vector3 viewerPosition)
        {
            _distances.Clear();
            int count = plates.Count;
            for (int i = 0; i < count; i++)
            {
                Transform self = plates[i].Self;
                _distances.Add(self != null ? (self.position - viewerPosition).sqrMagnitude : float.MaxValue);
            }
        }
    }
}
