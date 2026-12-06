// UI aim: where the player aims at on the menu of a hand. The aim is a ray from the eye through the estimated index fingertip (VR; without a controller, the palm of the avatar's hand), the pointer or the cursor (desktop). The items lie on the inside of a sphere
// (see ProjectOnSphere), so the ray is intersected with that sphere, exactly, and the hit is turned back into the flat layout coordinates (right, up; metres at menu scale 1 from the start) that
// Layout gives every item. Hovering, the slider, the drag and drop of the Avatar edit mode and the desktop pointer all use that one hit. No physics is involved.
// The menu holds it as _aim.

using UnityEngine;

namespace HVR.Freehand.Internal
{
    internal sealed class FreehandAim
    {
        private readonly FreehandMenuCore _menu;

        internal FreehandAim(FreehandMenuCore menu)
        {
            _menu = menu;
        }



        // Called from Start.
        internal void InitAim()
        {
        }

        // The ray from the eye through `probe` against the sphere of the menu of the hand. The sphere touches the plane of the menu at its start and its centre is `normal` times the radius
        // from there, towards the player, who is inside it: the ray leaves it through the far side, which is the part the menu lies on. A hit on the other half of the sphere (a palm behind the
        // eyes) or too far from the start (the menu does not go that far out) is a miss.
        internal void ComputeAim(int hand, Vector3 eye, Vector3 probe)
        {
            _menu._hands[hand].AimOk = 0;
            Vector3 dir = probe - eye;
            float len = dir.magnitude;
            if (len < 0.0001f) return;
            dir = dir / len;
            Vector3 n = _menu._hands[hand].Normal;
            float r = _menu._hands[hand].Radius;
            Vector3 start = _menu._hands[hand].Sph;   // the sphere's anchor (the flat layout may be slid across the sphere: Keep menus centred)
            Vector3 oc = eye - (start + n * r);
            float b = Vector3.Dot(oc, dir);
            float disc = b * b - (Vector3.Dot(oc, oc) - r * r);
            if (disc < 0f) return;
            float sq = Mathf.Sqrt(disc);
            for (int pass = 0; pass < 2; pass++)
            {
                float t = pass == 0 ? -b + sq : -b - sq;   // the far surface first (the eye is normally inside the sphere), the near one when the eye is outside
                if (t <= 0.01f) continue;
                Vector3 hit = eye + dir * t;
                Vector3 v = hit - start;
                float along = Vector3.Dot(v, n);
                if (along >= r) continue;                    // the half of the sphere on the player's side
                Vector3 perp = v - n * along;
                if (perp.magnitude > r * 0.95f) continue;    // as far out as the layout goes
                float k = _menu._hands[hand].MScale;
                _menu._hands[hand].AimX = Vector3.Dot(perp, _menu._hands[hand].MenuRot * Vector3.right) / k - _menu._centering.StartShiftX(hand);   // (flat coordinates are from Start)
                _menu._hands[hand].AimY = Vector3.Dot(perp, _menu._hands[hand].MenuRot * Vector3.up) / k - _menu._centering.StartShiftY(hand);
                _menu._hands[hand].AimHit = hit;
                _menu._hands[hand].AimOk = 1;
                return;
            }
        }

        // How far inside the area of an item the aim is: 0 at its centre up to 1 at its edge, 1000 when outside (or when there is no aim). The area is a rectangle of half width hw and half
        // height hh around the item's place (flat layout coordinates, metres at menu scale 1).
        internal float AimScore(int hand, float cx, float cy, float hw, float hh)
        {
            if (_menu._hands[hand].AimOk == 0) return 1000f;
            float x = Mathf.Abs(_menu._hands[hand].AimX - cx) / hw;
            float y = Mathf.Abs(_menu._hands[hand].AimY - cy) / hh;
            if (x > 1f || y > 1f) return 1000f;
            return x * x + y * y;
        }
    }
}
