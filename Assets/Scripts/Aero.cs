using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 대기 모델. 해면 1.225 kg/m^3, 스케일하이트 8500 m 지수 감소.
    /// </summary>
    public static class Atmosphere
    {
        public const float RhoSeaLevel = 1.225f;
        public const float ScaleHeight = 8500f;

        public static float Density(float altitudeMeters)
        {
            if (altitudeMeters < 0f) altitudeMeters = 0f;
            return RhoSeaLevel * Mathf.Exp(-altitudeMeters / ScaleHeight);
        }
    }

    /// <summary>
    /// 스펙 그대로의 2D 익형 계수.
    ///   CL = 2*PI*alpha (라디안, 선형)
    ///   alpha > 15deg 실속: 15deg 값에서 30deg 까지 선형으로 30% 까지 감소
    ///   CD = CD0 + CL^2 / (PI * AR * e)
    /// 30deg 초과 구간은 스펙에 정의가 없으므로, 90deg 에서 CL=0 이 되도록
    /// 선형 감쇠시키고 90deg 를 넘으면 뒤에서 흐름이 들어오는 것으로 보아 부호를 뒤집는다.
    /// (착수 후 텀블링에서 수치가 폭주하지 않게 하기 위한 최소 확장이며,
    ///  스펙이 정의한 0~30deg 구간은 한 글자도 바꾸지 않았다.)
    /// </summary>
    public static class AirfoilModel
    {
        public const float StallStartRad = 15f * Mathf.Deg2Rad;
        public const float StallEndRad = 30f * Mathf.Deg2Rad;
        public const float StallResidual = 0.30f;

        public static float ClAtStallStart => 2f * Mathf.PI * StallStartRad; // 1.6449

        public static float Cl(float alphaRad)
        {
            // [-pi, pi] 로 접기
            float a = Mathf.Repeat(alphaRad + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
            float sign = a < 0f ? -1f : 1f;
            float m = Mathf.Abs(a);

            float reverseSign = 1f;
            if (m > Mathf.PI * 0.5f) { m = Mathf.PI - m; reverseSign = -1f; }

            float cl;
            if (m <= StallStartRad)
            {
                cl = 2f * Mathf.PI * m;
            }
            else if (m <= StallEndRad)
            {
                float t = (m - StallStartRad) / (StallEndRad - StallStartRad);
                cl = Mathf.Lerp(ClAtStallStart, StallResidual * ClAtStallStart, t);
            }
            else
            {
                // 스펙 범위 밖: 30deg 잔존값에서 90deg 0 까지 선형 감쇠
                float t = (m - StallEndRad) / (Mathf.PI * 0.5f - StallEndRad);
                cl = Mathf.Lerp(StallResidual * ClAtStallStart, 0f, Mathf.Clamp01(t));
            }

            return cl * sign * reverseSign;
        }

        public static float Cd(float cl, float cd0, float aspectRatio, float oswald)
        {
            return cd0 + (cl * cl) / (Mathf.PI * aspectRatio * oswald);
        }

        public static bool IsStalled(float alphaRad)
        {
            float a = Mathf.Repeat(alphaRad + Mathf.PI, 2f * Mathf.PI) - Mathf.PI;
            return Mathf.Abs(a) > StallStartRad;
        }
    }

    public enum ControlChannel { None, Elevator, AileronLeft, AileronRight, Rudder }

    public enum Section { Nose = 0, ForwardFuselage = 1, CenterFuselage = 2, AftFuselageTail = 3, LeftWing = 4, RightWing = 5 }

    /// <summary>
    /// 스트립 이론 표면 하나. 모든 벡터는 기체 로컬(바디) 프레임.
    /// </summary>
    [System.Serializable]
    public class AeroSurface
    {
        public string name;
        public Vector3 localPos;     // 1/4 시위점 (로컬)
        public Vector3 chordAxis;    // 시위 방향, 전방 (+Z)
        public Vector3 normalAxis;   // 양력 양(+) 방향
        public float area;           // m^2
        public float incidenceDeg;   // 취부각 (기본 0)
        /// <summary>
        /// 이 표면이 전기체 영양력 항력계수 CD0 를 얼마만큼 짊어지는가 (0~1).
        /// CD0 는 '전기체' 값(날개 기준면적 S 기준, 동체·날개·미익·나셀·간섭 전부 포함)이므로
        /// 한 기체 안에서 (share_i x area_i) 의 합이 정확히 S 가 되도록 배분해야 한다.
        /// 날개 패널 = 1 (패널 면적 합 = S), 미익 = 0 (미익은 유도항력만 낸다). [10-a] 항력 장부 정리.
        /// </summary>
        public float parasiticShare = 1f;
        /// <summary>
        /// 이 표면 자체의 기하 종횡비 (스팬^2 / 면적). 유도항력 CL^2/(pi AR e) 의 AR 로 무엇을 쓸지는
        /// DitchingAircraft.AspectRatioFor() 가 정한다. 정상 동작은 명세대로 날개 AR 을 모든 표면에 쓰며,
        /// 이 값은 '미익 자기 AR' what-if 감도 분석(해석 전용 스위치 tailOwnAspectRatio)에만 쓰인다.
        /// </summary>
        public float ownAspectRatio = 0f;
        public ControlChannel channel;
        public float controlGain = 1f;
        public Section section;

        // 마지막 스텝 진단값
        public float lastAlphaDeg;
        public float lastCl;
        public float lastCd;
        public float lastQ;
        public Vector3 lastForceBody;

        public Vector3 SpanAxis => Vector3.Cross(normalAxis, chordAxis).normalized;

        /// <summary>
        /// 바디 프레임 국소 속도로부터 바디 프레임 힘을 계산한다.
        /// deflectionRad 는 이 표면의 받음각에 직접 더해지는 조종면 각도.
        /// </summary>
        public Vector3 ComputeForceBody(Vector3 vBody, float rho, float deflectionRad,
                                        float cd0, float aspectRatio, float oswald)
        {
            Vector3 s = SpanAxis;
            Vector3 v2d = vBody - Vector3.Dot(vBody, s) * s;   // 스팬 방향 성분 제거
            float speed2 = v2d.sqrMagnitude;
            if (speed2 < 1e-6f)
            {
                lastAlphaDeg = 0f; lastCl = 0f; lastCd = 0f; lastQ = 0f;
                lastForceBody = Vector3.zero;
                return Vector3.zero;
            }

            float alphaGeom = Mathf.Atan2(-Vector3.Dot(v2d, normalAxis), Vector3.Dot(v2d, chordAxis));
            float alpha = alphaGeom + incidenceDeg * Mathf.Deg2Rad + deflectionRad;

            float cl = AirfoilModel.Cl(alpha);
            float cd = AirfoilModel.Cd(cl, cd0, aspectRatio, oswald);
            float q = 0.5f * rho * speed2;

            Vector3 dragDir = -v2d.normalized;
            Vector3 liftDir = Vector3.Cross(v2d, s).normalized;

            Vector3 f = liftDir * (q * area * cl) + dragDir * (q * area * cd);

            lastAlphaDeg = alpha * Mathf.Rad2Deg;
            lastCl = cl; lastCd = cd; lastQ = q;
            lastForceBody = f;
            return f;
        }
    }

    /// <summary>
    /// 수면 아래 침수 판정용 샘플 포인트. 모든 벡터는 기체 로컬(바디) 프레임.
    /// </summary>
    [System.Serializable]
    public class WaterSamplePoint
    {
        public string name;
        public Vector3 localPos;
        public Vector3 localNormal;   // 바깥 방향(대개 아래)
        public float volume;          // 담당 배수 체적 [m^3]
        public float area;            // 담당 면적 A_i [m^2]
        public float height;          // 완전 침수까지의 수직 높이 [m]
        public Section section;

        // 진단
        public float lastSubmergedRatio;
        public Vector3 lastPointVelocity;
        public Vector3 lastWorldPos;
        public Vector3 lastBuoyancy;
        public Vector3 lastDrag;
        public Vector3 lastSlam;
    }
}
