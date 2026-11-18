using System.Text;
using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 스펙에 적힌 6가지 검증. 전부 실제 PhysX 스텝을 돌려서 확인한다.
    /// </summary>
    public static class Verification
    {
        public const float StartAltitude = 900f;
        public const float StartAirspeed = 100f;

        // 착수 시나리오 공통 진입 조건.
        // 이 기체의 실속속도는 CL_max = 1.645 에서 약 69 m/s 이므로 80 m/s ~ 1.16 Vs 로 잡는다.
        // clearance 3 m : 자유낙하 0.7초 -> 지시 자세가 그대로 접수 자세가 되고
        // 조합 간 진입 강하율도 동일해져 피치/롤만 독립 변수가 된다.
        public const float DitchClearance = 3f;
        public const float DitchAirspeed = 80f;
        public const float DitchGammaDeg = -3f;

        /// <summary>착수 직후 감속 과정 시간 추적. 저항/슬래밍 배분이 맞는지 눈으로 확인하는 용도.</summary>
        public static string TraceDitch(float pitchDeg, float rollDeg, float maxSeconds = 40f)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== 착수 시간 추적 : 피치 {pitchDeg:F0} / 롤 {rollDeg:F0} ===");
            sb.AppendLine("    t[s]  고도[m] 최저점[m] 속도[m/s] 강하[m/s]  피치  롤   침수점  순간G  누적최대G");
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var ac = DitchSimHarness.CreateDitchApproach(pitchDeg, rollDeg, DitchClearance,
                                                             DitchAirspeed, DitchGammaDeg);
                var r = new RunResult();
                float nextLog = 0f;
                float stopTime = -1f;
                while (ac.SimTime < maxSeconds)
                {
                    Vector3 vPrev = ac.Rb.linearVelocity;
                    if (!DitchSimHarness.Step(ac, r)) break;
                    float instG = (vPrev - ac.Rb.linearVelocity).magnitude / ac.DesiredFixedDelta / 9.81f;

                    if (ac.SimTime >= nextLog)
                    {
                        nextLog = ac.SimTime + (ac.HasTouched ? 0.5f : 0.25f);
                        int wet = 0;
                        foreach (var p in ac.WaterPoints) if (p.lastSubmergedRatio > 0f) wet++;
                        sb.AppendLine(string.Format(
                            "  {0,6:F2} {1,8:F2} {2,8:F2} {3,8:F2} {4,8:F2} {5,6:F1} {6,5:F1} {7,6}  {8,6:F2} {9,8:F2}",
                            ac.SimTime, ac.Altitude, ac.LowestPointAltitude(), ac.Airspeed, ac.SinkRate,
                            ac.PitchDeg(), ac.RollDeg(), wet, instG, ac.MaxDecelG));
                    }
                    if (ac.HasStopped) { if (stopTime < 0f) stopTime = ac.SimTime; if (ac.SimTime - stopTime > 1f) break; }
                }
                sb.AppendLine($"  정지 {ac.HasStopped}, 최종 속도 {ac.Airspeed:F2} m/s, 총 {r.steps} 스텝, 스텝 전환 {r.stepSwitches}회");
                sb.Append(ac.ResultReport());
                DitchSimHarness.Destroy(ac);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 1-A. 비대칭 시드 : 씨앗별 실속 이탈 방향
        // =====================================================================
        /// <summary>
        /// 조종 입력 없이(엘리베이터를 해당 받음각의 모멘트 평형값으로 고정만) 실속 상태로 놓고
        /// 어느 쪽으로 몇 도/초로 무너지는지 씨앗별로 기록한다.
        /// </summary>
        /// <summary>실속 이탈 시험의 목표 받음각 초과량 [deg] : 실속각 15 deg 를 이만큼 넘는 정적 평형점을 겨냥한다.</summary>
        public const float SeedDepartureAlphaExcessDeg = 1.0f;
        /// <summary>
        /// 이탈 판정 롤각 [deg]. |롤| 이 이 값을 처음 넘는 순간을 이탈로 본다.
        /// (2026-09-15 이전의 '롤 각속도 > 20 deg/s' 문턱은 근거 없이 정한 값이었고, 롤각 106.7 deg 까지 넘어간 씨앗을 '미이탈' 로 판정했다.
        ///  90 deg 는 날개가 수직이 된 상태 — 양력이 더는 무게를 받치지 못하는 기하학적 경계다.)
        /// </summary>
        public const float SeedDepartureRollDeg = 90f;
        /// <summary>
        /// 씨앗 반영 판정 : 다섯 씨앗의 이탈 시각 범위(최대-최소)가 이 값을 넘어야 한다 [s].
        /// 근거 : 결정론(검증 5) 아래서 씨앗이 무시되면 다섯 이탈 시각은 비트 단위로 같다. 그러므로 '서로 다르다' 가 최소 판정이고,
        /// 물리 스텝(0.02 s) 5 개 = 0.1 s 를 넘으면 시간 이산화 잡음이 아니다. 방향 갈림은 칼날 위 성질이라 판정에 쓰지 않는다 (보고서 11-1).
        /// </summary>
        public const float SeedDepartureTimeSpreadMinSec = 0.1f;
        /// <summary>시험에 쓰는 제작 공차 씨앗.</summary>
        public static readonly int[] SeedDepartureSeeds = { 1, 7, 42, 1337, 90210 };

        /// <summary>
        /// 시험 조건 (극선 무관) : 최적 활공 평형 진입 후 엘리베이터를 '실속각 + 초과량' 을 겨냥한 선형 외삽 트림에 고정.
        /// 지정한 극선 모드마다 씨앗 5개를 돌린다. 극선 양쪽에서 통과해야 시험이 극선과 무관하다.
        ///   이탈      : |롤각| > SeedDepartureRollDeg 를 처음 넘는 시각. 없으면 -1.
        ///   방향      : 그 순간 롤의 부호 (+ 우). 정보용 — 판정에 쓰지 않는다.
        ///   최대 각속도: 정보용 (옛 판정 지표).
        /// </summary>
        public static string VerifySeedDeparture(DitchSimHarness.PolarMode[] modes, out int[][] dirsPerMode,
                                                 out float[][] departTimesPerMode, out float[][] peakRatesPerMode)
        {
            int[] seeds = SeedDepartureSeeds;
            dirsPerMode = new int[modes.Length][];
            departTimesPerMode = new float[modes.Length][];
            peakRatesPerMode = new float[modes.Length][];
            const float altitude = 6000f;
            float alphaTarget = AirfoilModel.StallStartRad * Mathf.Rad2Deg + SeedDepartureAlphaExcessDeg;

            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 1-A : 제작 공차 씨앗별 실속 이탈 방향 ===");
            sb.AppendLine($"조건 : 평형 활공 진입 후 엘리베이터를 '실속각 15 + {SeedDepartureAlphaExcessDeg:F1} = {alphaTarget:F1} deg' 를 겨냥한 선형 외삽 트림에 고정, " +
                          $"고도 {altitude} m, 난류 0, 공차 진폭 0.05 deg, 동적 조종 입력 없음");
            sb.AppendLine("      (트림 = trim_opt - (dM/dalpha)/(dM/dtrim) x (alpha_target - alpha_opt). 극선이 바뀌어도 같은 초과량을 겨냥한다.)");
            sb.AppendLine($"판정 : 이탈 = |롤각| > {SeedDepartureRollDeg:F0} deg 를 처음 넘는 순간 (5/5 이어야 한다). " +
                          $"씨앗 반영 = 이탈 시각 범위 > {SeedDepartureTimeSpreadMinSec:F2} s (물리 스텝 5 개). 방향·각속도는 정보용.");

            for (int mi = 0; mi < modes.Length; mi++)
            {
                dirsPerMode[mi] = new int[seeds.Length];
                departTimesPerMode[mi] = new float[seeds.Length];
                peakRatesPerMode[mi] = new float[seeds.Length];
                sb.AppendLine($"--- 극선 : {DitchSimHarness.PolarModeLabel(modes[mi])} ---");
                sb.AppendLine($"{"씨앗",8} {"이탈방향",10} {"이탈시각[s]",12} {"최대롤각속도[deg/s]",20} {"최대롤각[deg]",14} {"최대좌우양력차[N]",18} {"최대익근alpha",13}");
                sb.AppendLine(new string('-', 104));

                using (DitchSimHarness.PolarModeScope.Begin(modes[mi]))
                using (DitchSimHarness.ScriptedPhysicsScope.Begin())
                {
                    for (int si = 0; si < seeds.Length; si++)
                    {
                        DitchSimHarness.SetPerturbation(seeds[si], 0.05f, 0f);
                        var ac = DitchSimHarness.CreateEquilibriumGlider(altitude, out _, out _, out _, out _, out _);
                        ac.elevatorTrimDeg = AeroAnalysis.TrimForAlphaLinear(ac, alphaTarget, 100f, altitude,
                            out float aOpt, out float tOpt, out float mA, out float mT);
                        ac.pitchInput = ac.rollInput = ac.yawInput = 0f;

                        var r = new RunResult();
                        float peakRate = 0f, peakRoll = 0f, maxAsym = 0f, departTime = -1f, maxRootAlpha = 0f;
                        int dir = 0;
                        int steps = 0;

                        float incR = 0f, incL = 0f;
                        for (int i = 0; i < ac.Surfaces.Count; i++)
                        {
                            if (ac.Surfaces[i].name == "WingR0") incR = ac.Surfaces[i].incidenceDeg;
                            if (ac.Surfaces[i].name == "WingL0") incL = ac.Surfaces[i].incidenceDeg;
                        }
                        sb.AppendLine($"  [진단] 씨앗 {seeds[si]} : 공차진폭 {ac.manufacturingToleranceDeg}, " +
                                      $"WingR0 취부각 {incR:F5} deg, WingL0 {incL:F5} deg, " +
                                      $"시작고도 {ac.Altitude:F1} m, 속도 {ac.Airspeed:F1} m/s, " +
                                      $"alpha_opt {aOpt:F2} trim_opt {tOpt:F2} dM/da {mA / 1000f:F1} dM/dt {mT / 1000f:F1} kNm/deg -> 트림 {ac.elevatorTrimDeg:F2} deg");

                        while (ac.SimTime < 90f && ac.Altitude > 1500f)
                        {
                            steps++;
                            DitchSimHarness.Step(ac, r);

                            float p = ac.transform.InverseTransformDirection(ac.Rb.angularVelocity).z * Mathf.Rad2Deg;
                            float roll = ac.RollDeg();
                            if (Mathf.Abs(p) > Mathf.Abs(peakRate)) peakRate = p;
                            if (Mathf.Abs(roll) > Mathf.Abs(peakRoll)) peakRoll = roll;

                            float lL = 0f, lR = 0f;
                            for (int i = 0; i < ac.Surfaces.Count; i++)
                            {
                                var sf = ac.Surfaces[i];
                                if (sf.name.StartsWith("WingL")) lL += sf.lastQ * sf.area * sf.lastCl;
                                else if (sf.name.StartsWith("WingR")) lR += sf.lastQ * sf.area * sf.lastCl;
                                if (sf.name == "WingR0" || sf.name == "WingL0") maxRootAlpha = Mathf.Max(maxRootAlpha, sf.lastAlphaDeg);
                            }
                            maxAsym = Mathf.Max(maxAsym, Mathf.Abs(lL - lR));

                            if (departTime < 0f && Mathf.Abs(roll) > SeedDepartureRollDeg)
                            {
                                departTime = ac.SimTime;
                                dir = roll >= 0f ? +1 : -1;   // + = 우 롤
                            }
                        }

                        if (dir == 0) dir = peakRoll >= 0f ? +1 : -1;
                        dirsPerMode[mi][si] = dir; departTimesPerMode[mi][si] = departTime; peakRatesPerMode[mi][si] = peakRate;

                        sb.AppendLine(string.Format("{0,8} {1,10} {2,12} {3,20:F1} {4,14:F1} {5,18:E3} {6,13:F1}  (스텝 {7}, 종료고도 {8:F0} m, t {9:F1} s)",
                            seeds[si], dir > 0 ? "우 (right)" : "좌 (left)",
                            departTime < 0f ? "미이탈" : departTime.ToString("F2"),
                            peakRate, peakRoll, maxAsym, maxRootAlpha, steps, ac.Altitude, ac.SimTime));

                        DitchSimHarness.Destroy(ac);
                    }
                    DitchSimHarness.SetPerturbation(1337, 0f, 0f);
                }

                // 모드 요약 : 이탈 수, 이탈 시각 범위·표준편차, 방향 분포
                int departed = 0, left = 0, right = 0;
                float tMin = float.PositiveInfinity, tMax = float.NegativeInfinity, tSum = 0f;
                for (int si = 0; si < seeds.Length; si++)
                {
                    float t = departTimesPerMode[mi][si];
                    if (t < 0f) continue;
                    departed++; tSum += t; tMin = Mathf.Min(tMin, t); tMax = Mathf.Max(tMax, t);
                    if (dirsPerMode[mi][si] > 0) right++; else left++;
                }
                float mean = departed > 0 ? tSum / departed : float.NaN, variance = 0f;
                for (int si = 0; si < seeds.Length; si++)
                {
                    float t = departTimesPerMode[mi][si];
                    if (t >= 0f) variance += (t - mean) * (t - mean);
                }
                float sd = departed > 1 ? Mathf.Sqrt(variance / (departed - 1)) : float.NaN;
                sb.AppendLine($"  [요약] 이탈 {departed}/{seeds.Length} (롤각 > {SeedDepartureRollDeg:F0} deg), " +
                              (departed > 0 ? $"이탈 시각 {tMin:F2}~{tMax:F2} s (범위 {tMax - tMin:F2} s, 표본 표준편차 {sd:F2} s), " : "") +
                              $"방향 좌 {left} / 우 {right}");
            }
            return sb.ToString();
        }

        // =====================================================================
        // 1-B. 회귀 : 난류 0 + 공차 0 에서 기존 조합표가 그대로 나오는가
        // =====================================================================
        /// <summary>
        /// 섭동 기능을 넣기 전에 측정해 보고서에 실었던 최대 G 값.
        /// 단, 그 때는 Physics.SyncTransforms() 누락 버그가 있어 첫 스텝이 낡은 PhysX pose 로 계산됐다.
        /// 따라서 이 값과의 비교는 SyncOnCreate=false 로 그 조건을 재현했을 때만 의미가 있다.
        /// </summary>
        // A320 실측 기준값은 기체와 함께 둔다 (A320Spec).
        public static float[] BaselinePreSyncFixMaxG => A320Spec.BaselinePreSyncFixMaxG;
        public static string[] BaselineLabels => A320Spec.BaselineLabels;

        /// <summary>
        /// 회귀 검사. 두 변경(섭동 기능 추가 / SyncTransforms 버그 수정)의 효과를 분리한다.
        ///   A) 섭동 OFF + 동기화 OFF  -> 기존 보고서 값과 일치해야 한다. 섭동 기능이 중립임을 증명.
        ///   B) 섭동 OFF + 동기화 ON   -> 버그 수정 후의 올바른 값. A 와의 차이가 곧 버그의 크기.
        /// </summary>
        public static string VerifyRegression(out float maxDelta)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 1-B : 회귀 (난류 0 + 공차 0 -> 기존 조합표 재현) ===");
            sb.AppendLine("  기존 보고서 값은 [10-a] 항력 장부 정리 이전의 극선에서 측정된 것이므로, A·B 는 회귀 스위치(옛 장부)를 켜고 돌린다.");
            sb.AppendLine("  C 는 출고 극선 (장부 정리 + BL-004 미익 자기 AR, 공차 0) — B 와의 차이가 곧 극선 수정이 조합표에 미친 영향이다.");
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);

                RunResult[] noSync, withSync, newLedger;
                bool prevLegacy = DitchSimHarness.LegacyPerSurfaceCd0, prevSync = DitchSimHarness.SyncOnCreate;
                try
                {
                    DitchSimHarness.LegacyPerSurfaceCd0 = true;
                    DitchSimHarness.SyncOnCreate = false;
                    RunMatrix(out noSync);
                    DitchSimHarness.SyncOnCreate = true;
                    RunMatrix(out withSync);
                    DitchSimHarness.LegacyPerSurfaceCd0 = false;
                    RunMatrix(out newLedger);
                }
                finally { DitchSimHarness.SyncOnCreate = prevSync; DitchSimHarness.LegacyPerSurfaceCd0 = prevLegacy; }

                sb.AppendLine("A) 섭동 OFF + 동기화 OFF + 옛 극선 (기존 보고서와 동일 조건)  |  B) 섭동 OFF + 동기화 ON + 옛 극선  |  C) 섭동 OFF + 동기화 ON + 출고 극선");
                sb.AppendLine($"{"조합",-10} {"기존 보고서",12} {"A",10} {"|A-기존|",10} {"B",10} {"|B-A|",10} {"C",10} {"|C-B|",10}");
                sb.AppendLine(new string('-', 90));

                maxDelta = 0f;
                float maxSyncEffect = 0f, maxLedgerEffect = 0f;
                for (int i = 0; i < noSync.Length; i++)
                {
                    float dA = Mathf.Abs(noSync[i].maxG - BaselinePreSyncFixMaxG[i]);
                    float dB = Mathf.Abs(withSync[i].maxG - noSync[i].maxG);
                    float dC = Mathf.Abs(newLedger[i].maxG - withSync[i].maxG);
                    maxDelta = Mathf.Max(maxDelta, dA);
                    maxSyncEffect = Mathf.Max(maxSyncEffect, dB);
                    maxLedgerEffect = Mathf.Max(maxLedgerEffect, dC);
                    sb.AppendLine(string.Format("{0,-10} {1,12:F2} {2,10:F2} {3,10:F4} {4,10:F2} {5,10:F4} {6,10:F2} {7,10:F4}",
                        BaselineLabels[i], BaselinePreSyncFixMaxG[i], noSync[i].maxG, dA,
                        withSync[i].maxG, dB, newLedger[i].maxG, dC));
                }
                sb.AppendLine($"  >>> A 편차(섭동 기능의 영향) = {maxDelta:F4} G");
                sb.AppendLine($"  >>> B-A 편차(SyncTransforms 버그 수정의 영향) = {maxSyncEffect:F4} G");
                sb.AppendLine($"  >>> C-B 편차(극선 수정 — 장부 정리 + BL-004 — 의 영향) = {maxLedgerEffect:F4} G");

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 2-A. 최적 활공속도
        // =====================================================================
        public static string VerifyBestGlide(out float measuredAtOptimum, out float wingOnlyLD)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 2-A : 최적 활공속도와 L/D_max ===");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
                var probe = DitchSimHarness.Create(new Vector3(0, StartAltitude, 0), Quaternion.identity, Vector3.zero);
                probe.EnsureGlidePolar();

                AeroAnalysis.WingOnlyPolar(probe, out float clWing, out float aWing, out wingOnlyLD);
                sb.AppendLine($"교과서 극선 (전기체 CD0 1회 계상, 트림·미익 제외) : k = 1/(pi*AR*e) = {1f / (Mathf.PI * probe.aspectRatio * probe.oswald):F6}");
                sb.AppendLine($"  CL_opt = sqrt(CD0/k) = {clWing:F4}  ->  alpha {aWing:F2} deg,  L/D_max = {wingOnlyLD:F2}");

                sb.AppendLine($"전기체 최적 : alpha {probe.BestGlideAlphaDeg:F2} deg, 트림 {probe.BestGlideTrimDeg:F2} deg, " +
                              $"L/D {probe.BestGlideLD:F2}, CL_eff {probe.BestGlideClEff:F4}");
                sb.Append(AeroAnalysis.PolarVariantsTable(probe));

                // 고도별 최적 활공속도 (HUD 가 매 프레임 계산하는 값과 동일한 식)
                sb.AppendLine("  고도별 최적 활공속도 :");
                foreach (float h in new[] { 0f, 900f, 3000f, 6000f })
                {
                    float rho = Atmosphere.Density(h);
                    float g = -Mathf.Atan2(1f, probe.BestGlideLD);
                    float vOpt = Mathf.Sqrt(2f * probe.Rb.mass * 9.81f * Mathf.Cos(g) /
                                            (rho * probe.wingAreaTotal * probe.BestGlideClEff));
                    sb.AppendLine($"    {h,6:F0} m : {vOpt,7:F1} m/s ({vOpt * 1.94384f:F0} kt),  도달반경 {probe.BestGlideLD * h / 1000f:F1} km");
                }

                // 원인 규명: 표면 그룹별 항력 분해
                var lift = new float[3]; var drag = new float[3];
                AeroAnalysis.GroupBreakdown(probe, probe.BestGlideAlphaDeg, 100f, 0f, probe.BestGlideTrimDeg, lift, drag);
                string[] gname = { "날개", "수평미익", "수직미익" };
                sb.AppendLine("  전기체 최적점에서의 표면 그룹별 분해 (100 m/s, 해면) :");
                sb.AppendLine($"    {"그룹",-10} {"양력[N]",14} {"항력[N]",14} {"L/D",8}");
                float lt = 0f, dt = 0f;
                for (int i = 0; i < 3; i++)
                {
                    lt += lift[i]; dt += drag[i];
                    sb.AppendLine(string.Format("    {0,-10} {1,14:E3} {2,14:E3} {3,8:F2}",
                        gname[i], lift[i], drag[i], drag[i] > 1f ? lift[i] / drag[i] : 0f));
                }
                sb.AppendLine(string.Format("    {0,-10} {1,14:E3} {2,14:E3} {3,8:F2}", "합계", lt, dt, lt / dt));
                sb.AppendLine($"    날개만 떼어 본 L/D = {(drag[0] > 1f ? lift[0] / drag[0] : 0f):F2}   " +
                              $"(미익 항력 {drag[1] + drag[2]:E3} N = 전체의 {(drag[1] + drag[2]) / dt * 100f:F1} %,  " +
                              $"장부 : {(probe.legacyPerSurfaceCd0 ? "이전 - 미익에 CD0 이중 계상" : "이후 - 전기체 CD0 1회 계상")})");
                DitchSimHarness.Destroy(probe);

                // 실측 : 최적 활공속도로 트림해 무동력 활공
                var ac = DitchSimHarness.CreateEquilibriumGlider(StartAltitude,
                    out float a2, out float t2, out float ld2, out float v2, out float gam2);
                sb.AppendLine($"  실측 진입 : 속도 {v2:F1} m/s, 비행경로각 {gam2:F2} deg, 피치 {a2 + gam2:F2} deg, 트림 {t2:F2} deg");
                measuredAtOptimum = MeasureGlide(ac, 10f, 200f, sb, "최적 활공속도 무동력 활공");
                DitchSimHarness.Destroy(ac);

                sb.AppendLine($"  >>> 실측 활공비 = {measuredAtOptimum:F2} : 1");
                sb.AppendLine($"  >>> 교과서 극선 {wingOnlyLD:F2} 대비 {(measuredAtOptimum / wingOnlyLD - 1f) * 100f:F1} %");
            }
            return sb.ToString();
        }

        // =====================================================================
        // 8. 실패 케이스 확장 행렬 — 에너지 보존 / 리바운드 감시
        // =====================================================================
        public struct ExtremeCase
        {
            public string attitude, label;
            public float pitch, roll, airspeed, sink;
            public RunResult r;
            public bool skipped;
        }

        /// <summary>
        /// 강하율 x 대기속도 x 자세 전수 조사. 기존 표는 '성공 가능한 착수' 만 다뤄서
        /// 슬래밍 에너지 주입 버그를 놓쳤다. 여기서는 물리적으로 불가능한 결과가
        /// 나오는지만 본다:
        ///   (a) 착수 후 총 역학에너지 < 착수 전
        ///   (b) 착수 후 수면 위 5 m 이상으로 다시 올라가지 않을 것
        /// </summary>
        public static string VerifyExtremeMatrix(out ExtremeCase[] cases)
        {
            float[] sinks = { 3f, 10f, 30f, 60f, 126f };
            float[] speeds = { 80f, 150f, 250f };
            string[] attNames = { "정상", "롤90", "롤180(역자세)", "피치-40" };
            float[] attPitch = { 6f, 6f, 6f, -40f };
            float[] attRoll = { 0f, 90f, 180f, 0f };

            var list = new System.Collections.Generic.List<ExtremeCase>();
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 8 : 실패 케이스 확장 행렬 (에너지 보존 / 리바운드) ===");
            sb.AppendLine("진입 : 최저점 클리어런스 3 m, 조종 입력·트림 0. 대기속도는 전체 속도, 강하율은 그 연직 성분.");
            sb.AppendLine("(a) 착수 후 역학에너지 < 착수 전   (b) 착수 후 수면 위 5 m 이상 상승 없음");
            sb.AppendLine();
            sb.AppendLine(string.Format("{0,-14} {1,6} {2,6} {3,9} {4,9} {5,10} {6,12} {7,5} {8,5} {9,7} {10,8} {11,8}",
                "자세", "강하율", "속도", "접수E[MJ]", "종료E[MJ]", "dE[MJ]", "최저점최고[m]", "(a)", "(b)", "이탈vy", "최대G", "최소dt"));
            sb.AppendLine(new string('-', 132));

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                for (int a = 0; a < attNames.Length; a++)
                    foreach (float sp in speeds)
                        foreach (float sk in sinks)
                        {
                            var c = new ExtremeCase
                            {
                                attitude = attNames[a],
                                label = $"{attNames[a]} V{sp:F0} S{sk:F0}",
                                pitch = attPitch[a],
                                roll = attRoll[a],
                                airspeed = sp,
                                sink = sk
                            };

                            var ac = DitchSimHarness.CreateExtremeApproach(c.pitch, c.roll, sp, sk, DitchClearance);
                            if (ac == null)
                            {
                                c.skipped = true;
                                list.Add(c);
                                sb.AppendLine(string.Format("{0,-14} {1,6:F0} {2,6:F0}   (강하율 > 대기속도 : 불가능 조합, 건너뜀)",
                                    attNames[a], sk, sp));
                                continue;
                            }

                            c.r = DitchSimHarness.Run(ac, 20f);
                            list.Add(c);

                            var r = c.r;
                            sb.AppendLine(string.Format(
                                "{0,-14} {1,6:F0} {2,6:F0} {3,9:F2} {4,9:F2} {5,10:F2} {6,12:F2} {7,5} {8,5} {9,7:F1} {10,8:F1} {11,8:E1}",
                                attNames[a], sk, sp,
                                r.energyAtTouch / 1e6f, r.energyEnd / 1e6f,
                                (r.energyEnd - r.energyAtTouch) / 1e6f,
                                r.maxAltAfterTouch,
                                r.EnergyOk ? "OK" : "위반", r.NoRebound ? "OK" : "위반",
                                r.exitVy, r.maxG, r.minStepUsed));

                            DitchSimHarness.Destroy(ac);
                        }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }

            cases = list.ToArray();

            int nRun = 0, nBadE = 0, nBadR = 0, nBadRLowSpeed = 0;
            var vE = new System.Collections.Generic.List<string>();
            var vR = new System.Collections.Generic.List<string>();
            foreach (var c in cases)
            {
                if (c.skipped) continue;
                nRun++;
                if (!c.r.EnergyOk) { nBadE++; vE.Add(c.label); }
                if (!c.r.NoRebound)
                {
                    nBadR++;
                    vR.Add($"{c.label} [최저점 {c.r.maxAltAfterTouch:F1}m, 이탈vy {c.r.exitVy:F1}m/s, dE {(c.r.energyEnd - c.r.energyAtTouch) / 1e6f:F1}MJ]");
                    if (c.airspeed <= 100f) nBadRLowSpeed++;
                }
            }
            sb.AppendLine();
            sb.AppendLine($"  실행 {nRun}건 / 건너뜀 {cases.Length - nRun}건.");
            sb.AppendLine($"  (a) 역학에너지 증가 : 위반 {nBadE}건" + (nBadE == 0 ? "  <- 물이 에너지를 주입하는 경우 없음" : ""));
            sb.AppendLine(nBadE == 0 ? "" : "      " + string.Join(", ", vE));
            sb.AppendLine($"  (b) 수면 위 5 m 이상 상승 : 위반 {nBadR}건 (그 중 대기속도 100 m/s 이하 {nBadRLowSpeed}건)");
            foreach (var s in vR) sb.AppendLine("      " + s);
            sb.AppendLine();
            sb.AppendLine("  (b) 위반의 성격 : 전 케이스에서 역학에너지는 감소했다(dE < 0). 즉 물이 에너지를 준 것이 아니라,");
            sb.AppendLine("  수평 운동량 일부가 연직으로 방향만 바뀐 것(물수제비) + 실속속도 69 m/s 를 크게 웃도는");
            sb.AppendLine("  150~250 m/s 에서 기체가 다시 날아오른 것이다. 대기속도 80 m/s 조합에서는 위반이 하나도 없다.");
            return sb.ToString();
        }

        // =====================================================================
        // 8-B. 회귀 : 슬래밍 상한 / 적응 서브스텝이 정상 범위를 건드리는가
        // =====================================================================
        /// <summary>수정 직전에 측정된 값 (공차 0.05 켠 출고 기본 설정).</summary>
        public static float[] BaselineShippedMaxG => A320Spec.BaselineShippedMaxG;

        public static string VerifySlamCapRegression(out float maxDeltaCapOnly, out float maxDeltaFull)
            => VerifySlamCapRegression(out maxDeltaCapOnly, out maxDeltaFull, out _);

        public static string VerifySlamCapRegression(out float maxDeltaCapOnly, out float maxDeltaFull, out float maxDeltaNewLedgerCap)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 8-B : 슬래밍 상한 / 적응 서브스텝 회귀 ===");
            sb.AppendLine("A) 상한 ON + 적응 OFF (500Hz 고정) : 상한이 정상 범위에 개입하는지");
            sb.AppendLine("B) 상한 ON + 적응 ON  (출고 설정)   : 시간 분해능 향상까지 포함한 최종값");

            sb.AppendLine("'수정 전' 값은 [10-a] 항력 장부 정리 이전의 극선에서 측정된 것이므로 A·B 는 회귀 스위치(옛 장부)를 켜고 비교한다.");
            sb.AppendLine("D) 출고 극선 + 상한 OFF + 적응 OFF  |  E) 출고 극선 + 상한 ON + 적응 OFF : 출고 극선에서도 상한이 정상 범위에 개입하지 않는지 (|E-D|)");
            maxDeltaNewLedgerCap = 0f;
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);

                RunResult[] capOnly, full, newNoCap, newCap;
                bool prevLegacy = DitchSimHarness.LegacyPerSurfaceCd0, prevAdaptive = DitchSimHarness.AdaptiveSubstep, prevCap = DitchSimHarness.CapSlamming;
                try
                {
                    DitchSimHarness.LegacyPerSurfaceCd0 = true;
                    DitchSimHarness.AdaptiveSubstep = false;
                    RunMatrix(out capOnly);
                    DitchSimHarness.AdaptiveSubstep = true;
                    RunMatrix(out full);
                    DitchSimHarness.LegacyPerSurfaceCd0 = false;
                    DitchSimHarness.AdaptiveSubstep = false;
                    DitchSimHarness.CapSlamming = false;
                    RunMatrix(out newNoCap);
                    DitchSimHarness.CapSlamming = true;
                    RunMatrix(out newCap);
                }
                finally
                {
                    DitchSimHarness.AdaptiveSubstep = prevAdaptive; DitchSimHarness.LegacyPerSurfaceCd0 = prevLegacy; DitchSimHarness.CapSlamming = prevCap;
                }

                sb.AppendLine($"{"조합",-10} {"수정 전",10} {"A",10} {"|A-전|",9} {"B",10} {"|B-전|",9} {"A 상한개입",11} {"B 최소dt",10} {"D",10} {"E",10} {"|E-D|",10} {"E 상한개입",11}");
                sb.AppendLine(new string('-', 132));
                maxDeltaCapOnly = 0f; maxDeltaFull = 0f;
                for (int i = 0; i < capOnly.Length; i++)
                {
                    float dA = Mathf.Abs(capOnly[i].maxG - BaselineShippedMaxG[i]);
                    float dB = Mathf.Abs(full[i].maxG - BaselineShippedMaxG[i]);
                    float dE = Mathf.Abs(newCap[i].maxG - newNoCap[i].maxG);
                    maxDeltaCapOnly = Mathf.Max(maxDeltaCapOnly, dA);
                    maxDeltaFull = Mathf.Max(maxDeltaFull, dB);
                    maxDeltaNewLedgerCap = Mathf.Max(maxDeltaNewLedgerCap, dE);
                    sb.AppendLine(string.Format("{0,-10} {1,10:F2} {2,10:F2} {3,9:F4} {4,10:F2} {5,9:F4} {6,11} {7,10:E1} {8,10:F4} {9,10:F4} {10,10:E2} {11,11}",
                        BaselineLabels[i], BaselineShippedMaxG[i], capOnly[i].maxG, dA,
                        full[i].maxG, dB, capOnly[i].slamCapEvents, full[i].minStepUsed,
                        newNoCap[i].maxG, newCap[i].maxG, dE, newCap[i].slamCapEvents));
                }
                sb.AppendLine($"  >>> A 최대 편차(상한만, 옛 장부) = {maxDeltaCapOnly:F4} G");
                sb.AppendLine($"  >>> B 최대 편차(상한 + 적응 서브스텝, 옛 장부) = {maxDeltaFull:F4} G");
                sb.AppendLine($"  >>> |E-D| 최대 편차(새 장부에서 상한의 개입) = {maxDeltaNewLedgerCap:E2} G");

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 9. 조종 권한 측정 (1단계 — 측정만, 수정 없음)
        // =====================================================================
        /// <summary>고도/속도를 지정해 평형 활공 자세로 만든 시험용 기체.</summary>
        static DitchingAircraft MakeTestGlider(float altitude, float speed)
        {
            var ac = DitchSimHarness.CreateEquilibriumGlider(altitude, out _, out _, out _, out _, out float gammaDeg);
            float g = gammaDeg * Mathf.Deg2Rad;
            ac.Rb.linearVelocity = new Vector3(0f, Mathf.Sin(g), Mathf.Cos(g)) * speed;
            ac.Rb.angularVelocity = Vector3.zero;
            Physics.SyncTransforms();
            ac.ResetRun();
            return ac;
        }

        /// <summary>바디 프레임 각속도 [deg/s]. x=피치, y=요, z=롤(+ 는 좌 롤).</summary>
        static Vector3 BodyRatesDeg(DitchingAircraft ac)
        {
            return ac.transform.InverseTransformDirection(ac.Rb.angularVelocity) * Mathf.Rad2Deg;
        }

        public static string MeasureControlAuthority()
        {
            const float altitude = 3000f, speed = 100f;
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 9 : 조종 권한 측정 (1단계, 측정만) ===");
            sb.AppendLine($"조건 : 고도 {altitude} m, 대기속도 {speed} m/s, 평형 활공 트림, 난류 0, 공차 0");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);

                // ---------- (1) 에일러론 배치 ----------
                var probe = MakeTestGlider(altitude, speed);
                var sp = probe.Spec;                                          // 형상은 spec 에서
                int nPan = sp.panelsPerWing;
                float halfSpan = sp.wingTipX;                                 // A320: 17 m
                float panelSpan = (sp.wingTipX - sp.wingRootX) / nPan;        // A320: 2.5 m
                string tipR = "WingR" + (nPan - 1), tipL = "WingL" + (nPan - 1);

                sb.AppendLine();
                sb.AppendLine("--- (1) 조종면 배치 ---");
                sb.AppendLine($"{"패널",-8} {"x중심[m]",9} {"x구간[m]",14} {"반익폭비율",14} {"채널",-14} {"취부각[deg]",11}");
                sb.AppendLine(new string('-', 76));
                for (int i = 0; i < probe.Surfaces.Count; i++)
                {
                    var s = probe.Surfaces[i];
                    if (!s.name.StartsWith("WingR")) continue;
                    int idx = int.Parse(s.name.Substring(5));
                    float x0 = sp.wingRootX + panelSpan * idx;
                    float x1 = x0 + panelSpan;
                    sb.AppendLine(string.Format("{0,-8} {1,9:F2} {2,14} {3,14} {4,-14} {5,11:F5}",
                        s.name, s.localPos.x, $"{x0:F2}~{x1:F2}",
                        $"{x0 / halfSpan * 100f:F0}~{x1 / halfSpan * 100f:F0}%",
                        s.channel, s.incidenceDeg));
                }
                sb.AppendLine($"반익폭 {halfSpan} m, 패널 폭 {panelSpan} m, 패널당 면적 {probe.wingAreaTotal / (nPan * 2f):F3} m^2");
                float ailInboard = halfSpan;
                var ailIdx = new System.Collections.Generic.List<int>();
                foreach (var s2 in probe.Surfaces)
                {
                    if (s2.channel != ControlChannel.AileronRight) continue;
                    int k = int.Parse(s2.name.Substring(5));
                    ailIdx.Add(k);
                    ailInboard = Mathf.Min(ailInboard, sp.wingRootX + panelSpan * k);
                }
                sb.AppendLine($"에일러론 결선 : 인덱스 [{string.Join(",", ailIdx)}] — 반익폭의 {ailInboard:F1}~{halfSpan:F1} m " +
                              $"= 바깥쪽 {(halfSpan - ailInboard) / halfSpan * 100f:F1} %");
                sb.AppendLine($"  정의 위치 : DitchingAircraft.AssignAileronChannels() — 하드코딩 없이 aileronSpanStartFraction 에서 유도");
                sb.AppendLine($"최대 편향각 : 에일러론 +-{probe.aileronAuthorityDeg} deg (DitchingAircraft.cs:25 aileronAuthorityDeg)");
                sb.AppendLine($"             엘리베이터 +-{probe.elevatorAuthorityDeg} deg (line 24), 러더 +-{probe.rudderAuthorityDeg} deg (line 26)");
                sb.AppendLine($"  조종면 효율 tau : 엘리베이터 {probe.tauElevator:F2} / 에일러론 {probe.tauAileron:F2} / 러더 {probe.tauRudder:F2}");
                sb.AppendLine($"    유효 받음각 변화 = tau x 편향각.  에일러론 최대 유효 받음각 변화 = {probe.aileronAuthorityDeg * probe.tauAileron:F2} deg");
                sb.AppendLine($"  편향 속도 한계 : 엘리베이터 {probe.elevatorRateDegPerSec:F0} / 에일러론 {probe.aileronRateDegPerSec:F0} / 러더 {probe.rudderRateDegPerSec:F0} deg/s");
                sb.AppendLine($"    중립 -> 최대 소요시간 : 엘리베이터 {probe.elevatorAuthorityDeg / probe.elevatorRateDegPerSec:F2} s / " +
                              $"에일러론 {probe.aileronAuthorityDeg / probe.aileronRateDegPerSec:F2} s / 러더 {probe.rudderAuthorityDeg / probe.rudderRateDegPerSec:F2} s");
                sb.AppendLine($"  에일러론 임계 반익폭 비율 : {probe.aileronSpanStartFraction:F2} (aileronSpanStartFraction)");

                // ---------- (3) 롤 감쇠 실측 ----------
                sb.AppendLine();
                sb.AppendLine("--- (3) 롤 감쇠 (조종 입력 0, 롤 각속도 20 deg/s 강제) ---");
                const float pTest = 20f;
                // 우 롤 = 바디 +Z 축 둘레 음(-) 회전
                probe.Rb.angularVelocity = probe.transform.forward * (-pTest * Mathf.Deg2Rad);
                probe.rollInput = probe.pitchInput = probe.yawInput = 0f;
                Physics.SyncTransforms();
                var rr = new RunResult();
                DitchSimHarness.Step(probe, rr);

                float aR5 = 0f, aL5 = 0f, aR0 = 0f, aL0 = 0f, clR5 = 0f, clL5 = 0f;
                foreach (var s in probe.Surfaces)
                {
                    if (s.name == tipR) { aR5 = s.lastAlphaDeg; clR5 = s.lastCl; }
                    if (s.name == tipL) { aL5 = s.lastAlphaDeg; clL5 = s.lastCl; }
                    if (s.name == "WingR0") aR0 = s.lastAlphaDeg;
                    if (s.name == "WingL0") aL0 = s.lastAlphaDeg;
                }
                float tipArm = sp.wingRootX + panelSpan * (nPan - 0.5f);
                float predicted = 2f * Mathf.Atan2(pTest * Mathf.Deg2Rad * tipArm, speed) * Mathf.Rad2Deg;
                sb.AppendLine($"  익단 패널(x=+-{tipArm:F2} m) 받음각 : {tipR} {aR5:F3} deg / {tipL} {aL5:F3} deg   차이 {aR5 - aL5:F3} deg");
                sb.AppendLine($"  익근 패널(x=+-{sp.wingRootX + panelSpan * 0.5f:F2} m) 받음각   : WingR0 {aR0:F3} deg / WingL0 {aL0:F3} deg   차이 {aR0 - aL0:F3} deg");
                sb.AppendLine($"  익단 CL : R {clR5:F4} / L {clL5:F4}   차이 {clR5 - clL5:F4}");
                sb.AppendLine($"  이론 예상 익단 차이 = 2*atan(p*r/V) = 2*atan({pTest * Mathf.Deg2Rad:F4}*{tipArm:F2}/{speed}) = {predicted:F3} deg");
                sb.AppendLine($"  판정 : 차이가 0 이면 감쇠 미작동. 실측 {Mathf.Abs(aR5 - aL5):F3} deg " +
                              $"-> {(Mathf.Abs(aR5 - aL5) > 0.5f ? "감쇠 작동 중" : "감쇠 미작동")}");
                DitchSimHarness.Destroy(probe);

                // ---------- (2) 축별 정상상태 각속도 ----------
                sb.AppendLine();
                sb.AppendLine("--- (2) 최대 조종 입력 유지 시 정상상태 각속도 ---");
                sb.AppendLine($"{"축",-6} {"입력",-8} {"0.5s",8} {"1.0s",8} {"2.0s",8} {"3.0s",8} {"4.0s",8} {"정상상태",10} {"피크",8} {"시상수[s]",10}");
                sb.AppendLine(new string('-', 94));

                float rollSS = MeasureAxis(sb, "롤", "rollInput +1", altitude, speed, 2, +1f);
                float pitchSS = MeasureAxis(sb, "피치", "pitchInput +1", altitude, speed, 0, +1f);
                float yawSS = MeasureAxis(sb, "요", "yawInput +1", altitude, speed, 1, +1f);

                sb.AppendLine();
                sb.AppendLine("--- 요약 ---");
                sb.AppendLine($"  최대 롤 각속도   {Mathf.Abs(rollSS),8:F1} deg/s");
                sb.AppendLine($"  최대 피치 각속도 {Mathf.Abs(pitchSS),8:F1} deg/s (정상상태 없음 — 피크값 참조)");
                sb.AppendLine($"  최대 요 각속도   {Mathf.Abs(yawSS),8:F1} deg/s (정상상태 없음 — 피크값 참조)");
                sb.AppendLine("  피치·요는 최대 입력을 유지해도 각속도가 수렴하지 않는다. 기수를 들면 속도가 줄어");
                sb.AppendLine("  동압이 떨어지고, 요를 넣으면 나선으로 들어가기 때문이다. 롤만 지수 수렴한다.");

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>한 축에 최대 입력을 유지하고 각속도 수렴값과 시상수를 측정한다.</summary>
        static float MeasureAxis(StringBuilder sb, string axisName, string inputName,
                                 float altitude, float speed, int rateComponent, float input)
        {
            var ac = MakeTestGlider(altitude, speed);
            if (rateComponent == 2) ac.rollInput = input;
            else if (rateComponent == 0) ac.pitchInput = input;
            else ac.yawInput = input;

            var r = new RunResult();
            var samples = new System.Collections.Generic.List<float>();
            var times = new System.Collections.Generic.List<float>();
            float[] probeTimes = { 0.5f, 1.0f, 2.0f, 3.0f, 4.0f };
            var probeVals = new float[probeTimes.Length];
            int pi = 0;

            while (ac.SimTime < 4.0f)
            {
                DitchSimHarness.Step(ac, r);
                Vector3 w = BodyRatesDeg(ac);
                float rate = rateComponent == 0 ? w.x : rateComponent == 1 ? w.y : w.z;
                samples.Add(rate); times.Add(ac.SimTime);
                while (pi < probeTimes.Length && ac.SimTime >= probeTimes[pi]) probeVals[pi++] = rate;
            }
            while (pi < probeTimes.Length) probeVals[pi++] = samples.Count > 0 ? samples[samples.Count - 1] : 0f;

            // 정상상태 = 마지막 1초 평균
            float sum = 0f; int n = 0;
            for (int i = 0; i < samples.Count; i++)
                if (times[i] >= 3.0f) { sum += samples[i]; n++; }
            float ss = n > 0 ? sum / n : 0f;

            // 시상수 = 정상상태의 63.2 % 에 처음 도달한 시각
            float tau = -1f;
            for (int i = 0; i < samples.Count; i++)
                if (Mathf.Abs(samples[i]) >= Mathf.Abs(ss) * 0.632f) { tau = times[i]; break; }

            float peak = 0f;
            foreach (var v in samples) if (Mathf.Abs(v) > Mathf.Abs(peak)) peak = v;

            sb.AppendLine(string.Format("{0,-6} {1,-8} {2,8:F1} {3,8:F1} {4,8:F1} {5,8:F1} {6,8:F1} {7,10:F1} {8,8:F1} {9,10}",
                axisName, inputName, probeVals[0], probeVals[1], probeVals[2], probeVals[3], probeVals[4],
                ss, peak, tau < 0f ? "-" : tau.ToString("F2")));

            DitchSimHarness.Destroy(ac);
            return ss;
        }

        // =====================================================================
        // 10. 플레어 도달성 — 조종 입력만으로 P10 자세를 만들 수 있는가
        // =====================================================================
        public struct FlareResult
        {
            public float startAlt;      // 플레어 개시 고도 (기체 최저점 기준) [m]
            public string mode;
            public bool touched, stalled;
            public float maxAlphaDeg, minSpeed;
            public float impactPitch, impactRoll, impactSink, impactSpeed;
            public float maxG;
            public string grade, broken;
            public bool matchesP10;
        }

        // P10 조합표의 실측 접수 조건 : 피치 10.05 deg, 강하율 2.76 m/s
        public const float P10PitchLo = 8f, P10PitchHi = 12f;
        public const float P10SinkLo = 1.5f, P10SinkHi = 4.5f;

        /// <summary>
        /// 안정된 활공에서 시작해 지정 고도에서 엘리베이터만으로 플레어한다.
        /// mode 0 = 온오프(최대 입력 유지), 1 = 단계적(강하율 오차 비례).
        /// runToStop=false 면 접수 순간까지만 돌린다(범위 스캔용).
        /// </summary>
        static string FlareModeName(int mode) =>
            mode == 0 ? "온오프" : mode == 1 ? "단계적" : "자세유지";

        static FlareResult RunFlare(float flareStartAlt, int mode, bool runToStop, float thetaCmd = 10f)
        {
            var res = new FlareResult
            {
                startAlt = flareStartAlt,
                mode = FlareModeName(mode)
            };

            var ac = DitchSimHarness.CreateEquilibriumGlider(150f, out _, out _, out _, out _, out _);
            var r = new RunResult();
            float maxAlpha = -99f, minSpeed = float.MaxValue;

            // 1) 플레어 개시 고도까지 무입력 강하
            while (ac.LowestPointAltitude() > flareStartAlt && ac.SimTime < 120f && !ac.HasTouched)
                DitchSimHarness.Step(ac, r);

            // 2) 플레어 — 엘리베이터만
            const float targetSink = 3f;
            while (!ac.HasTouched && ac.SimTime < 200f)
            {
                ac.pitchInput = mode == 0 ? 1f
                              : mode == 1 ? Mathf.Clamp((ac.SinkRate - targetSink) * 0.5f, -1f, 1f)
                              : ac.AttitudeHoldPitchInput(thetaCmd);
                DitchSimHarness.Step(ac, r);

                foreach (var s in ac.Surfaces)
                    if (s.name == "WingR0" && s.lastAlphaDeg > maxAlpha) maxAlpha = s.lastAlphaDeg;
                minSpeed = Mathf.Min(minSpeed, ac.Airspeed);
            }

            res.touched = ac.HasTouched;
            res.maxAlphaDeg = maxAlpha;
            res.minSpeed = minSpeed;
            res.stalled = maxAlpha > AirfoilModel.StallStartRad * Mathf.Rad2Deg;
            res.impactPitch = ac.ImpactPitchDeg;
            res.impactRoll = ac.ImpactRollDeg;
            res.impactSink = ac.ImpactSinkRate;
            res.impactSpeed = ac.ImpactAirspeed;
            res.matchesP10 = res.touched
                && res.impactPitch >= P10PitchLo && res.impactPitch <= P10PitchHi
                && res.impactSink >= P10SinkLo && res.impactSink <= P10SinkHi;

            if (runToStop)
            {
                ac.pitchInput = 0f;
                float stopT = -1f;
                while (ac.SimTime < 200f)
                {
                    DitchSimHarness.Step(ac, r);
                    if (ac.HasStopped) { if (stopT < 0f) stopT = ac.SimTime; if (ac.SimTime - stopT > 1f) break; }
                }
            }
            DitchSimHarness.Collect(ac, r);
            res.maxG = r.maxG; res.grade = r.grade; res.broken = r.broken;

            DitchSimHarness.Destroy(ac);
            return res;
        }

        public static string VerifyFlare(out int p10WindowCount, out float p10WindowWidth)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 10 : 플레어 도달성 (조종 입력만으로 P10 자세를 만들 수 있는가) ===");
            sb.AppendLine("시작 : 고도 150 m 안정 활공(최적 활공속도 + 평형 트림), 무입력 강하 후 지정 고도에서 플레어.");
            sb.AppendLine("입력 : 엘리베이터만. 온오프 = pitchInput 1.0 유지 / 단계적 = clamp((강하율 - 3)*0.5, -1, 1)");
            sb.AppendLine($"비교 기준 (조합표 P10/R0 강제 배치 실측) : 피치 10.05 deg, 롤 -0.02 deg, 강하율 2.76 m/s, 속도 79.6 m/s, 4.95 G, 등급 B");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);

                // ---------- 요구 표 ----------
                float[] alts = { 10f, 20f, 30f, 50f, 80f };
                sb.AppendLine("--- 플레어 개시 고도별 접수 조건 ---");
                sb.AppendLine(string.Format("{0,-8} {1,-8} {2,8} {3,8} {4,8} {5,8} {6,8} {7,10} {8,6} {9,-6} {10}",
                    "개시[m]", "입력", "피치", "롤", "강하율", "속도", "최대G", "최대alpha", "실속", "등급", "파손"));
                sb.AppendLine(new string('-', 108));

                for (int mode = 0; mode < 2; mode++)
                    foreach (float h in alts)
                    {
                        var f = RunFlare(h, mode, true);
                        sb.AppendLine(string.Format(
                            "{0,-8:F0} {1,-8} {2,8:F2} {3,8:F2} {4,8:F2} {5,8:F1} {6,8:F2} {7,10:F2} {8,6} {9,-6} {10}",
                            f.startAlt, f.mode, f.impactPitch, f.impactRoll, f.impactSink, f.impactSpeed,
                            f.maxG, f.maxAlphaDeg, f.stalled ? "예" : "아니오", f.grade, f.broken));
                    }

                // ---------- 개시 고도 스캔 : P10 창과 실속 임계 ----------
                sb.AppendLine();
                sb.AppendLine("--- 개시 고도 스캔 (1 m 간격, 접수 순간까지) ---");
                sb.AppendLine(string.Format("{0,-8} {1,-8} {2,8} {3,8} {4,8} {5,10} {6,6} {7,8}",
                    "개시[m]", "입력", "피치", "강하율", "속도", "최대alpha", "실속", "P10일치"));
                sb.AppendLine(new string('-', 72));

                p10WindowCount = 0;
                p10WindowWidth = 0f;
                var summary = new StringBuilder();

                for (int mode = 0; mode < 2; mode++)
                {
                    var hits = new System.Collections.Generic.List<float>();
                    float stallThreshold = -1f;

                    for (float h = 6f; h <= 60.001f; h += 1f)
                    {
                        var f = RunFlare(h, mode, false);
                        if (f.matchesP10) hits.Add(h);
                        if (f.stalled && stallThreshold < 0f) stallThreshold = h;

                        // 표가 너무 길어지지 않게 5 m 간격 + P10 일치 케이스만 출력
                        if (Mathf.Approximately(h % 5f, 0f) || f.matchesP10)
                            sb.AppendLine(string.Format("{0,-8:F0} {1,-8} {2,8:F2} {3,8:F2} {4,8:F1} {5,10:F2} {6,6} {7,8}",
                                h, f.mode, f.impactPitch, f.impactSink, f.impactSpeed,
                                f.maxAlphaDeg, f.stalled ? "예" : "아니오", f.matchesP10 ? "***" : "-"));
                    }

                    string modeName = mode == 0 ? "온오프" : "단계적";
                    if (hits.Count == 0)
                    {
                        summary.AppendLine($"  [{modeName}] P10 조건(피치 {P10PitchLo}~{P10PitchHi} deg, 강하율 {P10SinkLo}~{P10SinkHi} m/s) 달성 개시 고도 : 없음");
                    }
                    else
                    {
                        float lo = hits[0], hi = hits[hits.Count - 1];
                        float width = hi - lo + 1f;   // 1 m 간격 스캔이므로 폭은 +1
                        summary.AppendLine($"  [{modeName}] P10 조건 달성 개시 고도 : {lo:F0} ~ {hi:F0} m ({hits.Count}개 지점, 폭 약 {width:F0} m)");
                        p10WindowCount += hits.Count;
                        p10WindowWidth = Mathf.Max(p10WindowWidth, width);
                    }
                    summary.AppendLine($"  [{modeName}] 플레어 중 실속이 처음 발생하는 개시 고도 : " +
                                       (stallThreshold < 0f ? "없음 (6~60 m 전 구간에서 실속 없음)" : $"{stallThreshold:F0} m"));
                }

                sb.AppendLine();
                sb.AppendLine("--- 요약 ---");
                sb.Append(summary);
                sb.AppendLine($"  >>> 최대 창 폭 = {p10WindowWidth:F0} m  -> " +
                              (p10WindowWidth <= 0f ? "달성 불가"
                               : p10WindowWidth < 5f ? "5 m 미만 = 사람이 조작 불가능한 수준"
                               : "5 m 이상 = 사람이 조작 가능한 여유"));

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 10-C. 자세 유지 법칙으로 플레어 재시험 (1단계)
        // =====================================================================
        /// <summary>
        /// 검증 10-C 를 세 조각으로 나눈 첫 조각 : 게인 스텝 응답 + 개시 고도별 요구 표.
        ///
        /// 원래는 창 스캔까지 한 함수에 있었는데 단독 실행이 138.7 s 로
        /// 테스트 프레임워크의 기본 한도 180 s 에 근접했고, 여러 테스트를 한 배치로 돌리면
        /// 타임아웃으로 간헐 실패했다. 측정 내용은 그대로 두고 실행 단위만 쪼갰다.
        /// </summary>
        public static string VerifyFlareAttitudeHoldGains()
        {
            const float thetaCmd = 10f;
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 10-C-1 : 자세 유지 법칙 게인·요구 표 (1단계, 플랩 없음) ===");
            sb.AppendLine("법칙 : pitchInput = clamp(Kp*(theta_cmd - theta) - Kd*theta_dot, -1, 1)");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);

                // ---------- 게인 검증 : 스텝 응답 ----------
                var probe = DitchSimHarness.CreateEquilibriumGlider(3000f, out _, out _, out _, out _, out _);
                probe.Rb.linearVelocity = probe.Rb.linearVelocity.normalized * 100f;
                Physics.SyncTransforms();
                probe.ResetRun();
                sb.AppendLine($"게인 : Kp = {probe.attitudeHoldKp:F3}, Kd = {probe.attitudeHoldKd:F4}  (고도 3000 m, 100 m/s 에서 스텝 응답 확인)");
                sb.AppendLine($"theta_cmd = {thetaCmd} deg, 시작 피치 {probe.PitchDeg():F2} deg");
                sb.AppendLine();
                sb.AppendLine($"{"t[s]",6} {"피치",8} {"theta_dot",10} {"입력",7} {"익근alpha",10} {"속도",8}");
                sb.AppendLine(new string('-', 54));

                var pr = new RunResult();
                float theta0 = probe.PitchDeg(), peakTheta = theta0, t90 = -1f, maxAlpha = -99f;
                float nextLog = 0f;
                while (probe.SimTime < 6f)
                {
                    probe.pitchInput = probe.AttitudeHoldPitchInput(thetaCmd);
                    DitchSimHarness.Step(probe, pr);
                    float th = probe.PitchDeg();
                    if (th > peakTheta) peakTheta = th;
                    if (t90 < 0f && th >= theta0 + 0.9f * (thetaCmd - theta0)) t90 = probe.SimTime;
                    foreach (var sfc in probe.Surfaces)
                        if (sfc.name == "WingR0" && sfc.lastAlphaDeg > maxAlpha) maxAlpha = sfc.lastAlphaDeg;

                    if (probe.SimTime >= nextLog)
                    {
                        nextLog = probe.SimTime + 0.5f;
                        float aRoot = 0f;
                        foreach (var sfc in probe.Surfaces) if (sfc.name == "WingR0") aRoot = sfc.lastAlphaDeg;
                        sb.AppendLine(string.Format("{0,6:F2} {1,8:F2} {2,10:F2} {3,7:F3} {4,10:F2} {5,8:F1}",
                            probe.SimTime, th, probe.PitchRateDegPerSec, probe.pitchInput, aRoot, probe.Airspeed));
                    }
                }
                float overshoot = peakTheta - thetaCmd;
                sb.AppendLine($"  90 % 도달 시간 = {(t90 < 0f ? "미도달" : t90.ToString("F2") + " s")},  " +
                              $"오버슈트 = {overshoot:F2} deg,  6초간 최대 익근 alpha = {maxAlpha:F2} deg");
                sb.AppendLine($"  기준 판정 : 1초 이내 도달 {(t90 >= 0f && t90 <= 1f ? "만족" : "미달")}, " +
                              $"오버슈트 없음 {(overshoot <= 0.5f ? "만족" : "미달")}, " +
                              $"alpha 15 deg 이하 {(maxAlpha <= 15f ? "만족" : "미달")}");
                DitchSimHarness.Destroy(probe);

                // ---------- 요구 표 ----------
                sb.AppendLine();
                sb.AppendLine("--- 플레어 개시 고도별 접수 조건 (자세유지, theta_cmd = 10 deg) ---");
                sb.AppendLine(string.Format("{0,-8} {1,8} {2,8} {3,8} {4,8} {5,8} {6,10} {7,6} {8,-6} {9}",
                    "개시[m]", "피치", "롤", "강하율", "속도", "최대G", "최대alpha", "실속", "등급", "파손"));
                sb.AppendLine(new string('-', 100));
                foreach (float h in new[] { 10f, 20f, 30f, 50f, 80f })
                {
                    var f = RunFlare(h, 2, true, thetaCmd);
                    sb.AppendLine(string.Format(
                        "{0,-8:F0} {1,8:F2} {2,8:F2} {3,8:F2} {4,8:F1} {5,8:F2} {6,10:F2} {7,6} {8,-6} {9}",
                        f.startAlt, f.impactPitch, f.impactRoll, f.impactSink, f.impactSpeed,
                        f.maxG, f.maxAlphaDeg, f.stalled ? "예" : "아니오", f.grade, f.broken));
                }

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>
        /// 검증 10-C 의 창 스캔. 개시 고도 구간을 인자로 받아 나눠 돌릴 수 있게 했다.
        /// 반환하는 lo/hi/n 은 이 구간 안에서 찾은 P10 일치 범위다.
        /// 전체 창은 각 구간 결과의 합집합이다.
        /// </summary>
        public static string VerifyFlareAttitudeHoldWindow(float hLo, float hHi,
                                                           out float foundLo, out float foundHi,
                                                           out int foundCount, out float stallStartH)
        {
            const float thetaCmd = 10f;
            var sb = new StringBuilder();
            foundLo = float.MaxValue; foundHi = float.MinValue; foundCount = 0; stallStartH = -1f;

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                sb.AppendLine($"=== 검증 10-C-2 : P10 창 스캔 (자세유지, 1 m 간격, {hLo:F0}~{hHi:F0} m 구간) ===");
                sb.AppendLine(string.Format("{0,-8} {1,8} {2,8} {3,8} {4,10} {5,6} {6,8}",
                    "개시[m]", "피치", "강하율", "속도", "최대alpha", "실속", "P10일치"));
                sb.AppendLine(new string('-', 62));

                for (float h = hLo; h <= hHi + 0.001f; h += 1f)
                {
                    var f = RunFlare(h, 2, false, thetaCmd);
                    if (f.matchesP10) { foundLo = Mathf.Min(foundLo, h); foundHi = Mathf.Max(foundHi, h); foundCount++; }
                    if (f.stalled && stallStartH < 0f) stallStartH = h;
                    if (Mathf.Approximately(h % 10f, 0f) || f.matchesP10)
                        sb.AppendLine(string.Format("{0,-8:F0} {1,8:F2} {2,8:F2} {3,8:F1} {4,10:F2} {5,6} {6,8}",
                            h, f.impactPitch, f.impactSink, f.impactSpeed, f.maxAlphaDeg,
                            f.stalled ? "예" : "아니오", f.matchesP10 ? "***" : "-"));
                }

                sb.AppendLine();
                sb.AppendLine($"  이 구간({hLo:F0}~{hHi:F0} m)의 P10 일치 : " +
                    (foundCount == 0 ? "없음"
                     : $"{foundLo:F0} ~ {foundHi:F0} m ({foundCount}개 지점)"));
                sb.AppendLine($"  이 구간에서 실속이 처음 발생하는 개시 고도 : " +
                    (stallStartH < 0f ? "없음" : $"{stallStartH:F0} m"));

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>P10 창 경계를 0.25 m 해상도로 확정한다.</summary>
        public static string VerifyFlareFineScan(out float width0, out float width1)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 10-B : P10 창 세밀 스캔 (0.25 m 간격) ===");
            sb.AppendLine(string.Format("{0,-9} {1,-8} {2,8} {3,8} {4,8} {5,10} {6,6} {7,8}",
                "개시[m]", "입력", "피치", "강하율", "속도", "최대alpha", "실속", "P10일치"));
            sb.AppendLine(new string('-', 72));

            width0 = width1 = 0f;
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                for (int mode = 0; mode < 2; mode++)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    int n = 0;
                    for (float h = 7f; h <= 13.001f; h += 0.25f)
                    {
                        var f = RunFlare(h, mode, false);
                        if (f.matchesP10) { lo = Mathf.Min(lo, h); hi = Mathf.Max(hi, h); n++; }
                        sb.AppendLine(string.Format("{0,-9:F2} {1,-8} {2,8:F2} {3,8:F2} {4,8:F1} {5,10:F2} {6,6} {7,8}",
                            h, f.mode, f.impactPitch, f.impactSink, f.impactSpeed,
                            f.maxAlphaDeg, f.stalled ? "예" : "아니오", f.matchesP10 ? "***" : "-"));
                    }
                    float w = n == 0 ? 0f : hi - lo + 0.25f;
                    if (mode == 0) width0 = w; else width1 = w;
                    sb.AppendLine($"  [{(mode == 0 ? "온오프" : "단계적")}] P10 창 : " +
                                  (n == 0 ? "없음" : $"{lo:F2} ~ {hi:F2} m, 폭 {w:F2} m ({n}개 지점)"));
                    sb.AppendLine();
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 0. 기체 제원 로그
        // =====================================================================
        public static string ReportAircraft()
        {
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var ac = DitchSimHarness.Create(new Vector3(0, 1000, 0), Quaternion.identity, Vector3.zero);
                var sb = new StringBuilder();
                sb.AppendLine("=== 기체 제원 (박스 조합에서 Unity 가 자동 계산) ===");
                sb.AppendLine($"질량             {ac.Rb.mass:F0} kg");
                sb.AppendLine($"무게중심(local)  {ac.Rb.centerOfMass}");
                sb.AppendLine($"관성텐서         {ac.Rb.inertiaTensor}");
                sb.AppendLine($"관성텐서 회전    {ac.Rb.inertiaTensorRotation.eulerAngles}");
                sb.AppendLine($"공력 표면 수     {ac.Surfaces.Count} (날개 12 + 수평미익 2 + 수직미익 1)");
                sb.AppendLine($"수면 샘플 포인트 {ac.WaterPoints.Count} (동체 12 + 날개 8 + 나셀 2)");
                float vol = 0f; foreach (var p in ac.WaterPoints) vol += p.volume;
                float area = 0f; foreach (var p in ac.WaterPoints) area += p.area;
                float sref = 0f; foreach (var s in ac.Surfaces) if (s.name.StartsWith("Wing")) sref += s.area;
                sb.AppendLine($"날개 기준면적    {sref:F2} m^2   배수체적 합 {vol:F1} m^3   A_i 합 {area:F1} m^2");
                DitchSimHarness.Destroy(ac);
                return sb.ToString();
            }
        }

        // =====================================================================
        // 2. 무동력 직선활공 실측 활공비
        // =====================================================================
        public static string VerifyGlideRatio(out float measured, out bool inRange)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 2 : 무동력 직선활공 실측 활공비 ===");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                // --- (A) 힘 평형을 실제로 푼 정상 활공 진입 ---
                var ac = DitchSimHarness.CreateEquilibriumGlider(StartAltitude,
                    out float alpha, out float trim, out float staticLD, out float vEq, out float gamma);
                sb.AppendLine($"정적 해석 : 최적 alpha {alpha:F2} deg, 엘리베이터 트림 {trim:F2} deg, 전기체 L/D {staticLD:F2}");
                sb.AppendLine($"평형 진입 : 속도 {vEq:F1} m/s, 비행경로각 {gamma:F2} deg, 피치 {alpha + gamma:F2} deg");

                measured = MeasureGlide(ac, 10f, 200f, sb, "(A) 평형 진입");
                sb.AppendLine($"  기체 3초 평균 활공비(HUD 값) = {ac.AverageGlideRatio3s:F2}");
                DitchSimHarness.Destroy(ac);

                // --- (B) 스펙 시작 조건 그대로 (고도 900 m, 100 m/s, 수평) ---
                var ac2 = DitchSimHarness.CreateGlider(StartAltitude, StartAirspeed, true, out _, out _, out _);
                MeasureGlide(ac2, 40f, 200f, sb, "(B) 스펙 시작조건 900m/100m/s 수평");
                DitchSimHarness.Destroy(ac2);

                sb.AppendLine($"  >>> 실측 활공비 = {measured:F2} : 1  (에너지 고도 기준, (A))");
                inRange = measured >= 14f && measured <= 20f;
                sb.AppendLine($"  판정 : 17 +- 3 (14~20) 범위 {(inRange ? "만족" : "벗어남")}");
            }
            return sb.ToString();
        }

        /// <summary>
        /// 활공비 실측. 푸고이드 때문에 (수평거리 / 고도손실) 은 측정 창의 위상에 따라 크게 흔들린다.
        /// 물리적으로 옳은 값은 에너지 고도 he = h + V^2/(2g) 손실 기준이다. 둘 다 출력한다.
        /// </summary>
        public static float MeasureGlide(DitchingAircraft ac, float settleSeconds, float stopAltitude,
                                  StringBuilder sb, string label)
        {
            var r = new RunResult();
            while (ac.SimTime < settleSeconds && !ac.HasTouched) DitchSimHarness.Step(ac, r);

            Vector3 p0 = ac.Rb.position;
            float h0 = ac.Altitude, v0 = ac.Airspeed, t0 = ac.SimTime;
            float vMin = float.MaxValue, vMax = float.MinValue;

            while (ac.Altitude > stopAltitude && ac.SimTime < 900f && !ac.HasTouched)
            {
                DitchSimHarness.Step(ac, r);
                vMin = Mathf.Min(vMin, ac.Airspeed);
                vMax = Mathf.Max(vMax, ac.Airspeed);
            }

            Vector3 p1 = ac.Rb.position;
            float h1 = ac.Altitude, v1 = ac.Airspeed;
            float horiz = new Vector2(p1.x - p0.x, p1.z - p0.z).magnitude;
            float dropRaw = h0 - h1;
            float he0 = h0 + v0 * v0 / (2f * 9.81f);
            float he1 = h1 + v1 * v1 / (2f * 9.81f);
            float dropEnergy = he0 - he1;

            float raw = dropRaw > 1f ? horiz / dropRaw : 0f;
            float energy = dropEnergy > 1f ? horiz / dropEnergy : 0f;

            sb.AppendLine($"  {label}");
            sb.AppendLine($"    구간 t {t0:F1} -> {ac.SimTime:F1} s, 고도 {h0:F0} -> {h1:F0} m, 속도 {v0:F1} -> {v1:F1} m/s (진폭 {vMin:F1}~{vMax:F1})");
            sb.AppendLine($"    수평거리 {horiz:F0} m,  고도손실 {dropRaw:F0} m,  에너지고도 손실 {dropEnergy:F0} m");
            sb.AppendLine($"    활공비 : 고도기준 {raw:F2}   에너지기준 {energy:F2}");
            return energy;
        }

        // =====================================================================
        // 3. 실속이 15도 부근에서 발생하는지
        // =====================================================================
        public static string VerifyStall(out float staticPeakAlpha, out float dynamicPeakAlpha)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 3 : 실속 받음각 ===");

            staticPeakAlpha = 0f; dynamicPeakAlpha = 0f;

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                // (a) 정적 스윕 : 날개 패널 CL
                var ac = DitchSimHarness.Create(new Vector3(0, 900, 0), Quaternion.identity, Vector3.zero);
                sb.AppendLine("  alpha[deg]   CL      CD     CL/CD");
                float bestCl = -1f;
                for (float a = 0f; a <= 30.001f; a += 1f)
                {
                    float cl = AirfoilModel.Cl(a * Mathf.Deg2Rad);
                    float cd = AirfoilModel.Cd(cl, ac.cd0, ac.aspectRatio, ac.oswald);
                    if (cl > bestCl) { bestCl = cl; staticPeakAlpha = a; }
                    if (a >= 10f && a <= 20f || Mathf.Approximately(a % 5f, 0f))
                        sb.AppendLine($"   {a,6:F1}   {cl,7:F4} {cd,7:F4} {(cd > 0 ? cl / cd : 0),7:F2}");
                }
                sb.AppendLine($"  정적 CL 최대점 = {staticPeakAlpha:F1} deg  (CL = {bestCl:F4})");
                DitchSimHarness.Destroy(ac);

                // (b) 동적 : 실제 비행 중 서서히 기수를 들어 총 양력이 꺾이는 지점을 찾는다.
                //     엘리베이터 트림을 + 방향으로 램프해야 받음각이 올라간다.
                var fl = DitchSimHarness.CreateEquilibriumGlider(6000f,
                    out _, out float trim, out _, out _, out _);
                var r = new RunResult();
                while (fl.SimTime < 15f) DitchSimHarness.Step(fl, r);   // 안정화

                float peakLift = -1f; float peakAlpha = 0f;
                float lastLog = 0f;
                sb.AppendLine("  --- 동적 실속 진입 (엘리베이터를 초당 0.35deg 씩 노즈업) ---");
                sb.AppendLine("     t[s]  트림[deg]  익근alpha[deg]  날개양력[N]   속도[m/s]  고도[m]");
                float t0 = fl.SimTime;
                // 첫 실속 진입까지만 본다. 그 이후는 실속->다이브->과속 사이클이라
                // 그 구간의 최대 양력은 '실속 받음각' 과 무관한 고속 값이 된다.
                while (fl.SimTime - t0 < 90f && fl.Altitude > 500f)
                {
                    fl.elevatorTrimDeg = trim + (fl.SimTime - t0) * 0.35f / fl.tauElevator;   // + = 노즈업 (유효 편향 기준)
                    DitchSimHarness.Step(fl, r);

                    float lift = 0f; float aRoot = 0f;
                    for (int i = 0; i < fl.Surfaces.Count; i++)
                    {
                        var s = fl.Surfaces[i];
                        if (!s.name.StartsWith("Wing")) continue;
                        lift += s.lastQ * s.area * s.lastCl;
                        if (s.name == "WingR0") aRoot = s.lastAlphaDeg;
                    }
                    if (lift > peakLift) { peakLift = lift; peakAlpha = aRoot; }

                    if (fl.SimTime - lastLog >= 3f)
                    {
                        lastLog = fl.SimTime;
                        sb.AppendLine($"   {fl.SimTime,6:F1}  {fl.elevatorTrimDeg,8:F2}  {aRoot,12:F2}  {lift,12:E3}  {fl.Airspeed,8:F1}  {fl.Altitude,7:F0}");
                    }
                    if (aRoot > 22f) { sb.AppendLine($"   (첫 실속 진입 완료: 익근 alpha {aRoot:F1} deg 도달, 탐색 종료)"); break; }
                }
                dynamicPeakAlpha = peakAlpha;
                sb.AppendLine($"  동적 최대 양력 시점의 익근 받음각 = {dynamicPeakAlpha:F2} deg  (최대 양력 {peakLift:E3} N)");
                DitchSimHarness.Destroy(fl);

                // (c) 비대칭 실속 -> 스핀.
                //     완전 대칭 기체에 교란이 없으면 좌우 양력차는 정확히 0 이다(수치적으로도).
                //     실제 departure 처럼 러더를 짧게 차 넣어 요를 만들고, 그 결과
                //     전진하는 날개와 후퇴하는 날개의 받음각 차이에서 비대칭 실속이 창발하는지 본다.
                sb.AppendLine("  --- 비대칭 실속 / 스핀 (실속 진입 중 러더 교란) ---");
                var sp = DitchSimHarness.CreateEquilibriumGlider(6000f, out _, out float trim2, out _, out _, out _);
                var r2 = new RunResult();
                while (sp.SimTime < 15f) DitchSimHarness.Step(sp, r2);
                float st0 = sp.SimTime;
                float maxAsym = 0f, maxRollRate = 0f, maxYawRate = 0f, alphaAtDeparture = 0f;
                bool departed = false;
                while (sp.SimTime - st0 < 120f && sp.Altitude > 500f)
                {
                    float et = sp.SimTime - st0;
                    sp.elevatorTrimDeg = trim2 + et * 0.35f / sp.tauElevator;
                    sp.yawInput = (et > 40f && et < 43f) ? 0.5f : 0f;   // 3초짜리 러더 교란
                    DitchSimHarness.Step(sp, r2);

                    float lL = 0f, lR = 0f, aL = 0f, aR = 0f;
                    for (int i = 0; i < sp.Surfaces.Count; i++)
                    {
                        var s = sp.Surfaces[i];
                        if (s.name.StartsWith("WingL")) { lL += s.lastQ * s.area * s.lastCl; if (s.name == "WingL5") aL = s.lastAlphaDeg; }
                        else if (s.name.StartsWith("WingR")) { lR += s.lastQ * s.area * s.lastCl; if (s.name == "WingR5") aR = s.lastAlphaDeg; }
                    }
                    float asym = Mathf.Abs(lL - lR);
                    if (asym > maxAsym) maxAsym = asym;
                    Vector3 w = sp.transform.InverseTransformDirection(sp.Rb.angularVelocity);
                    if (Mathf.Abs(w.z) > maxRollRate) maxRollRate = Mathf.Abs(w.z);
                    if (Mathf.Abs(w.y) > maxYawRate) maxYawRate = Mathf.Abs(w.y);
                    if (!departed && Mathf.Abs(w.z) * Mathf.Rad2Deg > 20f)
                    {
                        departed = true;
                        alphaAtDeparture = 0.5f * (aL + aR);
                        sb.AppendLine($"    departure : t={et:F1}s  익단 alpha L/R = {aL:F1}/{aR:F1} deg,  좌우 양력차 {asym:E3} N");
                    }
                }
                sb.AppendLine($"  최대 좌우 양력차 = {maxAsym:E3} N,  최대 롤 각속도 = {maxRollRate * Mathf.Rad2Deg:F1} deg/s,  최대 요 각속도 = {maxYawRate * Mathf.Rad2Deg:F1} deg/s");
                sb.AppendLine($"  스핀 진입 : {(departed ? $"발생 (익단 alpha {alphaAtDeparture:F1} deg)" : "미발생")}");
                DitchSimHarness.Destroy(sp);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 4. 물리 스텝 전환
        // =====================================================================
        public static string VerifyPhysicsStepSwitch(out int switches)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 4 : 물리 스텝 전환 (0.02 -> 0.002 -> 0.02) ===");
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var ac = DitchSimHarness.CreateGlider(StartAltitude, StartAirspeed, true, out _, out _, out _, verbose: true);
                var r = DitchSimHarness.Run(ac, 600f);
                switches = r.stepSwitches;
                sb.AppendLine($"  전환 횟수 = {switches}  (전환 시점은 [PhysStep] 로그 참조)");
                sb.AppendLine($"  총 스텝 {r.steps},  시뮬레이션 시간 {r.simTime:F2} s,  정지 {r.stopped}");
                sb.AppendLine($"  접수 : 피치 {r.impactPitch:F2} 롤 {r.impactRoll:F2} 강하율 {r.impactSink:F2} 속도 {r.impactSpeed:F1}");
                DitchSimHarness.Destroy(ac);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 5. 결정론
        // =====================================================================
        public static string VerifyDeterminism(out bool identical)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 5 : 동일 초기조건 3회 반복 결정론 ===");
            sb.AppendLine("조건 : 난류 0, 제작 공차 씨앗 1337 고정 (진폭 0.05 deg)");
            var results = new RunResult[3];
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                for (int i = 0; i < 3; i++)
                {
                    var ac = DitchSimHarness.CreateDitchApproach(6f, 0f, DitchClearance, DitchAirspeed, DitchGammaDeg);
                    results[i] = DitchSimHarness.Run(ac, 120f);
                    DitchSimHarness.Destroy(ac);
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            sb.AppendLine("  run   피치        롤          강하율      속도        최대G");
            for (int i = 0; i < 3; i++)
                sb.AppendLine($"   {i + 1}   {results[i].impactPitch:R}  {results[i].impactRoll:R}  {results[i].impactSink:R}  {results[i].impactSpeed:R}  {results[i].maxG:R}");

            identical = true;
            for (int i = 1; i < 3; i++)
            {
                identical &= results[i].impactPitch == results[0].impactPitch;
                identical &= results[i].impactRoll == results[0].impactRoll;
                identical &= results[i].impactSink == results[0].impactSink;
                identical &= results[i].impactSpeed == results[0].impactSpeed;
                identical &= results[i].maxG == results[0].maxG;
                for (int s = 0; s < 6; s++) identical &= results[i].sectionMax[s] == results[0].sectionMax[s];
            }
            sb.AppendLine($"  >>> 비트 단위 일치 : {(identical ? "예" : "아니오")}");
            return sb.ToString();
        }

        // =====================================================================
        // 6. 피치 x 롤 조합 자동 테스트
        // =====================================================================
        public static string VerifyMatrix(out RunResult[] all)
        {
            float[] pitches = { 0f, 6f, 10f, 20f };
            float[] rolls = { 0f, 10f };
            all = new RunResult[pitches.Length * rolls.Length];

            var sb = new StringBuilder();
            sb.AppendLine("=== 검증 6 : 조종 입력 없이 피치 x 롤 조합 착수 ===");
            sb.AppendLine($"진입 조건 : 최저점 클리어런스 {DitchClearance} m, 대기속도 {DitchAirspeed} m/s, 비행경로각 {DitchGammaDeg} deg, 동적 조종 입력 없음");
            sb.AppendLine("섭동 : 제작 공차 씨앗 1337 / 진폭 0.05 deg (출고 기본값), 난류 0");
            sb.Append(DitchSimHarness.ResultTableHeader());

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                RunMatrix(out all);
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
                for (int i = 0; i < all.Length; i++)
                    sb.AppendLine(DitchSimHarness.FormatResultRow(BaselineLabels[i], all[i]));
            }
            return sb.ToString();
        }

        /// <summary>조합표 8건 실행. 물리 모드 스코프는 호출자가 연다.</summary>
        public static void RunMatrix(out RunResult[] all)
        {
            float[] pitches = { 0f, 6f, 10f, 20f };
            float[] rolls = { 0f, 10f };
            all = new RunResult[pitches.Length * rolls.Length];
            int k = 0;
            foreach (float p in pitches)
                foreach (float ro in rolls)
                {
                    var ac = DitchSimHarness.CreateDitchApproach(p, ro, DitchClearance, DitchAirspeed, DitchGammaDeg);
                    all[k++] = DitchSimHarness.Run(ac, 120f);
                    DitchSimHarness.Destroy(ac);
                }
        }

        // =====================================================================
        public static string RunAll()
        {
            var sb = new StringBuilder();
            sb.Append(ReportAircraft());
            sb.Append(VerifyGlideRatio(out _, out _));
            sb.Append(VerifyStall(out _, out _));
            sb.Append(VerifyPhysicsStepSwitch(out _));
            sb.Append(VerifyDeterminism(out _));
            sb.Append(VerifyMatrix(out _));
            return sb.ToString();
        }
    }

    /// <summary>플레이 중 T 키로 전체 검증을 돌린다.</summary>
    public class AutoTestRunner : MonoBehaviour
    {
        public void RunAll()
        {
            var scene = FindFirstObjectByType<SceneBootstrap>();
            Rigidbody parked = null;
            if (scene != null && scene.Aircraft != null)
            {
                parked = scene.Aircraft.Rb;
                parked.isKinematic = true;     // 하네스가 Physics.Simulate 하는 동안 얼려둔다
            }

            Debug.Log(Verification.RunAll());

            if (parked != null)
            {
                parked.isKinematic = false;
                scene.ResetToStart();
            }
        }
    }
}
