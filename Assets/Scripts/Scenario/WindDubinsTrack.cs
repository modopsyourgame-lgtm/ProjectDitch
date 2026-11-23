using UnityEngine;

namespace Ditching.Scenario
{
    // Projection uses ground-space chords with at most about one metre of arc sagitta.
    // The ground tangent and feed-forward bank still come from the analytic air arc.
    internal sealed class WindDubinsTrack
    {
        readonly DubinsPath.DubinsSegment[] air;
        readonly Vector2[][] points;
        readonly float[][] distance;
        readonly float[] startAirM, startGroundM;
        readonly Vector2 wind;
        readonly float speed;
        internal float Length { get; }

        internal WindDubinsTrack(DubinsPath.DubinsSegment[] segments, float speed, Vector2 wind)
        {
            air = segments;
            this.speed = speed;
            this.wind = wind;
            points = new Vector2[air.Length][];
            distance = new float[air.Length][];
            startAirM = new float[air.Length];
            startGroundM = new float[air.Length];
            for (int i = 0; i < air.Length; i++)
            {
                var segment = air[i];
                startAirM[i] = i == 0 ? 0f : startAirM[i - 1] + air[i - 1].length;
                startGroundM[i] = Length;
                int count = segment.kind == 'S' ? 1 : Mathf.Max(1,
                    Mathf.CeilToInt(segment.length / Mathf.Sqrt(8f * segment.radius)));
                points[i] = new Vector2[count + 1];
                distance[i] = new float[count + 1];
                for (int j = 0; j <= count; j++)
                {
                    float airM = segment.length * j / count;
                    points[i][j] = DubinsPath.GroundPoint(segment, airM, startAirM[i], speed, wind, out _);
                    if (j > 0) distance[i][j] = distance[i][j - 1] + Vector2.Distance(points[i][j - 1], points[i][j]);
                }
                Length += distance[i][count];
            }
        }

        internal void Project(int i, Vector2 position, out float alongAirM, out float crossTrackM,
            out float groundTrackDeg, out float airCurvaturePerM)
        {
            var segment = air[i];
            var track = points[i];
            int count = track.Length - 1;
            float best = float.PositiveInfinity;
            float fraction = 0f;
            for (int j = 0; j < count; j++)
            {
                Vector2 chord = track[j + 1] - track[j];
                float t = chord.sqrMagnitude > 0f
                    ? Mathf.Clamp01(Vector2.Dot(position - track[j], chord) / chord.sqrMagnitude) : 0f;
                float difference = (position - track[j] - chord * t).sqrMagnitude;
                if (difference >= best) continue;
                best = difference;
                fraction = (j + t) / count;
            }
            alongAirM = segment.length * fraction;
            Vector2 point = DubinsPath.GroundPoint(segment, alongAirM, startAirM[i], speed, wind, out var velocity);
            Vector2 tangent = velocity.normalized;
            Vector2 offset = position - point;
            if (fraction == 1f)
            {
                float overshoot = Vector2.Dot(offset, tangent);
                // A projection clamped at the terminal sample has not necessarily passed its station.
                alongAirM = overshoot >= 0f ? segment.length + overshoot
                    : Mathf.Max(0f, segment.length + overshoot);
            }
            crossTrackM = Vector2.Dot(offset, new Vector2(-tangent.y, tangent.x));
            groundTrackDeg = WindKinematics.Heading(tangent);
            airCurvaturePerM = segment.kind == 'S' ? 0f : (segment.kind == 'R' ? 1f : -1f) / segment.radius;
        }

        internal float Progress(int segment, float alongAirM)
        {
            var values = distance[segment];
            float sampleIndex = Mathf.Clamp01(alongAirM / air[segment].length) * (values.Length - 1);
            int left = Mathf.Min((int)sampleIndex, values.Length - 2);
            return startGroundM[segment] + Mathf.Lerp(values[left], values[left + 1], sampleIndex - left);
        }
    }
}
