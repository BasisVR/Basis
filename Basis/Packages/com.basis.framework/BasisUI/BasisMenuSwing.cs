using UnityEngine;

namespace Basis.BasisUI
{
    /// <summary>
    /// The give in the beam a menu is held by. The held point is pulled towards where the hand aims as if on a
    /// springy line: it trails a swing, runs on a little when the hand stops, and glides out when let go.
    /// </summary>
    public struct BasisMenuSwing
    {
        private const float StiffRate = 16f;
        private const float LooseRate = 6f;
        private const float Damping = 0.7f;
        private const float LongestStep = 1f / 120f;
        private const float LongestFrame = 0.1f;
        private const float GlideTime = 0.12f;
        private const float RestSpeed = 0.01f;

        public Vector3 Point { get; private set; }
        public Vector3 Velocity { get; private set; }

        public void Take(Vector3 point)
        {
            Point = point;
            Velocity = Vector3.zero;
        }

        /// <param name="give">How much the line gives, 0 to 1. Nothing at zero.</param>
        /// <param name="slack">The furthest the point may trail the aim.</param>
        public void Pull(Vector3 aim, float give, float slack, float time)
        {
            time = Mathf.Min(time, LongestFrame);
            if (time <= 0f)
            {
                return;
            }
            if (give <= 0f)
            {
                Velocity = (aim - Point) / time;
                Point = aim;
                return;
            }

            float rate = Mathf.Lerp(StiffRate, LooseRate, give);
            int steps = Mathf.CeilToInt(time / LongestStep);
            float step = time / steps;
            Vector3 point = Point;
            Vector3 velocity = Velocity;
            for (int index = 0; index < steps; index++)
            {
                velocity += ((aim - point) * (rate * rate) - velocity * (2f * Damping * rate)) * step;
                point += velocity * step;
            }

            Vector3 behind = point - aim;
            if (behind.sqrMagnitude > slack * slack)
            {
                point = aim + behind.normalized * slack;
            }
            Point = point;
            Velocity = velocity;
        }

        /// <summary>Lets go. What is left of the swing carries the point at most <paramref name="reach"/> further.</summary>
        public void Release(float reach) => Velocity = Vector3.ClampMagnitude(Velocity, reach / GlideTime);

        /// <summary>Runs on after a release. False once it has come to rest.</summary>
        public bool Glide(float time)
        {
            float left = Mathf.Exp(-time / GlideTime);
            Point += Velocity * (GlideTime * (1f - left));
            Velocity *= left;
            return Velocity.sqrMagnitude > RestSpeed * RestSpeed;
        }

        /// <summary>The bend of a line that leaves the hand along <paramref name="aim"/> and ends at <paramref name="end"/>.</summary>
        public static Vector3 Bend(Vector3 start, Vector3 aim, Vector3 end) =>
            (aim * Vector3.Distance(start, end) - (end - start)) * 0.5f;
    }
}
