using System.Collections.Generic;
using UnityEngine;

namespace SolarMajesty
{
    /// <summary>
    /// Which bot a click means, worked out on screen instead of with a physics ray.
    ///
    /// A ray at mouse-up misses a walking bot in two ways: the bot has left the cursor since the
    /// button went down, and its collider trails its body between physics steps (longer at slow game
    /// speeds, because the step is in game time). The miss then landed on whatever stood behind.
    /// </summary>
    public static class UnitPick
    {
        /// <summary>A bot's pick capsule on screen, in pixels. Radius 0 or less = not on screen.</summary>
        public struct Body
        {
            public Vector2 Low;
            public Vector2 High;
            public float Radius;
            /// <summary>Metres from the camera to the capsule's near side.</summary>
            public float Depth;
        }

        /// <summary>Depth to pass when nothing of that kind is under the cursor.</summary>
        public const float Nothing = float.PositiveInfinity;

        /// <summary>How far outside the body a click still counts, in pixels on a 1080-line screen.</summary>
        public const float SlackAt1080 = 20f;

        /// <summary>A press and release this close together are one click on one spot.</summary>
        public const float StillAt1080 = 12f;

        public static float Slack(int screenHeight) => SlackAt1080 * Scale(screenHeight);

        /// <summary>
        /// The bot nearest the cursor, or -1. Under the cursor beats beside it; between bots that
        /// overlap, the one in front wins. <paramref name="direct"/> is true when the cursor is on the body.
        /// </summary>
        public static int Nearest(IReadOnlyList<Body> bodies, Vector2 cursor, float slack, out bool direct)
        {
            direct = false;
            int best = -1;
            float bestGap = float.MaxValue;
            float bestDepth = float.MaxValue;
            if (bodies == null) return -1;
            for (int i = 0; i < bodies.Count; i++)
            {
                var b = bodies[i];
                if (b.Radius <= 0f) continue;
                float gap = Mathf.Max(0f, SegmentDistance(cursor, b.Low, b.High) - b.Radius);
                if (gap > slack) continue;
                bool closer = gap < bestGap - 0.01f;
                bool inFront = Mathf.Abs(gap - bestGap) <= 0.01f && b.Depth < bestDepth;
                if (!closer && !inFront) continue;
                best = i;
                bestGap = gap;
                bestDepth = b.Depth;
            }
            direct = best >= 0 && bestGap <= 0f;
            return best;
        }

        /// <summary>
        /// Whether the bot keeps the click against a flag pole or a building under the same cursor.
        /// On the body, only a pole in front of the bot wins. Beside the body, the player is more
        /// likely aiming at what the cursor is on, so any pole wins and so does a building in front.
        /// Props, ground and floating labels never take a click from a bot.
        /// </summary>
        public static bool Wins(bool direct, float botDepth, float poleDepth, float buildingDepth) =>
            direct
                ? botDepth <= poleDepth
                : float.IsPositiveInfinity(poleDepth) && botDepth <= buildingDepth;

        /// <summary>
        /// True when the pointer stayed put between press and release, so the bot under the press is
        /// the one the player meant even if it has walked on.
        /// </summary>
        public static bool SameSpot(Vector2 press, Vector2 release, int screenHeight) =>
            (press - release).sqrMagnitude <= Sq(StillAt1080 * Scale(screenHeight));

        private static float Scale(int screenHeight) => Mathf.Max(0.5f, screenHeight / 1080f);

        private static float Sq(float v) => v * v;

        private static float SegmentDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len = ab.sqrMagnitude;
            float t = len > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len) : 0f;
            return (p - (a + ab * t)).magnitude;
        }
    }
}
