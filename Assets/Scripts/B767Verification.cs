using System.Text;
using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// B767 spec 의 무동력 활공비 측정과, 김리 실측(약 12)과의 차이에 대한 항목별 정량 추정.
    ///
    /// 측정은 A320 검증 2 / 2-A 와 같은 경로다 (정적 극선 -> 평형 진입 -> PhysX 무동력 활공, 에너지 고도 기준).
    /// 추정은 계산만 한다. CD0 나 다른 계수를 조정하지 않는다 — 풍차 항력 등의 모델링은 이 범위 밖이다.
    /// </summary>
    public static class B767Verification
    {
        public struct GlideResult
        {
            public float wingOnlyLD, wingOnlyClOpt, wingOnlyAlphaDeg;
            public float bestLD, bestAlphaDeg, bestTrimDeg, clEff, bestSpeedSeaLevel;
            public float measured;                 // PhysX 실측 (에너지 고도 기준)
            public float eqSpeed, eqGammaDeg;      // 평형 진입 조건
            public float[] groupLift, groupDrag;   // 날개 / 수평미익 / 수직미익
            public float ldAt220kt, alphaAt220kt, sinkAt220ktMps;
        }

        // 김리 실측 관련 상수 (추정에 쓰는 입력값. 전부 근사값, 검증 필요)
        public const float GimliMeasuredGlideRatio = 12f;   // 10 NM 에 5,000 ft 손실 (Board / Wikipedia) = 12.2
        public const float GimliGlideIasMps = 113.2f;       // 220 kt (Board)
        public const float FanDiameterM = 2.37f;            // JT9D-7R4 팬 지름 약 93.4 in. 근사값, 검증 필요
        public static readonly float[] WindmillCd = { 0.10f, 0.20f, 0.30f };   // 흡입구 면적 기준 풍차 항력계수 하/중/상. 근사값
        public const float RatFrontalAreaM2 = 0.25f;        // RAT 프로펠러·허브·스트럿 정면 투영. 근사값, 검증 필요
        public const float RatProfileCd = 1.0f;             // 회전 프로펠러 원판 + 허브 근사. 근사값
        public const float RatHydraulicPowerW = 7000f;      // 767 RAT 유압 출력 규모. 근사값, 검증 필요
        public const float RatEfficiency = 0.5f;            // 터빈 -> 유압 변환 효율. 근사값

        public static string VerifyGlideRatio(out GlideResult r)
        {
            r = new GlideResult { groupLift = new float[3], groupDrag = new float[3] };
            var sb = new StringBuilder();
            var spec = B767Spec.Create();
            sb.AppendLine("=== [7] B767 무동력 활공비 측정 ===");
            sb.AppendLine($"기체 : {spec.displayName}  질량 {spec.massKg:F0} kg, 날개 {spec.wingAreaTotal:F1} m^2, " +
                          $"AR {spec.aspectRatio:F2}, e {spec.oswald:F2}, CD0 {spec.cd0:F3}");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);

                // ---- 1) 정적 극선 ----
                var probe = DitchSimHarness.Create(new Vector3(0, Verification.StartAltitude, 0), Quaternion.identity,
                                                   Vector3.zero, spec);
                sb.AppendLine($"박스 조합 자동 계산 : 무게중심(local) {probe.Rb.centerOfMass}, 관성텐서 {probe.Rb.inertiaTensor}");
                sb.AppendLine($"공력 표면 {probe.Surfaces.Count} (날개 {spec.panelsPerWing * 2} + 수평미익 2 + 수직미익 1), " +
                              $"수면 샘플 {probe.WaterPoints.Count} (동체 {spec.fuselageSamplePoints} + 날개 {spec.wingSampleX.Length * 2} + 나셀 2)");
                {
                    float vol = 0f, area = 0f, sref = 0f, stail = 0f;
                    foreach (var p in probe.WaterPoints) { vol += p.volume; area += p.area; }
                    foreach (var s in probe.Surfaces) { if (s.name.StartsWith("Wing")) sref += s.area; else stail += s.area; }
                    sb.AppendLine($"날개 기준면적 {sref:F1} m^2, 미익 면적 합 {stail:F1} m^2 ({stail / sref * 100f:F1} % of S), " +
                                  $"배수체적 합 {vol:F1} m^3, A_i 합 {area:F1} m^2");
                    int ail = 0; foreach (var s in probe.Surfaces) if (s.channel == ControlChannel.AileronLeft || s.channel == ControlChannel.AileronRight) ail++;
                    sb.AppendLine($"에일러론 결선 패널 {ail} 개 (좌우 합)");
                }

                probe.EnsureGlidePolar();
                AeroAnalysis.WingOnlyPolar(probe, out r.wingOnlyClOpt, out r.wingOnlyAlphaDeg, out r.wingOnlyLD);
                r.bestLD = probe.BestGlideLD;
                r.bestAlphaDeg = probe.BestGlideAlphaDeg;
                r.bestTrimDeg = probe.BestGlideTrimDeg;
                r.clEff = probe.BestGlideClEff;
                {
                    float rho = Atmosphere.Density(0f);
                    float g = -Mathf.Atan2(1f, r.bestLD);
                    r.bestSpeedSeaLevel = Mathf.Sqrt(2f * probe.Rb.mass * 9.81f * Mathf.Cos(g) /
                                                     (rho * probe.wingAreaTotal * r.clEff));
                }
                float k = 1f / (Mathf.PI * probe.aspectRatio * probe.oswald);
                sb.AppendLine();
                sb.AppendLine($"교과서 극선 (전기체 CD0 1회 계상, 트림·미익 제외) : k = 1/(pi AR e) = {k:F5},  CL_opt = sqrt(CD0/k) = {r.wingOnlyClOpt:F4} " +
                              $"(alpha {r.wingOnlyAlphaDeg:F2} deg),  L/D_max = 1/(2 sqrt(CD0 k)) = {r.wingOnlyLD:F2}");
                sb.AppendLine($"전기체 최적 (정적 극선, 트림·미익 유도항력 포함) : alpha {r.bestAlphaDeg:F2} deg, 트림 {r.bestTrimDeg:F2} deg, " +
                              $"L/D {r.bestLD:F2}, CL_eff {r.clEff:F4}  (장부 : {(probe.legacyPerSurfaceCd0 ? "이전 - 미익에 CD0 이중 계상" : "이후 - 전기체 CD0 1회 계상")})");
                sb.Append(AeroAnalysis.PolarVariantsTable(probe));
                sb.AppendLine("  고도별 최적 활공속도 (질량 88 t) :");
                foreach (float h in new[] { 0f, 900f, 3000f, 6000f, 10668f })
                {
                    float rho = Atmosphere.Density(h);
                    float g = -Mathf.Atan2(1f, r.bestLD);
                    float vOpt = Mathf.Sqrt(2f * probe.Rb.mass * 9.81f * Mathf.Cos(g) / (rho * probe.wingAreaTotal * r.clEff));
                    sb.AppendLine($"    {h,6:F0} m : {vOpt,7:F1} m/s ({vOpt * 1.94384f:F0} kt TAS, " +
                                  $"{vOpt * Mathf.Sqrt(rho / 1.225f) * 1.94384f:F0} kt IAS),  도달반경 {r.bestLD * h / 1000f:F1} km");
                }

                // ---- 2) 그룹별 분해 ----
                AeroAnalysis.GroupBreakdown(probe, r.bestAlphaDeg, 100f, 0f, r.bestTrimDeg, r.groupLift, r.groupDrag);
                string[] gname = { "날개", "수평미익", "수직미익" };
                sb.AppendLine("  전기체 최적점에서의 표면 그룹별 분해 (100 m/s, 해면) :");
                sb.AppendLine($"    {"그룹",-10} {"양력[N]",14} {"항력[N]",14} {"L/D",8}");
                float lt = 0f, dt = 0f;
                for (int i = 0; i < 3; i++)
                {
                    lt += r.groupLift[i]; dt += r.groupDrag[i];
                    sb.AppendLine(string.Format("    {0,-10} {1,14:E3} {2,14:E3} {3,8:F2}",
                        gname[i], r.groupLift[i], r.groupDrag[i], r.groupDrag[i] > 1f ? r.groupLift[i] / r.groupDrag[i] : 0f));
                }
                sb.AppendLine(string.Format("    {0,-10} {1,14:E3} {2,14:E3} {3,8:F2}", "합계", lt, dt, lt / dt));
                sb.AppendLine($"    날개만 떼어 본 L/D = {(r.groupDrag[0] > 1f ? r.groupLift[0] / r.groupDrag[0] : 0f):F2}   " +
                              $"(미익 항력 {r.groupDrag[1] + r.groupDrag[2]:E3} N = 전체의 {(r.groupDrag[1] + r.groupDrag[2]) / dt * 100f:F1} %)");

                // ---- 3) 모델 그대로 220 kt IAS 로 날 때의 L/D (정적) ----
                SolveLevelAtSpeed(probe, GimliGlideIasMps, out r.alphaAt220kt, out r.ldAt220kt);
                r.sinkAt220ktMps = GimliGlideIasMps / Mathf.Sqrt(1f + r.ldAt220kt * r.ldAt220kt);
                sb.AppendLine($"  모델 그대로 220 kt IAS(해면 {GimliGlideIasMps:F1} m/s) 로 양력 = 중량인 받음각 {r.alphaAt220kt:F2} deg 에서 " +
                              $"L/D {r.ldAt220kt:F2}  (강하율 {r.sinkAt220ktMps:F1} m/s = {r.sinkAt220ktMps * 196.85f:F0} fpm, IAS 기준)");
                DitchSimHarness.Destroy(probe);

                // ---- 4) PhysX 실측 : 평형 진입 후 무동력 활공 ----
                var ac = DitchSimHarness.CreateEquilibriumGlider(Verification.StartAltitude, spec,
                    out float a2, out float t2, out float ld2, out r.eqSpeed, out r.eqGammaDeg);
                sb.AppendLine($"  실측 진입 : 속도 {r.eqSpeed:F1} m/s, 비행경로각 {r.eqGammaDeg:F2} deg, 피치 {a2 + r.eqGammaDeg:F2} deg, " +
                              $"트림 {t2:F2} deg, 정적 L/D {ld2:F2}");
                r.measured = Verification.MeasureGlide(ac, 10f, 200f, sb, "최적 활공속도 무동력 활공 (PhysX)");
                DitchSimHarness.Destroy(ac);

                sb.AppendLine($"  >>> 실측 활공비 = {r.measured:F2} : 1  (에너지 고도 기준)");
                sb.AppendLine($"  >>> 교과서 극선 {r.wingOnlyLD:F2} -> 전기체 정적 {r.bestLD:F2} -> PhysX 실측 {r.measured:F2}");
                sb.AppendLine();

                // ---- 5) 김리 실측 12 와의 차이 : 항목별 정량 추정 ----
                sb.Append(EstimateGimliDragItems(spec, r));
            }
            return sb.ToString();
        }

        /// <summary>
        /// 주어진 해면 속도에서 양력 = 중량이 되는 받음각(트림 포함)을 이분법으로 찾고 그 점의 L/D 를 돌려준다.
        /// 최적 활공속도가 아닌 속도로 날 때의 L/D 를 모델에서 직접 읽기 위한 것.
        /// </summary>
        static void SolveLevelAtSpeed(DitchingAircraft ac, float speed, out float alphaDeg, out float ld)
        {
            float w = ac.Rb.mass * 9.81f;
            float lo = 0.5f, hi = 14f;
            float Lift(float a)
            {
                float t = AeroAnalysis.SolveTrimElevator(ac, a, speed, 0f);
                AeroAnalysis.LiftDragAtAlpha(ac, a, speed, 0f, t, out float l, out _, out _);
                return l;
            }
            if (Lift(hi) < w) { alphaDeg = hi; }   // 이 속도로는 양력이 모자란다 (실속 영역) — 상한 사용
            else
            {
                for (int i = 0; i < 40; i++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (Lift(mid) < w) lo = mid; else hi = mid;
                }
                alphaDeg = 0.5f * (lo + hi);
            }
            float trim = AeroAnalysis.SolveTrimElevator(ac, alphaDeg, speed, 0f);
            AeroAnalysis.LiftDragAtAlpha(ac, alphaDeg, speed, 0f, trim, out _, out _, out ld);
        }

        /// <summary>
        /// 김리 실측 약 12 와 모델 값의 차이를 항목별로 계산으로 추정한다. 계수 조정 없음.
        ///
        /// 포물선 극선 CD = CDp + k CL^2 에서
        ///   L/D_max = 1 / (2 sqrt(CDp k)),  CL_opt = sqrt(CDp / k),  V_best ∝ CL_opt^(-1/2)
        ///   속도 V 에서의 L/D = L/D_max x 2 / (r^2 + r^-2),  r = V / V_best      (동일 극선, 수평 근사)
        /// CDp 는 전기체 유효 유해항력계수 (미익 포함) 로, 정적 극선의 전기체 L/D 에서 역산한다.
        /// 항력 증분은 전부 날개 기준면적 S 로 무차원화한 ΔCD 로 더한다.
        /// </summary>
        public static string EstimateGimliDragItems(AircraftSpec spec, GlideResult r)
        {
            var sb = new StringBuilder();
            float S = spec.wingAreaTotal;
            float k = 1f / (Mathf.PI * spec.aspectRatio * spec.oswald);
            float W = spec.massKg * 9.81f;
            float q220 = 0.5f * 1.225f * GimliGlideIasMps * GimliGlideIasMps;   // IAS 기준이라 고도 무관

            // 전기체 유효 CDp : L/D_max = 1/(2 sqrt(CDp k))  ->  CDp = 1 / (4 k (L/D)^2)
            float cdpWing = spec.cd0;
            float cdpAll = 1f / (4f * k * r.bestLD * r.bestLD);
            float clOptAll = Mathf.Sqrt(cdpAll / k);
            float vBestAll = Mathf.Sqrt(2f * W / (1.225f * S * clOptAll));   // 해면 = IAS

            sb.AppendLine("=== [7] 김리 실측 활공비 약 12 와의 차이 — 항목별 정량 추정 (계수 조정 없음) ===");
            sb.AppendLine($"  포물선 극선 근사 : CD = CDp + k CL^2,  k = {k:F5}");
            sb.AppendLine($"  교과서 극선 CDp = CD0 = {cdpWing:F4}  ->  L/D_max {r.wingOnlyLD:F2},  CL_opt {r.wingOnlyClOpt:F3}");
            sb.AppendLine($"  전기체 유효 CDp = 1/(4 k L/D^2) = {cdpAll:F4}  (트림·미익 항력 포함, 정적 극선 L/D {r.bestLD:F2} 에서 역산)");
            sb.AppendLine($"    -> CL_opt {clOptAll:F3},  V_best(해면, 88 t) = {vBestAll:F1} m/s = {vBestAll * 1.94384f:F0} kt IAS  " +
                          $"(모델 직접값 {r.bestSpeedSeaLevel:F1} m/s)");
            sb.AppendLine($"  김리 활공 220 kt IAS = {GimliGlideIasMps:F1} m/s,  q = {q220:F0} Pa,  CL = W/(qS) = {W / (q220 * S):F3}");
            sb.AppendLine();

            // (a) 풍차 회전 엔진 2 개
            float aInlet = Mathf.PI * FanDiameterM * FanDiameterM * 0.25f;
            sb.AppendLine($"  (a) 풍차 회전 엔진 2 개 : ΔCD = 2 x C_wm x A_inlet / S,  A_inlet = pi (2.37/2)^2 = {aInlet:F2} m^2");
            sb.AppendLine("      C_wm (흡입구 면적 기준 풍차 항력계수) 는 1 세대 고바이패스 터보팬에 대해 대략 0.1~0.3 범위로 알려져 있다 (근사, 검증 필요).");
            var dcdWm = new float[WindmillCd.Length];
            for (int i = 0; i < WindmillCd.Length; i++)
            {
                dcdWm[i] = 2f * WindmillCd[i] * aInlet / S;
                sb.AppendLine($"      C_wm {WindmillCd[i]:F2} : ΔCD = {dcdWm[i]:F5}  (220 kt 에서 항력 {dcdWm[i] * q220 * S / 1000f:F1} kN)");
            }

            // (b) RAT
            float dRatProfile = q220 * RatFrontalAreaM2 * RatProfileCd;
            float dRatPower = RatHydraulicPowerW / (RatEfficiency * GimliGlideIasMps);
            float dcdRat = (dRatProfile + dRatPower) / (q220 * S);
            sb.AppendLine($"  (b) RAT 전개 : 형상 항력 q x {RatFrontalAreaM2:F2} m^2 x {RatProfileCd:F1} = {dRatProfile:F0} N  " +
                          $"+ 동력 추출 P/(eta V) = {RatHydraulicPowerW:F0}/({RatEfficiency:F1} x {GimliGlideIasMps:F1}) = {dRatPower:F0} N");
            sb.AppendLine($"      ΔCD = {dcdRat:F5}  (합 {(dRatProfile + dRatPower) / 1000f:F2} kN)");

            // (c) 220 kt 비행 (최적 활공속도가 아님)
            sb.AppendLine($"  (c) 최적 활공속도가 아닌 220 kt 비행 : L/D = L/D_max x 2/(r^2 + r^-2),  r = 220 kt / V_best(IAS)");
            sb.AppendLine("      항력을 더하면 CL_opt 가 커져 V_best 가 낮아지므로 r 은 항목을 더할수록 커진다 (아래 표에서 함께 계산).");

            // (d) 플랩·슬랫 없는 형상
            sb.AppendLine("  (d) 플랩·슬랫 없는 형상 : ΔCD = 0. 클린 형상이 곧 최대 L/D 형상이다. 플랩·슬랫을 내리면 L/D 는 오히려 낮아지므로");
            sb.AppendLine("      이 항은 활공비를 깎는 원인이 아니다 (착륙 속도가 높아지는 데만 기여한다). 위 15.9 도 이미 클린 형상 값이다.");
            sb.AppendLine();

            // ---- 누적 표 ----
            // 두 출발점을 나란히 둔다 : A = 모델 전기체(미익 포함, Dubins 가 쓰는 극선), B = 날개 단독 15.9 (사용자가 인용한 출발점).
            // 각 행은 그 행까지의 항목을 전부 더한 극선에서 L/D_max, V_best(IAS), r = 220 kt / V_best, 220 kt 에서의 L/D 다.
            (float ldMax, float vBestKt, float rr, float ld220) At(float cdp)
            {
                float ldMax = 1f / (2f * Mathf.Sqrt(cdp * k));
                float clOpt = Mathf.Sqrt(cdp / k);
                float vBest = Mathf.Sqrt(2f * W / (1.225f * S * clOpt));
                float rr = GimliGlideIasMps / vBest;
                return (ldMax, vBest * 1.94384f, rr, ldMax * 2f / (rr * rr + 1f / (rr * rr)));
            }
            void Table(string title, string baseLabel, float cdpBase)
            {
                sb.AppendLine($"  [{title}]  (김리 실측 {GimliMeasuredGlideRatio:F1})");
                sb.AppendLine(string.Format("  {0,-46} {1,9} {2,8} {3,10} {4,7} {5,10}",
                    "단계", "CDp", "L/D_max", "V_best[kt]", "r", "L/D@220kt"));
                sb.AppendLine("  " + new string('-', 96));
                void Row(string label, float cdp)
                {
                    var a = At(cdp);
                    sb.AppendLine(string.Format("  {0,-46} {1,9:F4} {2,8:F2} {3,10:F0} {4,7:F2} {5,10:F2}",
                        label, cdp, a.ldMax, a.vBestKt, a.rr, a.ld220));
                }
                Row("0. " + baseLabel, cdpBase);
                Row("1. + RAT (b)", cdpBase + dcdRat);
                for (int i = 0; i < WindmillCd.Length; i++)
                    Row($"2. + 풍차 엔진 2 개 (a) C_wm {WindmillCd[i]:F2}", cdpBase + dcdRat + dcdWm[i]);
                sb.AppendLine("      (c) 220 kt 과속은 마지막 열(L/D@220kt)에 이미 반영. (d) 플랩·슬랫은 0.");
                sb.AppendLine();
            }
            Table("누적 표 A — 출발점 : 모델 전기체 극선 (트림·미익 항력 포함)", $"모델 전기체 (정적 극선 L/D {r.bestLD:F2})", cdpAll);
            Table("누적 표 B — 출발점 : 교과서 극선 (전기체 CD0 1회, 사용자 인용 15.9)", "교과서 극선 (CD0 = 0.02)", cdpWing);
            sb.AppendLine("  주 : 표는 포물선 극선 근사다. 모델 전기체를 직접 220 kt 로 풀면 L/D " + $"{r.ldAt220kt:F2}" +
                          $" 인데 표 A 의 0 행은 {At(cdpAll).ld220:F2} 다 — 모델의 미익 양력·트림 항력이 포물선에서 벗어나는 몫이다.");
            sb.AppendLine();

            // ---- 판정 : 전부 위 수치에서 분기한다. 결론을 무조건 출력하지 않는다. ----
            float target = GimliMeasuredGlideRatio;
            const float band = 0.5f;   // '12 에 도달' 판정 폭 : 11.5 ~ 12.5 (실측 12.2 의 반올림 폭)
            string Hit(float v) => Mathf.Abs(v - target) <= band ? "12 대에 안착" : v < target - band ? "12 를 지나쳐 내려감" : "12 에 미달";
            var aLow = At(cdpAll + dcdRat + dcdWm[0]); var aMid = At(cdpAll + dcdRat + dcdWm[1]); var aHigh = At(cdpAll + dcdRat + dcdWm[2]);
            var bLow = At(cdpWing + dcdRat + dcdWm[0]); var bMid = At(cdpWing + dcdRat + dcdWm[1]); var bHigh = At(cdpWing + dcdRat + dcdWm[2]);
            sb.AppendLine("  [해석 — 수치에서 분기]");
            sb.AppendLine($"    교과서 극선 {r.wingOnlyLD:F2} -> 트림·미익 항력 포함 모델 전기체 {r.bestLD:F2} (차이 {r.wingOnlyLD - r.bestLD:F2}). 이 전기체 값이 [9] Dubins 가 쓰는 L/D 다.");
            sb.AppendLine($"    출발점 A (모델 전기체) : 220 kt 과속만으로 L/D {r.ldAt220kt:F2} (모델 직접값) -> {Hit(r.ldAt220kt)}. " +
                          $"풍차 하/중/상 + RAT + 220 kt : {aLow.ld220:F2} ({Hit(aLow.ld220)}) / {aMid.ld220:F2} ({Hit(aMid.ld220)}) / {aHigh.ld220:F2} ({Hit(aHigh.ld220)}).");
            sb.AppendLine($"    출발점 B (교과서 극선 15.9) : 220 kt 과속만으로 {At(cdpWing).ld220:F2} -> {Hit(At(cdpWing).ld220)}. " +
                          $"풍차 하/중/상 + RAT + 220 kt : {bLow.ld220:F2} ({Hit(bLow.ld220)}) / {bMid.ld220:F2} ({Hit(bMid.ld220)}) / {bHigh.ld220:F2} ({Hit(bHigh.ld220)}).");
            if (r.ldAt220kt < target - band)
            {
                sb.AppendLine($"    => 출발점 A 에서는 (a)(b) 를 더하기 전에 (c) 하나로 이미 12 를 지나친다. 원인은 모델의 V_best 가 낮다는 데 있다 : " +
                              $"모델 V_best {r.bestSpeedSeaLevel * 1.94384f:F0} kt IAS @ 88 t 이므로 220 kt 는 r = {GimliGlideIasMps / r.bestSpeedSeaLevel:F2} 배 과속이다.");
                sb.AppendLine($"       (모델 전기체 극선의 CL_opt {clOptAll:F3} 가 교과서 극선의 {r.wingOnlyClOpt:F3} 보다 큰 만큼 V_best 가 낮고 220 kt 과속 벌점이 커진다.)");
                sb.AppendLine("       즉 '15.9 -> 12' 를 (a)~(d) 의 합으로 설명하는 것은 모델 전기체 극선 위에서는 성립하지 않는다 — 합이 12 를 지나쳐 내려간다.");
            }
            bool aHit = Mathf.Abs(aLow.ld220 - target) <= band || Mathf.Abs(aMid.ld220 - target) <= band || Mathf.Abs(aHigh.ld220 - target) <= band;
            bool bHit = Mathf.Abs(bLow.ld220 - target) <= band || Mathf.Abs(bMid.ld220 - target) <= band || Mathf.Abs(bHigh.ld220 - target) <= band;
            if (aHit)
            {
                string which = Mathf.Abs(aLow.ld220 - target) <= band ? $"하한 C_wm {WindmillCd[0]:F2}"
                             : Mathf.Abs(aMid.ld220 - target) <= band ? $"중간 C_wm {WindmillCd[1]:F2}" : $"상한 C_wm {WindmillCd[2]:F2}";
                sb.AppendLine($"    => 출발점 A (모델 전기체, [9] 가 쓰는 극선) 에서 풍차 항력계수 {which} + RAT + 220 kt 로 (a)+(b)+(c) 의 합이 12 대에 안착한다. (d) 는 기여하지 않는다.");
            }
            else
                sb.AppendLine("    => 출발점 A (모델 전기체) 에서는 (a)+(b)+(c) 의 합이 위 C_wm 범위 어디서도 12 대에 안착하지 않는다.");
            if (bHit)
                sb.AppendLine("    => 출발점 B (교과서 극선 15.9) 에서도 풍차 항력계수를 위 범위 안에서 잡으면 합이 12 대에 안착한다. " +
                              "단, 이 출발점은 트림·미익 유도항력을 무시한 것이라 실기 극선의 대용일 뿐이다.");
            else
                sb.AppendLine("    => 출발점 B 에서는 (a)+(b)+(c) 의 합이 12 대에 안착하지 않는다.");
            if (!aHit && !bHit) sb.AppendLine("    => 이 항들로는 설명이 안 된다. 그대로 보고한다.");
            sb.AppendLine("    실기의 클린 극선(CD0 약 0.017~0.018 로 추정, 검증 필요) 위에서 다시 계산해야 각 항의 실제 몫이 정해진다. 여기서는 모델 극선 위의 추정만 보고한다.");
            return sb.ToString();
        }
    }
}
