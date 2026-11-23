using UnityEngine;

namespace Ditching.Scenario
{
    public enum FafApproachStatus
    {
        NotApplicable,
        NotReached,
        NoAssessedViolation,
        Unstable
    }

    public readonly struct StabilizedApproach
    {
        const float MetersPerFoot = 0.3048f;
        const float KnotsPerMps = 3600f / 1852f;
        const float ReferenceHeightM = 1000f * MetersPerFoot; // 기존 FAF 거리 유도의 기준 높이.
        // FSF ALAR Briefing Note 7.1, Table 1, item 5. 일반 기준이며 별도 브리핑 예외는 모델에 없다.
        const float DescentLimitFpm = 1000f;

        public FafApproachStatus Status { get; }
        public bool HasSample => Status == FafApproachStatus.NoAssessedViolation || Status == FafApproachStatus.Unstable;
        public float TimeSec { get; }
        public float AltitudeM { get; }
        public float AltitudeDeviationM => AltitudeM - ReferenceHeightM;
        public float TrueAirspeedMps { get; }
        public float EquivalentAirspeedKt { get; }
        public float GroundSpeedMps { get; }
        public float DescentFpm { get; }
        public float CrossTrackM { get; } // 착륙 방향 오른쪽이 양수.

        internal static readonly StabilizedApproach AwaitingCrossing = new StabilizedApproach(FafApproachStatus.NotReached);

        StabilizedApproach(FafApproachStatus status) : this() => Status = status;

        StabilizedApproach(float timeSec, float altitudeM, Vector3 groundVelocity, Vector3 wind, float crossTrackM)
        {
            TimeSec = timeSec;
            AltitudeM = altitudeM;
            TrueAirspeedMps = (groundVelocity - wind).magnitude;
            float densityRatio = Atmosphere.Density(altitudeM) / Atmosphere.RhoSeaLevel;
            EquivalentAirspeedKt = TrueAirspeedMps * Mathf.Sqrt(densityRatio) * KnotsPerMps;
            GroundSpeedMps = new Vector2(groundVelocity.x, groundVelocity.z).magnitude;
            DescentFpm = -groundVelocity.y * 60f / MetersPerFoot;
            CrossTrackM = crossTrackM;
            // 이 활공 FAF에 적용할 고도·횡편차 허용치와 착륙 기준속도가 확보되면 판정에 추가한다.
            Status = ExceedsDescentLimit(DescentFpm) ? FafApproachStatus.Unstable : FafApproachStatus.NoAssessedViolation;
        }

        public static bool ExceedsDescentLimit(float descentFpm) => descentFpm > DescentLimitFpm;

        internal static StabilizedApproach AtCrossing(Vector2 faf, Vector2 direction, float datumY,
            Vector3 beforePosition, Vector3 afterPosition, Vector3 beforeVelocity, Vector3 afterVelocity,
            float beforeTime, float afterTime, Vector3 wind)
        {
            Vector2 beforeXZ = new Vector2(beforePosition.x, beforePosition.z) - faf;
            Vector2 afterXZ = new Vector2(afterPosition.x, afterPosition.z) - faf;
            float before = Vector2.Dot(beforeXZ, direction);
            float after = Vector2.Dot(afterXZ, direction);
            if (before >= 0f || after < 0f) return AwaitingCrossing;

            float fraction = -before / (after - before);
            var right = new Vector2(direction.y, -direction.x);
            return new StabilizedApproach(
                Mathf.Lerp(beforeTime, afterTime, fraction),
                Mathf.Lerp(beforePosition.y, afterPosition.y, fraction) - datumY,
                Vector3.Lerp(beforeVelocity, afterVelocity, fraction), wind,
                Mathf.Lerp(Vector2.Dot(beforeXZ, right), Vector2.Dot(afterXZ, right), fraction));
        }

        internal string Describe()
        {
            if (!HasSample) return "FAF 스테이션 미통과";
            string outcome = Status == FafApproachStatus.Unstable
                ? $"불안정 접근 (강하율 {DescentFpm:F1} > {DescentLimitFpm:F0} ft/min)"
                : $"강하율 기준 이내 ({DescentFpm:F1} ft/min)";
            return $"{outcome} / {TimeSec:F3}s, 고도 {AltitudeM:F1}m (편차 {AltitudeDeviationM:+0.0;-0.0;0}m), " +
                $"TAS {TrueAirspeedMps:F1}m/s, EAS {EquivalentAirspeedKt:F1}kt, GS {GroundSpeedMps:F1}m/s, " +
                $"횡편차 {CrossTrackM:+0.0;-0.0;0}m / 고도·속도·횡편차 판정 보류";
        }
    }
}
