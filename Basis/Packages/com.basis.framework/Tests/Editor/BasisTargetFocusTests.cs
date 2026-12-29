using System.Collections.Generic;
using Basis.Scripts.BasisSdk.Interactions;
using NUnit.Framework;
using UnityEngine;

namespace Basis.Tests.Interactions
{
    /// <summary>
    /// Pins how a hand holds on to a target over time: small wobbles do not switch it, a clear change of
    /// aim does, and a squeeze keeps what was lit before the hand closed.
    /// </summary>
    public class BasisTargetFocusTests
    {
        private const float Frame = 1f / 90f;

        private readonly List<GameObject> _spawned = new List<GameObject>();
        private BasisTargetFocus _focus;
        private BasisInteractableObject _first;
        private BasisInteractableObject _second;
        private BasisInteractableObject _lit;
        private float _now;

        [SetUp]
        public void SetUp()
        {
            _focus = new BasisTargetFocus();
            _first = Spawn();
            _second = Spawn();
            _lit = null;
            _now = 10f;
        }

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject spawned in _spawned)
            {
                Object.DestroyImmediate(spawned);
            }
            _spawned.Clear();
        }

        private BasisInteractableObject Spawn()
        {
            GameObject spawned = new GameObject("Prop");
            spawned.SetActive(false);
            _spawned.Add(spawned);
            return spawned.AddComponent<BasisPickupInteractable>();
        }

        private void Run(float seconds, float first, float second, BasisInteractReach reach = BasisInteractReach.Aimed)
        {
            for (float end = _now + seconds; _now < end; _now += Frame)
            {
                _focus.Begin();
                _focus.Offer(_first, reach, first, Vector3.zero, Vector3.zero);
                _focus.Offer(_second, BasisInteractReach.Aimed, second, Vector3.zero, Vector3.zero);
                _focus.Settle(Frame, BasisTargetFocus.TrackedSettleTime);
                _lit = _focus.TryPick(_lit, _now, out BasisInteractableObject target, out BasisInteractReach picked, out _, out _) ? target : null;
                _focus.NoteLit(_lit, picked, _now);
            }
        }

        [Test]
        public void TheFirstCandidate_LightsAtOnce()
        {
            Run(Frame, 2.2f, 0f);
            Assert.AreSame(_first, _lit);
        }

        [Test]
        public void AWobbleBetweenTwoClosePropsKeepsTheTarget()
        {
            Run(0.3f, 2.5f, 2.4f);
            for (int wobble = 0; wobble < 10; wobble++)
            {
                Run(Frame * 2f, 2.42f, 2.5f);
                Assert.AreSame(_first, _lit);
                Run(Frame * 2f, 2.5f, 2.42f);
                Assert.AreSame(_first, _lit);
            }
        }

        [Test]
        public void AClearChangeOfAim_SwitchesWithinATenthOfASecond()
        {
            Run(0.3f, 3f, 0f);
            Run(0.1f, 0f, 3f);
            Assert.AreSame(_second, _lit);
        }

        [Test]
        public void ANearbyProp_DoesNotFlashAsTheAimCrossesAGap()
        {
            Run(0.3f, 0.6f, 3f, BasisInteractReach.Nearby);
            Assert.AreSame(_second, _lit);
            Run(0.08f, 0.6f, 0f, BasisInteractReach.Nearby);
            Assert.IsNull(_lit);
            Run(0.12f, 0.6f, 0f, BasisInteractReach.Nearby);
            Assert.AreSame(_first, _lit);
        }

        [Test]
        public void ARejectedCandidate_MakesWayForTheNextBest()
        {
            _focus.Begin();
            _focus.Offer(_first, BasisInteractReach.Aimed, 2.7f, Vector3.zero, Vector3.zero);
            _focus.Offer(_second, BasisInteractReach.Aimed, 2.1f, Vector3.zero, Vector3.zero);
            _focus.Settle(Frame, 0f);
            _focus.Reject(_first);
            Assert.IsTrue(_focus.TryPick(null, _now, out BasisInteractableObject target, out _, out _, out _));
            Assert.AreSame(_second, target);
        }

        [Test]
        public void ASqueeze_RemembersWhatWasSteadilyLit()
        {
            Run(0.4f, 3f, 0f);
            Run(0.05f, 0f, 3f);
            Assert.AreSame(_first, _focus.SteadyBefore(_now));
        }

        [Test]
        public void ASqueezeAfterSweepingAcrossAProp_DoesNotGoBackToIt()
        {
            Run(0.05f, 3f, 0f);
            Run(0.05f, 0f, 3f);
            Assert.IsNull(_focus.SteadyBefore(_now));
        }
    }
}
