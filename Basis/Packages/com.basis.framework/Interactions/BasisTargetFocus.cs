using UnityEngine;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// One hand's memory of what it has been reaching for. Every frame the hand offers its candidates
    /// with a strength from <see cref="BasisInteractTargetPicker.Strength"/>; strengths ease towards what
    /// was offered, and the target in place holds on until something else is clearly the better claim.
    /// It also remembers what was lit a moment ago, because squeezing a controller swings the pointer
    /// before the press registers.
    /// No allocations after construction.
    /// </summary>
    public sealed class BasisTargetFocus
    {
        /// <summary>How long a tracked hand takes to settle on a new claim, in seconds.</summary>
        public const float TrackedSettleTime = 0.045f;

        /// <summary>Head start the current target keeps over challengers.</summary>
        public const float HolderBonus = 0.12f;

        /// <summary>
        /// How long after the last aimed target an off-aim one may light up, in seconds. Keeps a prop
        /// beside the hand from flashing as the pointer crosses the gap between two others.
        /// </summary>
        public const float NearbyDelay = 0.15f;

        /// <summary>How far before the squeeze the lit target is looked up, in seconds.</summary>
        public const float SqueezeLookback = 0.06f;

        /// <summary>How long a target has to have been lit for a squeeze to hold on to it, in seconds.</summary>
        public const float SqueezeSteadyTime = 0.12f;

        /// <summary>How long a squeeze may take to become a press, in seconds.</summary>
        public const float SqueezeWindow = 0.35f;

        /// <summary>How long a press waits for a target that is not lit yet, in seconds.</summary>
        public const float EarlyPressWindow = 0.15f;

        private const float ForgetStrength = 0.02f;
        private const int Capacity = 24;
        private const int HistoryCapacity = 8;

        private struct Claim
        {
            public BasisInteractableObject Target;
            public BasisInteractReach Reach;
            public float Offered;
            public float Strength;
            public Vector3 Point;
            public Vector3 Center;
            public bool Rejected;
        }

        private struct LitRecord
        {
            public BasisInteractableObject Target;
            public float Time;
        }

        private readonly Claim[] _claims = new Claim[Capacity];
        private int _claimCount;
        private readonly LitRecord[] _history = new LitRecord[HistoryCapacity];
        private int _historyHead;
        private int _historyCount;
        private float _lastAimedTime = float.NegativeInfinity;

        /// <summary>Starts a frame: nothing is on offer until <see cref="Offer"/> says so.</summary>
        public void Begin()
        {
            for (int index = 0; index < _claimCount; index++)
            {
                _claims[index].Offered = 0f;
                _claims[index].Rejected = false;
            }
        }

        /// <summary>Puts a candidate forward. A target offered more than once keeps its strongest claim.</summary>
        public void Offer(BasisInteractableObject target, BasisInteractReach reach, float strength, Vector3 point, Vector3 center)
        {
            if (strength <= 0f)
            {
                return;
            }

            int slot = IndexOf(target);
            if (slot < 0)
            {
                slot = _claimCount < Capacity ? _claimCount++ : WeakestSlot(strength);
                if (slot < 0)
                {
                    return;
                }
                _claims[slot] = new Claim { Target = target };
            }
            else if (strength <= _claims[slot].Offered)
            {
                return;
            }

            _claims[slot].Offered = strength;
            _claims[slot].Reach = reach;
            _claims[slot].Point = point;
            _claims[slot].Center = center;
        }

        /// <summary>Eases every claim towards what was offered this frame and forgets the ones that faded out.</summary>
        /// <param name="settleTime">Time constant in seconds; zero follows the offers exactly.</param>
        public void Settle(float deltaTime, float settleTime)
        {
            float blend = settleTime > 0f ? 1f - Mathf.Exp(-deltaTime / settleTime) : 1f;
            for (int index = _claimCount - 1; index >= 0; index--)
            {
                ref Claim claim = ref _claims[index];
                claim.Strength += (claim.Offered - claim.Strength) * blend;
                if (claim.Offered <= 0f && claim.Strength < ForgetStrength)
                {
                    _claims[index] = _claims[--_claimCount];
                    _claims[_claimCount] = default;
                }
            }
        }

        /// <summary>The strongest claim on offer this frame that has not been rejected.</summary>
        public bool TryPick(BasisInteractableObject holder, float now, out BasisInteractableObject target, out BasisInteractReach reach, out Vector3 point, out Vector3 center)
        {
            int best = -1;
            float bestStrength = 0f;
            bool nearbyAllowed = now - _lastAimedTime >= NearbyDelay;
            for (int index = 0; index < _claimCount; index++)
            {
                ref Claim claim = ref _claims[index];
                if (claim.Offered <= 0f || claim.Rejected)
                {
                    continue;
                }
                bool holds = ReferenceEquals(claim.Target, holder);
                if (claim.Reach == BasisInteractReach.Nearby && !holds && !nearbyAllowed)
                {
                    continue;
                }
                float strength = claim.Strength + (holds ? HolderBonus : 0f);
                if (best < 0 || strength > bestStrength)
                {
                    best = index;
                    bestStrength = strength;
                }
            }

            if (best < 0)
            {
                target = null;
                reach = BasisInteractReach.None;
                point = center = default;
                return false;
            }

            target = _claims[best].Target;
            reach = _claims[best].Reach;
            point = _claims[best].Point;
            center = _claims[best].Center;
            return true;
        }

        /// <summary>Takes a candidate out of this frame, so the next best can be picked.</summary>
        public void Reject(BasisInteractableObject target)
        {
            int slot = IndexOf(target);
            if (slot >= 0)
            {
                _claims[slot].Rejected = true;
            }
        }

        /// <summary>Notes which target ended the frame lit, or null for none.</summary>
        public void NoteLit(BasisInteractableObject target, BasisInteractReach reach, float now)
        {
            if (target != null && reach < BasisInteractReach.Nearby)
            {
                _lastAimedTime = now;
            }
            if (_historyCount > 0 && ReferenceEquals(_history[_historyHead].Target, target))
            {
                return;
            }
            _historyHead = (_historyHead + 1) % HistoryCapacity;
            _history[_historyHead] = new LitRecord { Target = target, Time = now };
            _historyCount = Mathf.Min(_historyCount + 1, HistoryCapacity);
        }

        /// <summary>
        /// The target that was steadily lit just before a squeeze began, or null when the pointer was
        /// still travelling or on nothing.
        /// </summary>
        public BasisInteractableObject SteadyBefore(float squeezeTime)
        {
            float time = squeezeTime - SqueezeLookback;
            float until = float.PositiveInfinity;
            for (int back = 0; back < _historyCount; back++)
            {
                ref LitRecord record = ref _history[(_historyHead - back + HistoryCapacity) % HistoryCapacity];
                if (record.Time <= time)
                {
                    return Mathf.Min(until, squeezeTime) - record.Time >= SqueezeSteadyTime ? record.Target : null;
                }
                until = record.Time;
            }
            return null;
        }

        /// <summary>Forgets everything, for a pointer that was switched off or handed over.</summary>
        public void Clear()
        {
            System.Array.Clear(_claims, 0, _claimCount);
            _claimCount = 0;
            System.Array.Clear(_history, 0, HistoryCapacity);
            _historyCount = 0;
            _lastAimedTime = float.NegativeInfinity;
        }

        private int IndexOf(BasisInteractableObject target)
        {
            for (int index = 0; index < _claimCount; index++)
            {
                if (ReferenceEquals(_claims[index].Target, target))
                {
                    return index;
                }
            }
            return -1;
        }

        private int WeakestSlot(float strength)
        {
            int weakest = -1;
            float weakestStrength = strength;
            for (int index = 0; index < _claimCount; index++)
            {
                float held = Mathf.Max(_claims[index].Offered, _claims[index].Strength);
                if (held < weakestStrength)
                {
                    weakest = index;
                    weakestStrength = held;
                }
            }
            return weakest;
        }
    }
}
