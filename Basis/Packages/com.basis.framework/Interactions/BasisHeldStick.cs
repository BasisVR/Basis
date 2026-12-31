using Basis.BasisUI;
using Basis.Scripts.Common;

namespace Basis.Scripts.BasisSdk.Interactions
{
    /// <summary>
    /// Up and down of one hand's thumbstick while it moves something held at a distance. The player does not walk with that
    /// direction from the first moment the stick rests until the hold is over and it rests again. Sideways stays the player's.
    /// </summary>
    public sealed class BasisHeldStick
    {
        private readonly BasisLocks.LockContext _stickLock;
        private readonly BasisLocks.LockContext _movementLock = BasisLocks.GetContext(BasisLocks.Movement);
        private bool _asked;

        /// <param name="stickLock">What silences this whole stick, see <see cref="BasisLocks.LeftThumbstick"/>.</param>
        public BasisHeldStick(string stickLock)
        {
            _stickLock = BasisLocks.GetContext(stickLock);
        }

        /// <summary>Up and down is not for walking now.</summary>
        public bool Taken { get; private set; }
        /// <summary>What asked for it in the last frame.</summary>
        public BasisPickupInteractable Holder { get; private set; }

        /// <summary>How far the stick is pushed away from the player. Ask every frame it is wanted.</summary>
        /// <param name="direction">Where the push went when it began, or null at rest.</param>
        public float Read(BasisPickupInteractable holder, BasisStickAxis? direction, float push)
        {
            if (_stickLock.Count > 0 || _movementLock.Count > 0)
            {
                return 0f;
            }
            _asked = true;
            Holder = holder;
            if (!Taken)
            {
                // Whoever walks while taking hold of something goes on walking.
                Taken = direction == null;
                return 0f;
            }
            return direction == BasisStickAxis.Vertical ? push : 0f;
        }

        /// <summary>Call once a frame, before anything held asks.</summary>
        public void Tick(bool rests)
        {
            if (!_asked)
            {
                Holder = null;
                // A stick still pushed when the hold ends would move the player.
                Taken &= !rests;
            }
            _asked = false;
        }

        public void GiveBack()
        {
            Taken = _asked = false;
            Holder = null;
        }
    }
}
