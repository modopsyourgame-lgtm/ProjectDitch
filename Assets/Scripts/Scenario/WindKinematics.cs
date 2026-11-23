using UnityEngine;

namespace Ditching.Scenario
{
    internal static class WindKinematics
    {
        internal static Vector2 Horizontal(Vector3 v) => new Vector2(v.x, v.z);
        internal static bool Present(Vector2 wind) => wind.x != 0f || wind.y != 0f;
        internal static Vector2 Track(float headingDeg)
        {
            float headingRad = headingDeg * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(headingRad), Mathf.Cos(headingRad));
        }

        internal static float Heading(Vector2 direction)
            => Mathf.Atan2(direction.x, direction.y) * Mathf.Rad2Deg;

        // Resolve the velocity triangle for a desired ground track.
        internal static bool TryTrack(Vector2 track, float airspeed, Vector2 wind,
            out Vector2 airVelocity, out float groundSpeed)
        {
            float alongWind = Vector2.Dot(wind, track);
            var crosswind = wind - alongWind * track;
            float forwardSquared = airspeed * airspeed - crosswind.sqrMagnitude;
            float forwardAir = Mathf.Sqrt(Mathf.Max(0f, forwardSquared));
            groundSpeed = forwardAir + alongWind;
            airVelocity = track * forwardAir - crosswind;
            return airspeed > 0f && forwardSquared >= 0f && groundSpeed > 0f;
        }

        internal static float CrabHeading(float trackDeg, float airspeed, Vector2 wind)
            => TryTrack(Track(trackDeg), airspeed, wind, out var airVelocity, out _)
                ? Heading(airVelocity) : trackDeg;

        internal static float TravelTime(float distance, Vector2 track, float airspeed, Vector2 wind)
        {
            if (distance <= 0f) return 0f;
            return TryTrack(track, airspeed, wind, out _, out float groundSpeed)
                ? distance / groundSpeed : float.PositiveInfinity;
        }
        internal static float ChannelTravelTime(TerrainPolygon site, Vector2 from, float heading,
            float airspeed, Vector2 wind)
        {
            Vector2 track = Track(heading);
            if (!site.TryGetStripCenterline(out var centerline))
                return TravelTime(site.DistanceToBoundaryAlong(from, heading), track, airspeed, wind);

            int segment = 0;
            Vector2 closest = centerline[0];
            float closestSquared = float.PositiveInfinity;
            for (int i = 0; i < centerline.Length - 1; i++)
            {
                Vector2 a = centerline[i], chord = centerline[i + 1] - a;
                float lengthSquared = chord.sqrMagnitude;
                float t = lengthSquared > 0f ? Mathf.Clamp01(Vector2.Dot(from - a, chord) / lengthSquared) : 0f;
                Vector2 point = a + t * chord;
                float squared = (from - point).sqrMagnitude;
                if (squared >= closestSquared) continue;
                closestSquared = squared;
                segment = i;
                closest = point;
            }

            bool forward = Vector2.Dot(centerline[segment + 1] - centerline[segment], track) >= 0f;
            int step = forward ? 1 : -1;
            int endpoint = forward ? segment + 1 : segment;
            float time = 0f;
            for (int i = endpoint; i >= 0 && i < centerline.Length; i += step)
            {
                Vector2 leg = centerline[i] - closest;
                float distance = leg.magnitude;
                if (distance > 0f) time += TravelTime(distance, leg / distance, airspeed, wind);
                closest = centerline[i];
            }
            return time;
        }
    }
}
