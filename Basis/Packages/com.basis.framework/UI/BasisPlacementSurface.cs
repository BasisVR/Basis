using UnityEngine;

namespace Basis.Scripts.UI
{
    /// <summary>
    /// The ground under the whole of a box being placed. Rough ground is taken as the plane through what lies under
    /// the box rather than the one triangle that is pointed at, so that the box does not twitch from bump to bump.
    /// </summary>
    internal sealed class BasisPlacementSurface
    {
        private const int Side = 5, Samples = Side * Side;
        private const float Inset = 0.9f;
        private const int Enough = Samples * 2 / 5;
        private const float FlatShare = 0.005f, SmallestFlat = 0.002f;
        private const float NarrowestShare = 0.25f, DepthShare = 0.75f, SmallestDepth = 0.02f;
        private const float HighSpots = 2f;
        private const float EaseSeconds = 0.08f;
        private const float SameSurface = 0.7f, SameSide = 0.5f;

        private readonly Vector3[] _points = new Vector3[Samples];
        private int _count;
        private float _rough, _rest;

        /// <summary>Zero while there is no surface.</summary>
        public Vector3 Normal;

        /// <summary>How far above the point that was hit the box rests, so that it is on the high spots.</summary>
        public float Lift;

        public void Reset()
        {
            Normal = Vector3.zero;
            Lift = _rough = _rest = 0f;
        }

        /// <param name="narrowest">The least width that is looked at, thin things would lean with every grain otherwise.</param>
        public void Measure(Vector3 point, Vector3 hitNormal, Quaternion rotation, Vector3 halfExtents, float narrowest, int mask, float deltaTime)
        {
            Footprint(rotation, halfExtents, hitNormal, narrowest, out Vector3 across, out Vector3 along);
            float reach = Mathf.Max(across.magnitude, along.magnitude);

            Sample(point, hitNormal, across, along, reach * DepthShare, mask);
            bool flat = IsFlat(point, hitNormal, Mathf.Max(SmallestFlat, reach * FlatShare));

            Vector3 goal = hitNormal;
            float middle = 0f, rest = 0f, rough = 0f;
            if (!flat || _rough > 0f)
            {
                Vector3 from = Vector3.Dot(Normal, hitNormal) > SameSide ? Normal : hitNormal;
                if (from != hitNormal)
                {
                    Sample(point, from, across, along, reach * DepthShare, mask);
                }
                if (TryFit(point, from, across, along, out Vector3 fitted, out middle, out float high) && !flat)
                {
                    goal = fitted;
                    rest = high;
                    rough = 1f;
                }
            }

            bool same = Vector3.Dot(Normal, goal) > SameSurface;
            float ease = same ? 1f - Mathf.Exp(-deltaTime / EaseSeconds) : 1f;
            Normal = Vector3.Slerp(same ? Normal : goal, goal, ease).normalized;
            _rest = Mathf.Lerp(_rest, rest, ease);
            _rough = same ? Mathf.MoveTowards(_rough, rough, deltaTime / EaseSeconds) : rough;
            Lift = middle * _rough + _rest;
        }

        /// <summary>The two halves of the side of the box that faces the surface.</summary>
        private static void Footprint(Quaternion rotation, Vector3 halfExtents, Vector3 normal, float narrowest, out Vector3 across, out Vector3 along)
        {
            Vector3 local = Quaternion.Inverse(rotation) * normal;
            local = new Vector3(Mathf.Abs(local.x), Mathf.Abs(local.y), Mathf.Abs(local.z));
            int facing = local.y >= local.x && local.y >= local.z ? 1 : local.z >= local.x ? 2 : 0;
            int first = facing == 0 ? 1 : 0, second = facing == 2 ? 1 : 2;

            float least = Mathf.Max(narrowest, Mathf.Max(halfExtents[first], halfExtents[second]) * NarrowestShare);
            Vector3 firstAxis = Vector3.zero, secondAxis = Vector3.zero;
            firstAxis[first] = Mathf.Max(halfExtents[first], least);
            secondAxis[second] = Mathf.Max(halfExtents[second], least);
            across = rotation * firstAxis;
            along = rotation * secondAxis;
        }

        private void Sample(Vector3 point, Vector3 normal, Vector3 across, Vector3 along, float depth, int mask)
        {
            _count = 0;
            across = Vector3.ProjectOnPlane(across, normal);
            along = Vector3.ProjectOnPlane(along, normal);

            // From below what hangs over the point, a table top is not the floor under it.
            float above = depth;
            if (Physics.Raycast(point + normal * SmallestDepth, normal, out RaycastHit cover, depth, mask, QueryTriggerInteraction.Ignore))
            {
                above = Mathf.Max(SmallestDepth, cover.distance * Inset);
            }

            for (int Index = 0; Index < Samples; Index++)
            {
                float x = (Index % Side * 2f / (Side - 1) - 1f) * Inset;
                float y = (Index / Side * 2f / (Side - 1) - 1f) * Inset;
                Vector3 start = point + across * x + along * y + normal * above;
                if (Physics.Raycast(start, -normal, out RaycastHit hit, above + depth, mask, QueryTriggerInteraction.Ignore))
                {
                    _points[_count++] = hit.point;
                }
            }
        }

        private bool IsFlat(Vector3 point, Vector3 normal, float tolerance)
        {
            if (_count < Enough)
            {
                return true;
            }
            int level = 0;
            for (int Index = 0; Index < _count; Index++)
            {
                if (Mathf.Abs(Vector3.Dot(_points[Index] - point, normal)) <= tolerance)
                {
                    level++;
                }
            }
            return level >= Enough;
        }

        /// <summary>The plane closest to all samples.</summary>
        /// <param name="middle">How far above the point that plane is.</param>
        /// <param name="high">How far the high spots are above the plane. A single spike does not count in full.</param>
        private bool TryFit(Vector3 point, Vector3 normal, Vector3 across, Vector3 along, out Vector3 fitted, out float middle, out float high)
        {
            fitted = normal;
            middle = high = 0f;
            if (_count < Enough)
            {
                return false;
            }

            Vector3 u = Vector3.ProjectOnPlane(across.sqrMagnitude > along.sqrMagnitude ? across : along, normal).normalized;
            Vector3 v = Vector3.Cross(normal, u);
            Vector3 mean = Vector3.zero;
            for (int Index = 0; Index < _count; Index++)
            {
                mean += _points[Index] - point;
            }
            mean /= _count;

            float uu = 0f, uv = 0f, vv = 0f, uw = 0f, vw = 0f;
            for (int Index = 0; Index < _count; Index++)
            {
                Vector3 offset = _points[Index] - point - mean;
                float a = Vector3.Dot(offset, u), b = Vector3.Dot(offset, v), w = Vector3.Dot(offset, normal);
                uu += a * a;
                uv += a * b;
                vv += b * b;
                uw += a * w;
                vw += b * w;
            }
            float determinant = uu * vv - uv * uv;
            if (determinant <= uu * vv * 0.01f)
            {
                return false;
            }
            float slopeU = (uw * vv - vw * uv) / determinant;
            float slopeV = (vw * uu - uw * uv) / determinant;
            fitted = (normal - u * slopeU - v * slopeV).normalized;
            middle = Vector3.Dot(mean, fitted);

            float highest = 0f, squares = 0f;
            for (int Index = 0; Index < _count; Index++)
            {
                float above = Vector3.Dot(_points[Index] - point, fitted) - middle;
                highest = Mathf.Max(highest, above);
                squares += above * above;
            }
            high = Mathf.Min(highest, Mathf.Sqrt(squares / _count) * HighSpots);
            return true;
        }
    }
}
