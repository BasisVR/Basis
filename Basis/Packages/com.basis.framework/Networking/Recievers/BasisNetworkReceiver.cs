using Unity.Scripting.LifecycleManagement;
using Basis.Network.Core.Compression;
using Basis.Scripts.BasisSdk.Players;
using Basis.Scripts.Networking.NetworkedAvatar;
using Basis.Scripts.Profiler;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Assertions;
using static SerializableBasis;

namespace Basis.Scripts.Networking.Receivers
{
    /// <summary>
    /// Receives networked avatar state for a remote player, stages and interpolates frames,
    /// and applies a posed result to the avatar each frame. Also brokers remote audio.
    /// </summary>
    [AutoStaticsCleanup]
    [DefaultExecutionOrder(15001)]
    [Serializable]
    public partial class BasisNetworkReceiver : BasisNetworkPlayer
    {
        public const int BoneCount = BasisBoneRotationCompression.SyncBoneCount; // 51

        /// <summary>
        /// If staging backlog exceeds this, older frames are dropped to reduce latency.
        /// </summary>
        public static int BufferCapacityBeforeCleanup = 12;

        [SerializeReference]
        public BasisAudioReceiver AudioReceiverModule = new BasisAudioReceiver();
        [System.NonSerialized]
        public ConcurrentQueue<BasisAvatarBuffer> PayloadQueue = new ConcurrentQueue<BasisAvatarBuffer>();
        // Volatile counter avoids ConcurrentQueue.TryDequeue on empty queues (1k volatile reads vs 1k TryDequeue).
        private volatile int _pendingCount;
        // Streaming poses still in wire form (see EnqueueRawAvatarPayload); unpacked at the top of
        // ComputeData, then fed through EnQueueAvatarBuffer exactly as an eagerly decoded pose was.
        private readonly ConcurrentQueue<BasisAvatarBuffer> _rawPayloadQueue = new ConcurrentQueue<BasisAvatarBuffer>();
        private volatile int _rawPendingCount;
        [System.NonSerialized] public BasisRemotePlayer RemotePlayer;

        public bool hasEvents = false;
        /// <summary>
        /// Eye/mouth values consumed by BasisRemoteFaceDriver to drive the eye bones.
        /// Layout: [0]=vL, [1]=hL, [2]=vR, [3]=hR (signed [-1, 1]), [4][5]=mouth.
        /// Eye bones are not part of the bone rotation network stream — these floats
        /// are populated either by BasisRemoteFaceManagement (idle look-around) or by
        /// EyeTrackingBoneActuation (when face tracking is active on the remote).
        /// </summary>
        public float[] EyesAndMouth = new float[] { 0, 0, 0, 0, 1, 0 };
        public float3 ApplyingScale;

        /// <summary>
        /// Latest network hips position/rotation/scale, updated every time a buffer
        /// is enqueued. Available before Compute() processes the queue, so
        /// calibration can immediately pose the freshly spawned avatar instead of
        /// leaving it at its prefab transform (which caused remote avatars to
        /// render at scale (1,1,1) until the interp window seeded — visible as
        /// "scale is wrong when a new person joins").
        /// Thread-safe via seqlock: writer increments version before/after writes,
        /// reader retries if version changed or is odd (write in progress).
        /// </summary>
        private int _poseVersion;
        private float3 _latestNetworkPosition;
        private quaternion _latestNetworkRotation = quaternion.identity;
        private float3 _latestNetworkScale = new float3(1f, 1f, 1f);

        public void GetLatestNetworkPose(out float3 position, out quaternion rotation, out float3 scale)
        {
            int v1, v2;
            do
            {
                v1 = Volatile.Read(ref _poseVersion);
                position = _latestNetworkPosition;
                rotation = _latestNetworkRotation;
                scale = _latestNetworkScale;
                Thread.MemoryBarrier();
                v2 = Volatile.Read(ref _poseVersion);
            } while (v1 != v2 || (v1 & 1) != 0);
        }

        /// <summary>
        /// Folded operators that turn the incoming RIG-NEUTRAL bone rotations into THIS avatar's
        /// bone local rotations: <c>localRotation = BoneDecodePre[slot] * generic * BoneDecodePost[slot]</c>.
        /// Slot order is BasisBoneRotationCompression.BONE_WRITE_ORDER.
        ///
        /// Built during calibration from this rig's own rest pose — see
        /// <see cref="Basis.Network.Core.Compression.BasisGenericBoneRotation"/>. Because they are
        /// derived purely from the LOCAL avatar's rest data, the sender's rig never enters into it,
        /// which is what lets any incoming pose play back on whatever avatar is worn here.
        /// Passed to RemoteBoneJobSystem for the skeleton compose job.
        /// </summary>
        [System.NonSerialized] public NativeArray<quaternion> BoneDecodePre;

        /// <summary>Right factor of the pair above; see <see cref="BoneDecodePre"/>.</summary>
        [System.NonSerialized] public NativeArray<quaternion> BoneDecodePost;

        /// <summary>
        /// The same operators as managed arrays, when they came from the per-model cache
        /// (<c>BasisAvatarModelCache.BoneDecodeOperatorData</c>) — null otherwise.
        /// <para>The bone job's deferred registration needs a snapshot it can hold until the add
        /// commits, and it cannot hold the NativeArrays above because the receiver may dispose and
        /// recreate them on a recalibration in between. A cache-owned immutable array has no such
        /// lifetime, so handing these over replaces two <c>ToArray()</c> copies per install with
        /// two reference assignments.</para>
        /// </summary>
        [System.NonSerialized] public quaternion[] CachedDecodePre;
        [System.NonSerialized] public quaternion[] CachedDecodePost;

        /// <summary>
        /// Receiver-owned mirror of the operators, used only for a rig with no Avatar asset to key
        /// a cache entry on. Separate fields rather than reusing the two above so a receiver that
        /// previously pointed at a cache-owned array can never be written through — that array is
        /// shared by every other player in the same avatar.
        /// <para>Allocated once and reused (SyncBoneCount is constant), so it costs one allocation
        /// per receiver rather than one per install.</para>
        /// </summary>
        [System.NonSerialized] public quaternion[] OwnedDecodePre;
        [System.NonSerialized] public quaternion[] OwnedDecodePost;

        /// <summary>
        /// Bone transforms for this receiver's avatar.
        /// Set during calibration and passed to RemoteBoneJobSystem for the skeleton apply job.
        /// </summary>
        public Transform[] BoneTransforms;

        // When true, forces re-validation of avatar/animator/transform references.
        // Set on avatar change (CalibrationComplete), init, and deinit.
        // Avoids 3000+ Unity null checks per frame with 1k receivers.
        private bool _avatarDirty = true;

        // Cached on main thread during PreCompute so ComputeData can read it off-thread.
        internal float CachedHumanScale = 1f;

        public bool HasBufferHolds;

        // Staging, sequence tracking and playback timing, all on the compute pass.
        [System.NonSerialized] private readonly BasisRemotePosePlayback _playback = new BasisRemotePosePlayback();
        public int StagedCount => _playback.StagedCount;

        public Transform LastAvatarsTransform;
        public bool DidLastAvatarTransformChanged;

        // Bounds of the adaptive jitter depth shown for a player: 2 packets of cushion (~100ms at 50ms sync), 1 on a direct link.
        public const int MinJitterDepth = 2;
        public const int MaxJitterDepth = 4;
        private bool _directLink;

        // Received bytes-on-wire metering for the per-player network gizmos. Accumulated off the
        // main thread in AccountReceivedBytes (Interlocked) and windowed into a rate in ComputeData.
        // Voice runs as its own pair so the gizmos can break the channels apart.
        private const double BandwidthWindow = 0.5;
        private long _bwBytes;
        private long _bwPackets;
        private long _voiceBwBytes;
        private long _voiceBwPackets;
        private double _bwTime;
        private float _bytesPerSecond;
        private float _packetsPerSecond;
        private float _voiceBytesPerSecond;
        private float _voicePacketsPerSecond;

        public bool HasCurrentBuffer => _playback.Current != null;
        public bool HasNextBuffer => _playback.Next != null;
        public bool HasPreviousBuffer => _playback.Previous != null;
        public BasisAvatarBuffer Previous => _playback.Previous;
        public BasisAvatarBuffer Current => _playback.Current;
        public BasisAvatarBuffer Next => _playback.Next;

        public double InterpolationTimeDebug => _playback.InterpolationTime;
        public float LastPlaybackRate => _playback.PlaybackRate;
        public float DynamicJitterDepth => _playback.JitterDepth;
        public float JitterFloor => _playback.Floor;
        public byte HighestSequence => _playback.HighestSequence;
        public int SeenPackets => _playback.SeenPackets;
        public float CachedHumanScaleDebug => CachedHumanScale;
        public float BytesPerSecond => _bytesPerSecond;
        public float PacketsPerSecond => _packetsPerSecond;
        public float VoiceBytesPerSecond => _voiceBytesPerSecond;
        public float VoicePacketsPerSecond => _voicePacketsPerSecond;

        /// <summary>When true, effectors the sender marked anchored (mask on the wire) are two-bone-IK'd
        /// to their sent world targets after skeleton FK. On by default; a server admin can disable it
        /// server-wide (BasisNetworkModeration.GlobalEndEffectorIKDisabled → BroadcastLockState). Only
        /// world-stable effectors (tracked hands/feet) are ever anchored, so emotes and posed limbs are
        /// untouched.</summary>
        public static bool EndEffectorIKEnabled = true;

        /// <summary>
        /// Publishes this player's anchored end-effector mask to the remote bone job system's
        /// playerId-keyed inputs. Runs on the pre-schedule receiver pass. The window's two bracketing
        /// effector frames are stored when the window slides (<see cref="RefreshWindowEffectorMask"/>)
        /// and blended at the interpolation time by a Burst job, so this is one byte write per player.
        /// Only limbs anchored in BOTH bracketing frames stay masked; the rest FK.
        /// </summary>
        private int _windowEffectorMask;
        private void RefreshWindowEffectorMask()
        {
            BasisAvatarBuffer cur = Current, nxt = Next;
            _windowEffectorMask = (cur != null && nxt != null) ? (cur.EffectorMask & nxt.EffectorMask) : 0;
            if (_windowEffectorMask != 0)
            {
                BasisRemoteNetworkDriver.SetEffectorWindow(playerId, cur.EffectorPos, cur.EffectorRot, nxt.EffectorPos, nxt.EffectorRot);
            }
        }
        public void WriteEffectorJobInputs()
        {
            int mask = _windowEffectorMask;
            if (mask == 0 || Current == null || Next == null)
            {
                BasisRemoteNetworkDriver.ClearEffectorMask(playerId);
                return;
            }
            BasisRemoteNetworkDriver.SetEffectorMask(playerId, (byte)mask);
        }

        /// <summary>Records received bytes-on-wire for this player (call from the packet handler; thread-safe).</summary>
        public void AccountReceivedBytes(int bytes)
        {
            System.Threading.Interlocked.Add(ref _bwBytes, bytes);
            System.Threading.Interlocked.Increment(ref _bwPackets);
        }

        /// <summary>Records received voice bytes-on-wire for this player (call from the voice handler; thread-safe).</summary>
        public void AccountReceivedVoiceBytes(int bytes)
        {
            System.Threading.Interlocked.Add(ref _voiceBwBytes, bytes);
            System.Threading.Interlocked.Increment(ref _voiceBwPackets);
        }

        public bool hasRequiredData = false;
        /// <summary>
        /// Main-thread pre-pass: Unity object validation only (rare dirty path).
        /// Caches all Unity references so the parallel phase never touches Unity APIs.
        /// </summary>
        public void PreCompute()
        {
            // Re-validate avatar references only when dirty (avatar change, init, etc.)
            if (_avatarDirty)
            {
                if (Player.BasisAvatar == null)
                {
                    hasRequiredData = false;
                    return;
                }

                if (Player.BasisAvatar.Animator == null)
                {
                    hasRequiredData = false;
                    BasisDebug.LogError($"Animator for {Player.DisplayName} lost", BasisDebug.LogTag.Remote);
                    return;
                }

                if (Player.AvatarTransform == null)
                {
                    hasRequiredData = false;
                    BasisDebug.LogError($"AvatarTransform for {Player.DisplayName} lost", BasisDebug.LogTag.Remote);
                    return;
                }
                hasRequiredData = true;
                CachedHumanScale = Player.BasisAvatar.HumanScale;
                if (LastAvatarsTransform != Player.AvatarTransform)
                {
                    LastAvatarsTransform = Player.AvatarTransform;
                    DidLastAvatarTransformChanged = true;
                }
                _avatarDirty = false;
            }
        }

        /// <summary>
        /// Main-thread post-pass after parallel ComputeData: applies AudioSource state.
        /// Lightweight — just checks a bool per receiver.
        /// </summary>
        public void PostCompute()
        {
            AudioReceiverModule.ApplyAudioState();
        }

        /// <summary>
        /// Thread-safe: audio decode + packet drain + window management + interpolation + SoA writes.
        /// Each receiver operates on its own state and writes only to its own playerId slot.
        /// Safe to call from worker threads after PreCompute completes on main thread.
        /// </summary>
        public void ComputeData(double unscaledDeltaTime)
        {
            bool directLink = BasisP2PManager.GetSessionState(playerId) == BasisP2PManager.P2PSessionState.Connected;
            if (directLink != _directLink)
            {
                _directLink = directLink;
                if (directLink) AudioReceiverModule.VoiceBuffer.OnDirectRoute();
            }
            _bwTime += unscaledDeltaTime;
            if (_bwTime >= BandwidthWindow)
            {
                long b = System.Threading.Interlocked.Exchange(ref _bwBytes, 0);
                long p = System.Threading.Interlocked.Exchange(ref _bwPackets, 0);
                long vb = System.Threading.Interlocked.Exchange(ref _voiceBwBytes, 0);
                long vp = System.Threading.Interlocked.Exchange(ref _voiceBwPackets, 0);
                float inv = (float)(1.0 / _bwTime);
                _bytesPerSecond = b * inv;
                _packetsPerSecond = p * inv;
                _voiceBytesPerSecond = vb * inv;
                _voicePacketsPerSecond = vp * inv;
                _bwTime = 0.0;
            }

            // Audio decode is thread-safe (per-receiver decoder/buffers, no Unity API).
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            UnityEngine.Profiling.Profiler.BeginSample("ComputeData.AudioDecode");
#endif
            if (!AudioReceiverModule.IsAudioActive || AudioReceiverModule.VoiceBuffer.DecodedFrameCount == 0)
            {
                AudioReceiverModule.DrainAndDecodeThreadSafe();
            }
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            UnityEngine.Profiling.Profiler.EndSample();
#endif

            // 0) Unpack streaming poses that arrived since the last pass. Ahead of the
            // hasRequiredData gate so the latest-pose snapshot keeps advancing while an avatar loads.
            if (Interlocked.Exchange(ref _rawPendingCount, 0) > 0)
            {
                DecodeRawPayloads();
            }

            if (!hasRequiredData) return;

            // 1) Pull network packets and stage them where their sequence belongs
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            UnityEngine.Profiling.Profiler.BeginSample("ComputeData.PacketDrain");
#endif
            double now = BasisAvatarBuffer.Clock;
            if (System.Threading.Interlocked.Exchange(ref _pendingCount, 0) > 0)
            {
                while (PayloadQueue.TryDequeue(out BasisAvatarBuffer buffer))
                {
                    _playback.Enqueue(buffer, now);
                }
            }
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            UnityEngine.Profiling.Profiler.EndSample();
#endif

            // 2) Advance time and slide the interpolation window (Current -> Next) forward as needed.
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            UnityEngine.Profiling.Profiler.BeginSample("ComputeData.FrameInputs");
#endif
            HasBufferHolds = _playback.Advance(unscaledDeltaTime, _directLink, now);
            if (HasBufferHolds)
            {
                BasisRemoteNetworkDriver.SetFrameTiming(playerId, math.max(0.0, _playback.InterpolationTime), unscaledDeltaTime);

                if (_playback.WindowChanged)
                {
                    RefreshWindowEffectorMask();
                    BasisAvatarBuffer p1 = Current, p2 = Next;
                    _playback.GetControlPoints(out BasisAvatarBuffer p0, out BasisAvatarBuffer p3, out float2 outerWeights);

                    // Expand the finger channels through THIS avatar's grid before the window is
                    // handed to the interpolator. It happens here, not in the decompressor, because
                    // a P2P frame is decoded on the socket thread and the grid belongs to the
                    // avatar — its lifetime is only ours to reason about on the frame path.
                    ExpandFingerChannels(p0);
                    ExpandFingerChannels(p1);
                    ExpandFingerChannels(p2);
                    ExpandFingerChannels(p3);

                    BasisRemoteNetworkDriver.SetFrameInputs(
                        playerId,
                        CachedHumanScale,
                        p0.Position, p1.Position, p2.Position, p3.Position,
                        p1.Scale, p2.Scale,
                        p0.Rotation, p1.Rotation, p2.Rotation, p3.Rotation,
                        p1.HipsLocalDelta, p2.HipsLocalDelta,
                        p1.HipsLocalRotation, p2.HipsLocalRotation,
                        p0.BoneRotations, p1.BoneRotations, p2.BoneRotations, p3.BoneRotations
                    );
                    BasisRemoteNetworkDriver.SetOuterWeights(playerId, outerWeights);
                    IsDataReady = true;
                    _playback.WindowChanged = false;
                }
            }
#if UNITY_EDITOR || UNITY_INCLUDE_INSTRUMENTATION
            UnityEngine.Profiling.Profiler.EndSample();
#endif
        }

        /// <summary>
        /// Fills this buffer's finger slots from its ten curl/splay channels, once per avatar
        /// generation. Cheap to call repeatedly — the four window buffers overlap heavily frame to
        /// frame, and re-sampling settled fingers would defeat the apply path's write mask.
        /// </summary>
        private void ExpandFingerChannels(BasisAvatarBuffer buffer)
        {
            if (buffer == null) return;

            var driver = RemotePlayer != null ? RemotePlayer.RemoteAvatarDriver : null;
            if (driver == null || !driver.HandGrid.IsCreated) return;
            if (buffer.FingerExpansionGeneration == driver.HandGridGeneration) return;

            driver.HandGrid.ExpandInto(buffer.FingerPercentages, buffer.BoneRotations,
                Basis.Network.Core.Compression.BasisBoneRotationCompression.WireBoneSlotCount);
            buffer.FingerExpansionGeneration = driver.HandGridGeneration;
        }

        /// <summary>
        /// Legacy single-call path (calls all phases sequentially on the main thread).
        /// </summary>
        public void Compute(double unscaledDeltaTime)
        {
            PreCompute();
            ComputeData(unscaledDeltaTime);
            PostCompute();
        }
        public bool IsDataReady = false;

        // ── Avatar delta baseline (last full keyframe payload received for this player) ──
        // Deltas on DeltaAvatarChannel reconstruct against this. Touched only on the network
        // receive thread (BasisNetworkHandleAvatar / BasisNetworkHandleAvatarDelta), no locking.
        private byte[] _keyframeBaseline;
        private byte _keyframeBaselineQuality;
        private byte _keyframeBaselineSequence;
        private bool _hasKeyframeBaseline;

        /// <summary>Stores the last full keyframe payload as the delta baseline for this player.</summary>
        public void CaptureKeyframeBaseline(byte quality, byte sequence, byte[] payload, int length)
        {
            if (payload == null || length <= 0) return;
            if (_keyframeBaseline == null || _keyframeBaseline.Length < length)
                _keyframeBaseline = new byte[length];
            Buffer.BlockCopy(payload, 0, _keyframeBaseline, 0, length);
            _keyframeBaselineQuality = quality;
            _keyframeBaselineSequence = sequence;
            _hasKeyframeBaseline = true;
        }

        /// <summary>Returns the baseline payload if one is held at the given quality and base sequence.</summary>
        public bool TryGetKeyframeBaseline(byte quality, byte baseSequence, out byte[] baseline)
        {
            if (_hasKeyframeBaseline && _keyframeBaselineQuality == quality && _keyframeBaselineSequence == baseSequence)
            {
                baseline = _keyframeBaseline;
                return true;
            }
            baseline = null;
            return false;
        }

        /// <summary>
        /// Queues a streaming pose still in wire form (staged by
        /// <see cref="BasisAvatarBuffer.SetRawPayload"/>). Thread-safe. The bit unpack runs in this
        /// receiver's ComputeData, in parallel with every other receiver, instead of on the thread
        /// that polled the packet.
        /// </summary>
        public void EnqueueRawAvatarPayload(BasisAvatarBuffer rawBuffer)
        {
            _rawPayloadQueue.Enqueue(rawBuffer);
            Interlocked.Increment(ref _rawPendingCount);
        }

        private void DecodeRawPayloads()
        {
            while (_rawPayloadQueue.TryDequeue(out BasisAvatarBuffer buffer))
            {
                if (BasisNetworkAvatarDecompressor.TryDecodeRawPayload(buffer))
                {
                    EnQueueAvatarBuffer(buffer);
                }
                else
                {
                    BasisAvatarBufferPool.Release(buffer);
                }
            }
        }

        private void ReleaseRawPayloads()
        {
            while (_rawPayloadQueue.TryDequeue(out BasisAvatarBuffer buffer))
            {
                BasisAvatarBufferPool.Release(buffer);
            }
            _rawPendingCount = 0;
        }

        public void EnQueueAvatarBuffer(BasisAvatarBuffer avatarBuffer)
        {
            // Single choke point for every decoded remote pose (keyframe and delta). One
            // non-finite component would snap this player's skeleton (and everything keyed off
            // it — far avatar root, mouth/eye outputs, nameplate) to NaN on every client that
            // receives it, and the transforms never recover. Drop the pose and keep the last
            // good one instead.
            if (!IsFinite(avatarBuffer.Position) || !IsFinite(avatarBuffer.Rotation) || !IsFinite(avatarBuffer.Scale))
            {
                BasisDebug.LogErrorOnce($"Dropped a non-finite network pose for player {playerId}: pos={avatarBuffer.Position} rot={avatarBuffer.Rotation} scale={avatarBuffer.Scale}", BasisDebug.LogTag.Networking);
                BasisAvatarBufferPool.Release(avatarBuffer);
                return;
            }
            // Finite is not enough: a value near 3.4e38 overflows the per-frame filter's
            // derivative term to Inf, and the resulting NaN latches into the filter history.
            if (!IsWithinWorldBounds(avatarBuffer.Position))
            {
                BasisDebug.LogErrorOnce($"Dropped an out-of-range network pose for player {playerId}: pos={avatarBuffer.Position}", BasisDebug.LogTag.Networking);
                BasisAvatarBufferPool.Release(avatarBuffer);
                return;
            }
            Interlocked.Increment(ref _poseVersion);
            _latestNetworkPosition = avatarBuffer.Position;
            _latestNetworkRotation = avatarBuffer.Rotation;
            _latestNetworkScale = avatarBuffer.Scale;
            Interlocked.Increment(ref _poseVersion);
            PayloadQueue.Enqueue(avatarBuffer);
            System.Threading.Interlocked.Increment(ref _pendingCount);
        }

        /// <summary>Half-extent of the coordinate range a remote pose may occupy (1000 km).</summary>
        const float MaxNetworkPositionMagnitude = 1e6f;

        static bool IsWithinWorldBounds(float3 v) => math.all(math.abs(v) < MaxNetworkPositionMagnitude);

        static bool IsFinite(float3 v) => math.all(math.isfinite(v));

        static bool IsFinite(quaternion q) => math.all(math.isfinite(q.value));

        public override void Initialize()
        {
            _avatarDirty = true;
            _hasKeyframeBaseline = false;
            RemotePlayer = (BasisRemotePlayer)Player;
            AudioReceiverModule.Initialize(this);

            // Reset staging
            ClearAndRelease();
            // Clear any packets that arrived before init (rare, but safe)
            while (PayloadQueue.TryDequeue(out var buf))
            {
                Assert.IsNotNull(buf, "PayloadQueue contained null buffer during Initialize flush.");
                BasisAvatarBufferPool.Release(buf);
            }
            _pendingCount = 0;
            ReleaseRawPayloads();

            // The slot may have been reused from a player who already left; without
            // this the retained last-applied-scale suppresses the first-frame change
            // detection and the freshly spawned avatar is never rescaled.
            BasisRemoteNetworkDriver.ResetScaleTracking(playerId);

            if (!hasEvents)
            {
                RemotePlayer.RemoteAvatarDriver.CalibrationComplete += OnCalibration;
                hasEvents = true;
            }
        }

        public void OnCalibration()
        {
            _avatarDirty = true;
            // Scale state is seeded inside RemoteCalibration via SeedScaleState
            // before CalibrationComplete fires, so no reset is needed here.
            AudioReceiverModule.AvatarChanged(this, true);

            int behaviourCount = NetworkBehaviours != null ? NetworkBehaviours.Length : 0;
            List<byte> keysToRemove = new List<byte>();
            foreach (KeyValuePair<byte, ServerAvatarDataMessageQueue> message in NextMessages)
            {
                ServerAvatarDataMessage avatarMessage = message.Value.ServerAvatarDataMessage;

                RemoteAvatarDataMessage Remote = avatarMessage.avatarDataMessage;
                PlayerIdMessage playerIdMessage = avatarMessage.playerIdMessage;

                bool isSameAvatar = Remote.AvatarLinkIndex == LastLinkedAvatarIndex;
                if (isSameAvatar)
                {
                    keysToRemove.Add(message.Key);

                    var behaviour = message.Key < behaviourCount ? NetworkBehaviours[message.Key] : null;
                    if (behaviour == null)
                    {
                        Interlocked.Increment(ref BasisAdditionalDataDiagnostics.ReceiverAvatarChannelDropped);
                        continue;
                    }

                    try
                    {
                        if (message.Value.Direct)
                        {
                            behaviour.OnDirectNetworkMessageReceived(
                                playerIdMessage.playerID,
                                Remote.payload,
                                message.Value.Method
                            );
                        }
                        else
                        {
                            behaviour.OnNetworkMessageReceived(
                                playerIdMessage.playerID,
                                Remote.payload,
                                message.Value.Method
                            );
                        }
                        Interlocked.Increment(ref BasisAdditionalDataDiagnostics.ReceiverAvatarChannelDispatched);
                    }
                    catch (Exception ex)
                    {
                        Interlocked.Increment(ref BasisAdditionalDataDiagnostics.ReceiverAvatarChannelDropped);
                        BasisDebug.LogError($"Queued avatar message for behaviour {message.Key} threw during calibration replay: {ex}");
                    }
                }
                else
                {
                    bool isPastMessage = IsPastAvatar(Remote.AvatarLinkIndex, LastLinkedAvatarIndex);
                    if (isPastMessage)
                    {
                        BasisDebug.Log($"Discarding stale message with AvatarLinkIndex {Remote.AvatarLinkIndex}");
                        keysToRemove.Add(message.Key);
                    }
                }
            }

            foreach (byte key in keysToRemove)
            {
                NextMessages.Remove(key);
            }
        }

        private bool IsPastAvatar(byte messageIndex, byte currentIndex)
        {
            int diff = (currentIndex - messageIndex + 256) % 256;
            return diff > 0 && diff < 128;
        }

        public override void DeInitialize()
        {
            _avatarDirty = true;
            _hasKeyframeBaseline = false;

            while (PayloadQueue.TryDequeue(out var buffer))
            {
                BasisAvatarBufferPool.Release(buffer);
            }
            _pendingCount = 0;
            ReleaseRawPayloads();

            ClearAndRelease();

            if (BoneDecodePre.IsCreated) BoneDecodePre.Dispose();
            if (BoneDecodePost.IsCreated) BoneDecodePost.Dispose();
            BoneTransforms = null;

            if (hasEvents && RemotePlayer != null && RemotePlayer.RemoteAvatarDriver != null)
            {
                RemotePlayer.RemoteAvatarDriver.CalibrationComplete -= OnCalibration;
                hasEvents = false;
            }

            AudioReceiverModule.OnDestroy();
        }

        public void ReceiveNetworkAudio(ServerAudioSegmentMessage msg)
        {
            BasisNetworkProfiler.AddToCounter(BasisNetworkProfilerCounter.ServerAudioSegment, msg.audioSegmentData.LengthUsed);
            AudioReceiverModule.Insert(msg.audioSegmentData);
            Player.AudioReceived?.Invoke();
        }


        public async void ReceiveAvatarChangeRequest(ServerAvatarChangeMessage SACM)
        {
            try
            {
                LastLinkedAvatarIndex = SACM.clientAvatarChangeMessage.LocalAvatarIndex;
                RemotePlayer.CACM = SACM.clientAvatarChangeMessage;

                // A new avatar is a fresh bundle URL — clear the global "bail on retries"
                // state from any prior failure so this one actually gets attempted. If THIS
                // load also fails, BasisAvatarFactory.MarkRemoteLoadFailed re-arms the flag.
                RemotePlayer.HasFailedAvatarLoadGlobally = false;
                RemotePlayer.AvatarLoadErrorMessage = null;
                RemotePlayer.OnAvatarFailedStateChanged?.Invoke();

                BasisLoadableBundle bundle = BasisBundleConversionNetwork.ConvertNetworkBytesToBasisLoadableBundle(SACM.clientAvatarChangeMessage.byteArray, playerId);
                await RemotePlayer.CreateAvatar(SACM.clientAvatarChangeMessage.loadMode, bundle);
            }
            catch (Exception ex)
            {
                BasisDebug.LogError($"ReceiveAvatarChangeRequest failed: {ex}");
            }
        }

        public BasisNetworkReceiver(ushort PlayerID)
        {
            playerId = PlayerID;
            hasID = true;
        }

        public void ClearAndRelease()
        {
            _playback.Reset();
            _windowEffectorMask = 0;
        }
    }
}
