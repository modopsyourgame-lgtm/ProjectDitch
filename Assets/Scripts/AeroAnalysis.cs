using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 기체의 공기력만 가지고 하는 정적 해석. 판정표가 아니라 힘/모멘트 방정식의 근을 푼다.
    ///
    /// 왜 필요한가:
    ///   CL = 2*PI*alpha 이고 취부각/캠버가 없으면 모든 표면이 alpha=0 에서 양력 0 이다.
    ///   따라서 조종면 중립에서 유일한 평형점은 alpha=0 (= 무양력 다이브) 이다.
    ///   실제 조종사가 스틱을 당겨 유지하는 것과 동일하게, 엘리베이터를 어떤 각도로
    ///   '유지' 해야 원하는 alpha 에서 피칭 모멘트가 0 이 되는지를 여기서 계산한다.
    /// </summary>
    public static class AeroAnalysis
    {
        /// <summary>받음각 alpha 에서의 바디 프레임 합력/합모멘트(무게중심 기준).</summary>
        public static void ForcesAtAlpha(DitchingAircraft ac, float alphaRad, float speed,
                                         float altitude, float elevatorTrimDeg,
                                         out Vector3 forceBody, out Vector3 momentBody)
        {
            ac.EnsureBuilt();
            float rho = Atmosphere.Density(altitude);
            Vector3 com = ac.Rb.centerOfMass;
            Vector3 v = speed * new Vector3(0f, -Mathf.Sin(alphaRad), Mathf.Cos(alphaRad));

            forceBody = Vector3.zero;
            momentBody = Vector3.zero;

            for (int i = 0; i < ac.Surfaces.Count; i++)
            {
                var s = ac.Surfaces[i];
                float defl = s.channel == ControlChannel.Elevator
                    ? -elevatorTrimDeg * ac.tauElevator * Mathf.Deg2Rad * s.controlGain
                    : 0f;
                Vector3 f = s.ComputeForceBody(v, rho, defl, ac.Cd0For(s), ac.AspectRatioFor(s), ac.oswald);
                forceBody += f;
                momentBody += Vector3.Cross(s.localPos - com, f);
            }
        }

        /// <summary>
        /// alpha 에서 피칭 모멘트를 0 으로 만드는 엘리베이터 트림 각도(deg). 이분법.
        ///
        /// 탐색 범위는 '유효 받음각 변화' 기준으로 정의한다(effectiveLimitDeg).
        /// 실제 편향각 범위는 tau 로 환산한 +-effectiveLimitDeg/tau 다.
        /// 이렇게 하지 않으면 tau 를 바꿀 때마다 탐색 범위가 나타내는 물리량이 달라져,
        /// 근이 없어 경계값으로 포화되는 구간(높은 alpha)에서 결과가 tau 에 끌려간다.
        /// </summary>
        public static float SolveTrimElevator(DitchingAircraft ac, float alphaDeg, float speed, float altitude,
                                              float effectiveLimitDeg = 40f, int iterations = 60)
        {
            ac.EnsureBuilt();
            float tau = Mathf.Max(0.01f, ac.tauElevator);
            float hi = effectiveLimitDeg / tau;
            float lo = -hi;
            float a = alphaDeg * Mathf.Deg2Rad;
            float mLo = MomentX(ac, a, speed, altitude, lo);
            float mHi = MomentX(ac, a, speed, altitude, hi);
            if (mLo * mHi > 0f)
            {
                Debug.LogWarning(string.Format(
                    "[Trim] alpha={0:F2}deg 에서 편향 [{1:F1},{2:F1}] deg (유효 +-{5:F0} deg) 구간에 " +
                    "부호 변화 없음 (M={3:E2}, {4:E2}). 경계값 사용.",
                    alphaDeg, lo, hi, mLo, mHi, effectiveLimitDeg));
                return Mathf.Abs(mLo) < Mathf.Abs(mHi) ? lo : hi;
            }
            for (int i = 0; i < iterations; i++)
            {
                float mid = 0.5f * (lo + hi);
                float mMid = MomentX(ac, a, speed, altitude, mid);
                if (mLo * mMid <= 0f) { hi = mid; mHi = mMid; }
                else { lo = mid; mLo = mMid; }
            }
            return 0.5f * (lo + hi);
        }

        static float MomentX(DitchingAircraft ac, float alphaRad, float speed, float altitude, float trimDeg)
        {
            ForcesAtAlpha(ac, alphaRad, speed, altitude, trimDeg, out _, out var m);
            return m.x;
        }

        /// <summary>
        /// 목표 받음각을 향해 엘리베이터 트림을 '선형 외삽' 한다 (실속 이탈 시험 조건용).
        ///
        /// 실속각 너머의 받음각은 정적 트림 해가 없다 (미익이 날개의 기수 상승 모멘트를 이기지 못함).
        /// 그래서 최적 활공점 (alpha_opt, trim_opt) 에서 피치 강성 dM/dalpha 와 엘리베이터 효과 dM/dtrim 을
        /// 유한차분으로 재고, M(alpha, trim) ~= Ma (alpha - alpha_opt) + Mt (trim - trim_opt) = 0 이 되는 트림을 돌려준다 :
        ///   trim_target = trim_opt - (Ma / Mt) (alpha_target - alpha_opt)
        /// 이 정의는 극선이 바뀌어도 '실속각 대비 같은 초과량' 을 겨냥하므로 극선과 무관한 시험 조건이 된다.
        /// (옛 시험 조건 '최적 트림 + 유효 5.5 deg' 는 옛 극선에서 alpha 약 16.1 deg 에 해당했다.)
        /// </summary>
        public static float TrimForAlphaLinear(DitchingAircraft ac, float alphaTargetDeg, float speed, float altitude,
                                               out float alphaOptDeg, out float trimOptDeg,
                                               out float dMdAlphaPerDeg, out float dMdTrimPerDeg)
        {
            alphaOptDeg = FindBestGlideAlpha(ac, speed, altitude, out trimOptDeg, out _);
            const float h = 0.5f;
            float a = alphaOptDeg * Mathf.Deg2Rad, dh = h * Mathf.Deg2Rad;
            dMdAlphaPerDeg = (MomentX(ac, a + dh, speed, altitude, trimOptDeg) - MomentX(ac, a - dh, speed, altitude, trimOptDeg)) / (2f * h);
            dMdTrimPerDeg = (MomentX(ac, a, speed, altitude, trimOptDeg + h) - MomentX(ac, a, speed, altitude, trimOptDeg - h)) / (2f * h);
            if (Mathf.Abs(dMdTrimPerDeg) < 1e-6f) return trimOptDeg;
            return trimOptDeg - (dMdAlphaPerDeg / dMdTrimPerDeg) * (alphaTargetDeg - alphaOptDeg);
        }

        /// <summary>alpha 에서 (양력, 항력, L/D). 트림 엘리베이터 항력까지 포함된 전기체 값.</summary>
        public static void LiftDragAtAlpha(DitchingAircraft ac, float alphaDeg, float speed, float altitude,
                                           float elevatorTrimDeg, out float lift, out float drag, out float ld)
        {
            float a = alphaDeg * Mathf.Deg2Rad;
            ForcesAtAlpha(ac, a, speed, altitude, elevatorTrimDeg, out var f, out _);
            Vector3 vHat = new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));
            Vector3 lHat = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
            drag = -Vector3.Dot(f, vHat);
            lift = Vector3.Dot(f, lHat);
            ld = drag > 1e-3f ? lift / drag : 0f;
        }

        /// <summary>
        /// 전기체 최적 활공 극곡선. alpha_opt / trim / L/D 는 속도·고도와 무관하므로 한 번만 풀면 된다.
        /// clEff 는 날개 기준면적으로 무차원화한 '전기체 유효 양력계수' 로, 여기서 속도를 역산한다.
        ///   V_opt = sqrt( 2 m g cos(gamma) / (rho * S * clEff) )
        /// </summary>
        public static void BestGlidePolar(DitchingAircraft ac, out float alphaDeg, out float trimDeg,
                                          out float ld, out float clEff)
        {
            const float vRef = 100f, hRef = 0f;
            alphaDeg = FindBestGlideAlpha(ac, vRef, hRef, out trimDeg, out ld);
            LiftDragAtAlpha(ac, alphaDeg, vRef, hRef, trimDeg, out float lift, out _, out _);
            float q = 0.5f * Atmosphere.Density(hRef) * vRef * vRef;
            clEff = lift / (q * ac.wingAreaTotal);
        }

        /// <summary>
        /// 교과서 극선 값. L/D_max = 1/(2*sqrt(CD0*k)), CL_opt = sqrt(CD0/k), k = 1/(pi*AR*e).
        /// CD0 는 전기체 영양력 항력계수(날개 기준면적)이므로 이것은 '날개만' 의 값이 아니라
        /// 트림 항력과 미익 유도항력을 뺀 전기체 극선이다. 전기체 정적 값과의 차이가 곧 그 둘의 크기다.
        /// (이름은 배관 호환을 위해 그대로 둔다.)
        /// </summary>
        public static void WingOnlyPolar(DitchingAircraft ac, out float clOpt, out float alphaDeg, out float ldMax)
        {
            float k = 1f / (Mathf.PI * ac.aspectRatio * ac.oswald);
            clOpt = Mathf.Sqrt(ac.cd0 / k);
            alphaDeg = clOpt / (2f * Mathf.PI) * Mathf.Rad2Deg;
            ldMax = 1f / (2f * Mathf.Sqrt(ac.cd0 * k));
        }

        /// <summary>
        /// 정적 극선의 세 변형을 한 표로 : 이후(장부 정리) / 이전(미익 CD0 이중 계상, 회귀 스위치) / what-if(미익 자기 AR).
        /// 스위치를 잠시 바꾸고 원래대로 되돌린다. 해석 전용 — 게임 경로·황금값과 무관.
        /// </summary>
        public static string PolarVariantsTable(DitchingAircraft ac)
        {
            var sb = new System.Text.StringBuilder();
            bool prevLegacy = ac.legacyPerSurfaceCd0, prevOwn = ac.tailOwnAspectRatio;
            sb.AppendLine("  정적 극선 변형 비교 (100 m/s, 해면) :");
            sb.AppendLine(string.Format("    {0,-40} {1,8} {2,8} {3,8} {4,8} {5,12}",
                "변형", "alpha", "트림", "L/D", "CL_eff", "V_best해면"));
            void Row(string label, bool legacy, bool own)
            {
                ac.legacyPerSurfaceCd0 = legacy; ac.tailOwnAspectRatio = own;
                ac.InvalidateGlidePolar();
                BestGlidePolar(ac, out float a, out float t, out float ld, out float cl);
                float g = -Mathf.Atan2(1f, ld);
                float v = Mathf.Sqrt(2f * ac.Rb.mass * 9.81f * Mathf.Cos(g) / (1.225f * ac.wingAreaTotal * cl));
                sb.AppendLine(string.Format("    {0,-40} {1,8:F2} {2,8:F2} {3,8:F2} {4,8:F4} {5,7:F1} m/s ({6:F0} kt)",
                    label, a, t, ld, cl, v, v * 1.94384f));
            }
            try
            {
                Row("이전 : 미익에 CD0 이중 계상, 미익 유도항력 날개 AR", true, false);
                Row("장부 정리 후 : CD0 1회, 미익 유도항력 날개 AR", false, false);
                Row("BL-004 : CD0 1회, 미익 자기 기하 AR", false, true);
                Row($"출고 (DefaultTailOwnAspectRatio = {DitchingAircraft.DefaultTailOwnAspectRatio})", false, DitchingAircraft.DefaultTailOwnAspectRatio);
            }
            finally
            {
                // 예외가 나도 스위치와 극선 캐시를 원래대로 되돌린다 (황금값 측정 안에서 불리므로).
                ac.legacyPerSurfaceCd0 = prevLegacy; ac.tailOwnAspectRatio = prevOwn;
                ac.InvalidateGlidePolar();
                ac.EnsureGlidePolar();
            }
            string tails = "";
            foreach (var sf in ac.Surfaces) if (!sf.name.StartsWith("Wing")) tails += $"{sf.name} AR {sf.ownAspectRatio:F2}  ";
            sb.AppendLine("    (미익 자기 기하 AR : " + tails + "— 명세 박스 스팬^2/면적, 동체 끝판 효과 없음.)");
            return sb.ToString();
        }

        /// <summary>표면 그룹별(날개 / 수평미익 / 수직미익) 양력·항력 분해. 원인 규명용.</summary>
        public static void GroupBreakdown(DitchingAircraft ac, float alphaDeg, float speed, float altitude,
                                          float elevatorTrimDeg, float[] lift, float[] drag)
        {
            ac.EnsureBuilt();
            float a = alphaDeg * Mathf.Deg2Rad;
            float rho = Atmosphere.Density(altitude);
            Vector3 v = speed * new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));
            Vector3 vHat = new Vector3(0f, -Mathf.Sin(a), Mathf.Cos(a));
            Vector3 lHat = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));

            for (int i = 0; i < 3; i++) { lift[i] = 0f; drag[i] = 0f; }

            for (int i = 0; i < ac.Surfaces.Count; i++)
            {
                var s = ac.Surfaces[i];
                float defl = s.channel == ControlChannel.Elevator
                    ? -elevatorTrimDeg * ac.tauElevator * Mathf.Deg2Rad * s.controlGain : 0f;
                Vector3 f = s.ComputeForceBody(v, rho, defl, ac.Cd0For(s), ac.AspectRatioFor(s), ac.oswald);
                int g = s.name.StartsWith("Wing") ? 0 : s.name.StartsWith("HTail") ? 1 : 2;
                lift[g] += Vector3.Dot(f, lHat);
                drag[g] += -Vector3.Dot(f, vHat);
            }
        }

        /// <summary>
        /// 각 alpha 마다 그 alpha 를 유지하는 트림을 풀고 전기체 L/D 를 구해, 최대가 되는 alpha 를 찾는다.
        /// 반환: 최적 alpha(deg). out 으로 그 때의 트림 각도와 L/D.
        /// </summary>
        public static float FindBestGlideAlpha(DitchingAircraft ac, float speed, float altitude,
                                               out float trimDeg, out float bestLD,
                                               float alphaMin = 1f, float alphaMax = 14f, float step = 0.25f)
        {
            float bestAlpha = alphaMin; bestLD = -1f; trimDeg = 0f;
            for (float a = alphaMin; a <= alphaMax + 1e-4f; a += step)
            {
                float t = SolveTrimElevator(ac, a, speed, altitude);
                LiftDragAtAlpha(ac, a, speed, altitude, t, out _, out _, out float ld);
                if (ld > bestLD) { bestLD = ld; bestAlpha = a; trimDeg = t; }
            }
            return bestAlpha;
        }
    }
}
