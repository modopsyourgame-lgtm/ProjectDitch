using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// Dubins 경로로 도달성을 측정하고 보고한다.
    /// 비행 시뮬레이션이 아니라 해석적 계산이다 —
    /// 여기서 나오는 값은 '어떻게 조종해도 이보다 나을 수 없는' 기하학적 상한이다.
    /// </summary>
    public static class DubinsVerification
    {
        public static readonly float[] Banks = { 20f, 25f, 30f, 35f, 40f, 45f, 50f };
        static readonly float[] Ds = { 3000f, 3500f, 4000f, 4630f, 5000f, 5330f, 5500f, 6000f };

        /// <summary>
        /// 활공 극선에서 최적 L/D 와 최적 활공속도를 뽑는다.
        /// 기체는 시나리오가 지정한 spec 으로 만든다 (허드슨 = A320Spec.Create() 이므로 spec 인자가 없던 때와 같은 객체).
        /// 최적 활공속도는 시작 고도의 공기밀도에서 계산된 진대기속도다.
        /// </summary>
        public static void Probe(ScenarioDefinition def, out float bestLD, out float bestSpeed)
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            var ac = DitchSimHarness.Create(def.StartPositionWorld, def.StartRotation, def.StartAirVelocityWorld,
                                            def.AircraftOrDefault);
            ac.EnsureGlidePolar();
            bestLD = ac.BestGlideLD;
            bestSpeed = ac.BestGlideSpeed();
            DitchSimHarness.Destroy(ac);
            DitchSimHarness.SetPerturbation(1337, 0f, 0f);
        }

        // =====================================================================
        // 자체 검증
        // =====================================================================
        public static string VerifyDubinsSelfTest(out bool pass)
        {
            pass = DubinsReachability.SelfTest(out string rep);
            return rep;
        }

        // =====================================================================
        // 본 측정 : 뱅크 훑기
        // =====================================================================
        public static string VerifyDubinsReachability(out Dictionary<string, float> groupBest)
            => VerifyDubinsReachability(HudsonScenario.Create(), out groupBest, out _);

        /// <summary>
        /// 시나리오를 지정해 돌리는 판. 허드슨 판은 이것을 HudsonScenario.Create() 로 부른다 (계산 순서 동일).
        /// bestPerDirection 은 착륙 방향별 최적 뱅크 결과 (표 2 의 행) — 다른 검증이 재해석에 쓴다.
        /// </summary>
        public static string VerifyDubinsReachability(ScenarioDefinition def, out Dictionary<string, float> groupBest,
                                                      out List<DubinsMargin> bestPerDirection, bool useMaximumBank = false)
        {
            var sb = new StringBuilder();
            groupBest = new Dictionary<string, float>();
            bestPerDirection = new List<DubinsMargin>();

            sb.AppendLine("=== Dubins 경로 기반 도달성 (기하학적 상한) ===");
            sb.AppendLine(useMaximumBank ? "  최대뱅크 판정 (과거 기준)" : "  계획뱅크 판정 (현재 기준)");
            sb.AppendLine($"  시나리오 : {def.displayName}  /  기체 : {def.AircraftOrDefault.displayName}");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                Probe(def, out float bestLD, out float bestSpeed);
                float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);

                sb.AppendLine($"  최적 L/D = {bestLD:F2},  최적 활공속도 = {bestSpeed:F1} m/s");
                sb.AppendLine($"  시작 : ({def.startPositionXZ.x:F0}, {def.startPositionXZ.y:F0}) m, " +
                              $"고도 {def.startAltitudeM:F0} m, 속도 {def.startAirspeedMps:F0} m/s, 방위 {def.startHeadingDeg:F0} deg");
                sb.AppendLine($"  쓸 수 있는 에너지 고도 h_e = {def.startAltitudeM:F0} + " +
                              $"({def.startAirspeedMps:F0}^2 - {bestSpeed:F1}^2)/(2g) = {he:F1} m");
                sb.AppendLine($"  FAF 거리 D = {def.finalApproachFixDistanceM:F0} m  " +
                              $"(활주로만 해당. FAF 필요 고도 = D/{bestLD:F2} = {def.finalApproachFixDistanceM / bestLD:F1} m)");
                sb.AppendLine();

                sb.AppendLine("  선회 강하 배율 유도 (상수가 아니라 뱅크각의 함수):");
                sb.AppendLine("    선회 시 하중배수  n = 1/cos(phi)");
                sb.AppendLine("    같은 속도에서 필요 양력이 n 배 -> CL_n = n CL_1");
                sb.AppendLine("    CD_n = CD0 + k CL_n^2 = CD0 + k n^2 CL_1^2");
                sb.AppendLine("    최적 활공점에서는 유해항력 = 유도항력, 즉 CD0 = k CL_1^2");
                sb.AppendLine("    => CD_n / CD_1 = (1 + n^2) CD0 / (2 CD0) = (1 + n^2)/2");
                sb.AppendLine("    강하율 w = D V / W 이므로 경로 1 m 당 소모 고도도 같은 비율로 커진다.");
                sb.AppendLine("    소모 고도 = (직선길이 + 선회길이 x (1+n^2)/2) / (L/D)_best");
                sb.AppendLine("    phi = 0 -> n = 1 -> 배율 1 로 정확히 수렴한다.");
                sb.AppendLine();
                sb.Append("    뱅크별 : ");
                float EffectiveBank(float cap) => useMaximumBank ? cap : GlideAutopilot.PlanningBankDeg(cap);
                foreach (float cap in Banks)
                {
                    float b = EffectiveBank(cap);
                    sb.Append($"{b:F2}deg n={1f / Mathf.Cos(b * Mathf.Deg2Rad):F3} x{DubinsPath.TurnSinkMultiplier(b):F3}  ");
                }
                sb.AppendLine();
                sb.Append("    선회반경 R = V^2/(g tan phi) : ");
                foreach (float cap in Banks)
                    sb.Append($"{EffectiveBank(cap):F2}deg {DubinsPath.TurnRadius(bestSpeed, EffectiveBank(cap)):F0}m  ");
                sb.AppendLine();
                sb.AppendLine();

                // ---- 표 1 : 뱅크별 여유 ----
                sb.AppendLine("  [표 1] 착륙 방향별 고도 여유 [m] (양수 = 기하학적으로 도달 가능)");
                sb.Append(string.Format("  {0,-16} {1,-8}", "후보지", "방향"));
                foreach (float cap in Banks) sb.Append(string.Format(" {0,8}", $"{EffectiveBank(cap):F2}°"));
                sb.AppendLine(string.Format(" {0,8} {1,8}", "최적뱅크", "최대여유"));
                sb.AppendLine("  " + new string('-', 16 + 9 + Banks.Length * 9 + 18));

                var bestPerCandidate = new List<DubinsMargin>();

                foreach (var site in def.LandingSites)
                {
                    // 방향 개수를 먼저 확인하려고 첫 뱅크로 한 번 돌린다.
                    var probe0 = DubinsReachability.EvaluateSite(def, site, def.startPositionXZ,
                        def.startHeadingDeg, he, bestLD, bestSpeed, Banks[0], useMaximumBank: useMaximumBank);

                    for (int dir = 0; dir < probe0.Count; dir++)
                    {
                        var row = new List<DubinsMargin>();
                        foreach (float b in Banks)
                        {
                            var all = DubinsReachability.EvaluateSite(def, site, def.startPositionXZ,
                                def.startHeadingDeg, he, bestLD, bestSpeed, b, useMaximumBank: useMaximumBank);
                            row.Add(dir < all.Count ? all[dir] : new DubinsMargin { marginM = float.NaN });
                        }

                        int bi = 0;
                        for (int i = 1; i < row.Count; i++)
                            if (row[i].valid && (!row[bi].valid || row[i].marginM > row[bi].marginM)) bi = i;

                        sb.Append(string.Format("  {0,-16} {1,-8}", probe0[dir].siteName, probe0[dir].dirLabel));
                        foreach (var m in row)
                            sb.Append(string.Format(" {0,8}", m.valid ? $"{m.marginM:+0;-0}" : "  --"));
                        sb.AppendLine(string.Format(" {0,8} {1,8}",
                            $"{EffectiveBank(Banks[bi]):F2}°", row[bi].valid ? $"{row[bi].marginM:+0;-0}" : "--"));

                        bestPerCandidate.Add(row[bi]);
                    }
                }
                sb.AppendLine();

                // ---- 표 2 : 최적 뱅크에서의 경로 상세 ----
                sb.AppendLine("  [표 2] 최적 뱅크에서의 Dubins 경로 상세");
                sb.AppendLine(string.Format("  {0,-16} {1,-8} {2,6} {3,7} {4,5} {5,9} {6,9} {7,9} {8,7} {9,9} {10,8} {11,8}",
                    "후보지", "방향", "뱅크", "R[m]", "형식", "경로[m]", "선회[m]", "직선[m]", "선회%", "소모[m]", "FAF[m]", "여유[m]"));
                sb.AppendLine("  " + new string('-', 118));
                foreach (var m in bestPerCandidate)
                {
                    if (!m.valid) { sb.AppendLine($"  {m.siteName,-16} {m.dirLabel,-8}  (해 없음)"); continue; }
                    sb.AppendLine(string.Format(
                        "  {0,-16} {1,-8} {2,6} {3,7:F0} {4,5} {5,9:F0} {6,9:F0} {7,9:F0} {8,6:F1}% {9,9:F0} {10,8:F0} {11,8}",
                        m.siteName, m.dirLabel, $"{m.bankDeg:F0}deg", m.radiusM, m.type,
                        m.pathLengthM, m.turnLengthM, m.straightLengthM, m.TurnFraction * 100f,
                        m.altCostM, m.fafRequiredM, $"{m.marginM:+0;-0}"));

                    string g = m.group;
                    if (!groupBest.ContainsKey(g) || m.marginM > groupBest[g]) groupBest[g] = m.marginM;
                }
                sb.AppendLine();
                bestPerDirection.AddRange(bestPerCandidate);

                // ---- 표 3 : 공항 대표값 ----
                sb.AppendLine("  [표 3] 공항 대표값 (그 공항의 착륙 방향 중 가장 유리한 것)");
                foreach (var kv in groupBest)
                    sb.AppendLine($"    {kv.Key,-12} 여유 {kv.Value,+8:F0} m   " +
                                  (kv.Value >= 0f ? "도달 가능" : "기하학적으로 불가능"));

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // Dubins 기준 결정 지연 허용치
        //
        // 지금까지의 여유는 t = 0 에 즉시 선회를 시작했을 때의 상한이었다.
        // 여기서는 엔진 정지 후 N 초간 조종 입력 없이 트림 활공한 뒤 선회를 개시한다.
        // N 초 시점의 위치·기수·고도·속도를 Dubins 의 시작 자세로 삼는다.
        //
        // 지연 구간의 궤적은 N 에 의존하지 않으므로 물리는 한 번만 돌리고
        // 매 초 상태를 표본한다. N 마다 다시 날리는 것과 결과가 같고 훨씬 싸다.
        // =====================================================================
        public static string VerifyDubinsDecisionDelay() => VerifyDubinsDecisionDelay(out _);

        /// <summary>황금값 검증이 라과디아 부호 교차 시각을 읽을 수 있게 돌려준다.</summary>
        /// <summary>지연 스캔 결과. 물리는 한 번 돌리고 매 초 표본마다 FAF 기준과 느슨한 기준(D = 0) 두 벌의 Dubins 여유를 담는다.</summary>
        public sealed class DelayScan
        {
            public AircraftSpec aircraftSpec;
            public float bestLD, bestSpeed;
            public readonly List<string> labels = new List<string>();
            public readonly List<string> groups = new List<string>();
            public readonly List<int> tN = new List<int>();
            public readonly List<Vector2> tPos = new List<Vector2>();
            public readonly List<float> tTrack = new List<float>(), tNose = new List<float>(), tAlt = new List<float>(), tSpd = new List<float>(), tHe = new List<float>();
            /// <summary>FAF 기준 (시나리오 D) 여유 [m], 표본 x 착륙 방향.</summary>
            public readonly List<float[]> margins = new List<float[]>();
            public readonly List<float[]> bankAt = new List<float[]>();
            public readonly List<DubinsType[]> typeAt = new List<DubinsType[]>();
            /// <summary>느슨한 기준 (D = 0 : 진입단에 활주로 방위로 도달, 잔여 고도 0 이상) 여유 [m].</summary>
            public readonly List<float[]> marginsLoose = new List<float[]>();
            public readonly List<float[]> bankAtLoose = new List<float[]>();
            public readonly List<string> groupNames = new List<string>();
            public bool cappedAtMaxN;   // 느슨한 기준 대표값이 MaxN 까지 음수가 되지 않았다

            public Dictionary<string, List<float>> Series(bool loose)
            {
                var d = new Dictionary<string, List<float>>();
                foreach (var g in groupNames) d[g] = new List<float>();
                var src = loose ? marginsLoose : margins;
                for (int i = 0; i < tN.Count; i++)
                {
                    var gm = GroupMax(src[i], groups);
                    foreach (var g in groupNames) d[g].Add(gm.TryGetValue(g, out var x) ? x : float.NaN);
                }
                return d;
            }

            /// <summary>선형 보간한 부호 교차 시각 [s]. 첫 표본부터 음수면 0, 끝까지 양수면 NaN.</summary>
            public static float CrossSec(List<float> v, List<int> tN)
            {
                if (v.Count == 0) return float.NaN;
                if (v[0] < 0f) return 0f;
                for (int i = 1; i < v.Count; i++)
                    if (v[i - 1] >= 0f && v[i] < 0f) return tN[i - 1] + v[i - 1] / (v[i - 1] - v[i]);
                return float.NaN;
            }
        }

        /// <summary>착륙 방향별로 뱅크를 훑어 최선 여유를 고른다 (모든 후보지, 표시 순서). fafOverride : -1 = 시나리오 FAF, 0 = 느슨한 기준.</summary>
        static void BestPerDirection(ScenarioDefinition def, List<TerrainPolygon> sites, Vector2 xz, float track,
                                     float he, float bestLD, float bestSpeed, float fafOverride,
                                     float[] mrow, float[] brow, DubinsType[] trow, bool useMaximumBank = false)
        {
            int col = 0;
            foreach (var s in sites)
            {
                var bestPer = new List<DubinsMargin>();
                foreach (float b in Banks)
                {
                    var all = DubinsReachability.EvaluateSite(def, s, xz, track, he, bestLD, bestSpeed, b, fafOverride,
                        useMaximumBank: useMaximumBank);
                    for (int i = 0; i < all.Count; i++)
                    {
                        while (bestPer.Count <= i)
                            bestPer.Add(new DubinsMargin { marginM = float.NegativeInfinity });
                        if (all[i].valid && all[i].marginM > bestPer[i].marginM) bestPer[i] = all[i];
                    }
                }
                foreach (var m in bestPer)
                {
                    if (col >= mrow.Length) break;
                    mrow[col] = m.valid ? m.marginM : float.NaN;
                    if (brow != null) brow[col] = m.bankDeg;
                    if (trow != null) trow[col] = m.type;
                    col++;
                }
            }
        }

        /// <summary>
        /// 엔진 정지 후 N 초간 조종 입력 없이 트림 활공한 뒤 선회를 개시한다고 보고, N 초 시점마다 Dubins 여유를 계산한다.
        /// 물리는 한 번만 돌린다 (지연 구간 궤적은 N 과 무관). 시나리오의 시작 상태(고도·속도·피치·기수)를 그대로 쓴다.
        /// 종료 : FAF 기준·느슨한 기준 모두 세 공항 대표값이 음수가 된 뒤 5 초를 더 보고 끝낸다 (최대 maxN 초).
        /// </summary>
        public static DelayScan ScanDecisionDelay(ScenarioDefinition def, int maxN = 70, bool useMaximumBank = false)
        {
            var res = new DelayScan();
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);

            var ac = DitchSimHarness.CreateScenario(def);
            res.aircraftSpec = ac.Spec;
            ac.EnsureGlidePolar();
            res.bestLD = ac.BestGlideLD;
            res.bestSpeed = ac.BestGlideSpeed();
            ac.elevatorTrimDeg = ac.BestGlideTrimDeg;
            Physics.SyncTransforms();
            ac.ResetRun();

            var run = new RunResult();
            var sites = new List<TerrainPolygon>(def.LandingSites);
            foreach (var s in sites)
                foreach (var m in DubinsReachability.EvaluateSite(def, s, def.startPositionXZ,
                         def.startHeadingDeg, 988f, res.bestLD, res.bestSpeed, 25f, useMaximumBank: useMaximumBank))
                { res.labels.Add($"{m.siteName} {m.dirLabel}"); res.groups.Add(m.group); }
            foreach (var g in res.groups) if (!res.groupNames.Contains(g)) res.groupNames.Add(g);

            int next = 0;
            bool stopped = false;
            while (!ac.HasTouched && ac.SimTime < maxN + 1f && next <= maxN)
            {
                if (ac.SimTime >= next)
                {
                    Vector3 p = ac.Rb.worldCenterOfMass;
                    Vector3 v = ac.Rb.linearVelocity;
                    Vector2 xz = new Vector2(p.x, p.z);
                    float track = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                    float planningHeading = ac.HasAmbientWind
                        ? WindKinematics.Heading(WindKinematics.Horizontal(ac.AirVelocityWorld)) : track;
                    float nose = Mathf.Atan2(ac.transform.forward.x, ac.transform.forward.z) * Mathf.Rad2Deg;
                    float alt = ac.Altitude, spd = ac.Airspeed;
                    float he = DubinsReachability.EnergyHeight(alt, spd, res.bestSpeed);

                    int n = res.labels.Count;
                    var mrow = new float[n]; var brow = new float[n]; var trow = new DubinsType[n];
                    BestPerDirection(def, sites, xz, planningHeading, he, res.bestLD, res.bestSpeed, -1f, mrow, brow, trow, useMaximumBank);
                    var lrow = new float[n]; var lbrow = new float[n];
                    BestPerDirection(def, sites, xz, planningHeading, he, res.bestLD, res.bestSpeed, 0f, lrow, lbrow, null, useMaximumBank);

                    res.tN.Add(next); res.tPos.Add(xz); res.tTrack.Add(track); res.tNose.Add(nose);
                    res.tAlt.Add(alt); res.tSpd.Add(spd); res.tHe.Add(he);
                    res.margins.Add(mrow); res.bankAt.Add(brow); res.typeAt.Add(trow);
                    res.marginsLoose.Add(lrow); res.bankAtLoose.Add(lbrow);
                    next++;

                    // 두 기준의 세 공항 대표값이 모두 음수가 되고 나서 5초 더 보고 끝낸다.
                    if (res.margins.Count > 6)
                    {
                        bool AllNeg(float[] row)
                        {
                            foreach (var kv in GroupMax(row, res.groups)) if (kv.Value >= 0f) return false;
                            return true;
                        }
                        int last = res.margins.Count - 1;
                        if (AllNeg(res.margins[last]) && AllNeg(res.margins[last - 5]) &&
                            AllNeg(res.marginsLoose[last]) && AllNeg(res.marginsLoose[last - 5]))
                        { stopped = true; break; }
                    }
                }
                DitchSimHarness.Step(ac, run);
            }
            DitchSimHarness.Destroy(ac);
            res.cappedAtMaxN = !stopped;
            return res;
        }

        public static string VerifyDubinsDecisionDelay(out float lgaCrossSec)
        {
            lgaCrossSec = float.NaN;
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== Dubins 기준 결정 지연 허용치 ===");
            sb.AppendLine("  엔진 정지 후 N 초간 조종 입력 없음(최적활공 트림만 유지, 직진 활공)");
            sb.AppendLine("  -> N 초 시점의 자세를 시작점으로 Dubins 최단 경로 계산");
            sb.AppendLine("  각 시점·착륙 방향에서 조종 상한 20~50°에 대응하는 계획뱅크를 훑는다.");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var sc = ScanDecisionDelay(def);
                var labels = sc.labels; var groups = sc.groups;
                var tN = sc.tN; var margins = sc.margins;

                sb.AppendLine("  [범례] 착륙 방향 번호");
                for (int i = 0; i < labels.Count; i++)
                    sb.AppendLine($"    C{i + 1,-2} = {labels[i]}");
                sb.AppendLine();

                // ---- 표 A : 지연 중 상태 변화 ----
                sb.AppendLine("  [표 A] 지연 중 상태 변화 (조종 입력 없음, 트림만 유지)");
                sb.AppendLine(string.Format("  {0,4} {1,9} {2,9} {3,8} {4,8} {5,8} {6,8} {7,10} {8,9}",
                    "N[s]", "x[m]", "z[m]", "항적", "기수", "고도[m]", "속도", "에너지고도", "d(h_e)"));
                sb.AppendLine("  " + new string('-', 82));
                for (int i = 0; i < tN.Count; i++)
                {
                    float dhe = i == 0 ? 0f : sc.tHe[i] - sc.tHe[i - 1];
                    sb.AppendLine(string.Format("  {0,4} {1,9:F0} {2,9:F0} {3,8:F1} {4,8:F1} {5,8:F1} {6,8:F1} {7,10:F1} {8,9:F2}",
                        tN[i], sc.tPos[i].x, sc.tPos[i].y, sc.tTrack[i], sc.tNose[i], sc.tAlt[i], sc.tSpd[i], sc.tHe[i], dhe));
                }
                sb.AppendLine();

                // ---- 표 B : 후보별 여유 ----
                sb.AppendLine("  [표 B] 지연 N 별 착륙 방향별 고도 여유 [m] (FAF 기준)");
                sb.Append(string.Format("  {0,4}", "N[s]"));
                for (int c = 0; c < labels.Count; c++) sb.Append(string.Format(" {0,7}", "C" + (c + 1)));
                sb.AppendLine();
                sb.AppendLine("  " + new string('-', 4 + labels.Count * 8));
                for (int i = 0; i < tN.Count; i++)
                {
                    sb.Append(string.Format("  {0,4}", tN[i]));
                    for (int c = 0; c < labels.Count; c++)
                        sb.Append(string.Format(" {0,7}", float.IsNaN(margins[i][c]) ? "--" : $"{margins[i][c]:+0;-0}"));
                    sb.AppendLine();
                }
                sb.AppendLine();

                // ---- 표 C : 공항 대표값과 허용 지연 ----
                sb.AppendLine("  [표 C] 공항 대표값 (가장 유리한 착륙 방향) 과 초당 감소량 (FAF 기준)");
                var gnames = sc.groupNames;

                sb.Append(string.Format("  {0,4}", "N[s]"));
                foreach (var g in gnames) sb.Append(string.Format(" {0,12} {1,9} {2,7}", g, "d/dt", "방향"));
                sb.AppendLine();
                sb.AppendLine("  " + new string('-', 4 + gnames.Count * 31));

                var prev = new Dictionary<string, float>();
                var series = sc.Series(false);

                for (int i = 0; i < tN.Count; i++)
                {
                    sb.Append(string.Format("  {0,4}", tN[i]));
                    foreach (var g in gnames)
                    {
                        float v = series[g][i];
                        string d = prev.ContainsKey(g) ? $"{v - prev[g]:+0.0;-0.0}" : "-";
                        prev[g] = v;
                        // 어느 방향이 대표인지
                        string which = "-";
                        float bestv = float.NegativeInfinity;
                        for (int c = 0; c < labels.Count; c++)
                            if (groups[c] == g && !float.IsNaN(margins[i][c]) && margins[i][c] > bestv)
                            { bestv = margins[i][c]; which = "C" + (c + 1); }
                        sb.Append(string.Format(" {0,12} {1,9} {2,7}", $"{v:+0;-0}", d, which));
                    }
                    sb.AppendLine();
                }
                sb.AppendLine();

                // ---- 표 D : 허용 지연 판정 ----
                sb.AppendLine("  [표 D] 최대 허용 지연 (FAF 기준)");
                sb.AppendLine(string.Format("  {0,-12} {1,12} {2,14} {3,12} {4,10}",
                    "공항/착륙대", "최대 지연[s]", "부호 교차[s]", "N=0 여유[m]", "단조감소"));
                sb.AppendLine("  " + new string('-', 66));
                foreach (var g in gnames)
                {
                    var v = series[g];
                    int last = -1;
                    for (int i = 0; i < v.Count; i++) if (v[i] >= 0f) last = tN[i];
                    // [BL-005] DelayScan.CrossSec 로 통일 (표 E 와 같은 정의) : 첫 표본부터 음수면 0, 끝까지 양수면 NaN.
                    // 이전에는 이 자리에 별도 인라인 루프가 있어 '첫 표본이 음수면 NaN' 이었다 — 라과디아가 실측 좌표 확정 후
                    // N=0 부터 이미 음수가 되면서(13 장) 두 정의가 갈렸고, T49 가 이 불일치를 잡아냈다. 하나로 합쳤다.
                    float cross = DelayScan.CrossSec(v, tN);
                    bool mono = true;
                    for (int i = 1; i < v.Count; i++) if (v[i] > v[i - 1] + 0.05f) mono = false;
                    if (g == "라과디아") lgaCrossSec = cross;
                    sb.AppendLine(string.Format("  {0,-12} {1,12} {2,14} {3,12} {4,10}",
                        g, last < 0 ? "0초에도 불가" : last.ToString(),
                        float.IsNaN(cross) ? "-" : $"{cross:F2}",
                        $"{v[0]:+0;-0}", mono ? "예" : "아니오"));
                }
                sb.AppendLine();

                // ---- 표 E : 느슨한 기준 (D = 0) 에서의 허용 지연 ----
                sb.AppendLine("  [표 E] 최대 허용 지연 — 느슨한 기준 (진입단에 활주로 방위로 도달, 잔여 고도 0 이상 ; FAF 없음)");
                sb.AppendLine(string.Format("  {0,-12} {1,12} {2,14} {3,12} {4,10}",
                    "공항/착륙대", "최대 지연[s]", "부호 교차[s]", "N=0 여유[m]", "단조감소"));
                sb.AppendLine("  " + new string('-', 66));
                var seriesL = sc.Series(true);
                foreach (var g in gnames)
                {
                    var v = seriesL[g];
                    int last = -1;
                    for (int i = 0; i < v.Count; i++) if (v[i] >= 0f) last = tN[i];
                    float cross = DelayScan.CrossSec(v, tN);
                    bool mono = true;
                    for (int i = 1; i < v.Count; i++) if (v[i] > v[i - 1] + 0.05f) mono = false;
                    string lastS = last < 0 ? "0초에도 불가" : (sc.cappedAtMaxN && last == tN[tN.Count - 1] ? $">{last}" : last.ToString());
                    sb.AppendLine(string.Format("  {0,-12} {1,12} {2,14} {3,12} {4,10}",
                        g, lastS, float.IsNaN(cross) ? (v[0] >= 0f ? "미교차" : "-") : $"{cross:F2}",
                        $"{v[0]:+0;-0}", mono ? "예" : "아니오"));
                }

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 허드슨 지연 허용치의 모순 규명
        //
        //   폴리곤 접지 기준(시뮬레이션) : 9 초
        //   Dubins 기준(해석)            : 70 초에서도 +200 m
        //
        // 두 값은 서로 다른 질문에 답한다.
        //   Dubins : "강에 도달할 에너지가 있는가"        -> 부족하면 음수
        //   시뮬   : "강 폴리곤 '안에' 접지하는가"        -> 모자라도, 남아도 실패
        // 여기서는 실패한 N 마다 강 상공을 지나기는 했는지를 기록해
        // 실패 원인이 '에너지 부족' 인지 '잉여 고도 처리' 인지 가른다.
        // =====================================================================
        public static string VerifyHudsonDelayDiscrepancy()
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 허드슨 지연 허용치 모순 규명 (폴리곤 접지 9 s vs Dubins 70 s+) ===");
            sb.AppendLine("  실패한 N 마다 '강 상공을 지났는가(overflew)' 를 함께 기록한다.");
            sb.AppendLine("    지나지 못했다 -> 에너지 부족. Dubins 가 틀렸다는 뜻이다.");
            sb.AppendLine("    지났는데 실패 -> 강에 닿을 힘은 있었으나 폴리곤 안에 못 세웠다.");
            sb.AppendLine("                     = Dubins 가 세지 않는 '잉여 고도 소진' 문제다.");
            sb.AppendLine();

            TerrainPolygon hudson = null;
            foreach (var s in def.LandingSites) if (s.kind == TerrainKind.Water) hudson = s;
            if (hudson == null) return sb + "  허드슨 폴리곤을 찾지 못했다.\n";

            // 강의 착륙 방향 축 길이 (남은 고도를 소진할 수 있는 예산)
            float riverLen = 0f;
            {
                float r = hudson.preferredHeadingDeg * Mathf.Deg2Rad;
                Vector2 axis = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
                float smin = float.MaxValue, smax = float.MinValue;
                foreach (var v in hudson.pointsXZ)
                {
                    float t = Vector2.Dot(v, axis);
                    smin = Mathf.Min(smin, t); smax = Mathf.Max(smax, t);
                }
                riverLen = smax - smin;
            }

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                Probe(def, out float bestLD, out float bestSpeed);

                sb.AppendLine($"  강 축 방향 길이 = {riverLen / 1000f:F2} km,  최적 L/D = {bestLD:F2}");
                sb.AppendLine($"  -> 강 안에서 소진 가능한 최대 고도 = {riverLen / bestLD:F0} m " +
                              "(진입단에서 반대 끝까지 최적 활공으로 곧장 갔을 때)");
                sb.AppendLine();

                int[] ns = { 0, 5, 8, 9, 10, 11, 12, 15, 20, 25, 30, 40, 50, 60, 70 };
                foreach (float bank in new[] { 25f, 40f })
                {
                    sb.AppendLine($"--- 자동조종 뱅크 상한 {bank:F0} deg ---");
                    sb.AppendLine(string.Format("  {0,4} {1,8} {2,8} {3,10} {4,9} {5,10} {6,18} {7,9} {8,10}",
                        "N[s]", "접지판정", "상공통과", "통과고도[m]", "강내[km]", "진입t[s]",
                        "접지좌표", "이탈[m]", "Dubins여유"));
                    sb.AppendLine("  " + new string('-', 100));

                    foreach (int n in ns)
                    {
                        var r = ScenarioVerification.FlyStraight(def, hudson, true, 30f, false, n, bank);
                        sb.AppendLine(string.Format(
                            "  {0,4} {1,8} {2,8} {3,10} {4,9:F2} {5,10} {6,18} {7,9} {8,10}",
                            n,
                            r.reached ? "성공" : "실패",
                            r.overflewSite ? "통과" : "미통과",
                            r.overflewSite ? $"{r.altitudeOverSite:F0}" : "-",
                            r.distanceInsideKm,
                            r.overflewSite ? $"{r.enterTime:F1}" : "-",
                            $"({r.touchXZ.x:F0}, {r.touchXZ.y:F0})",
                            r.reached ? "0" : $"{r.touchDistanceToSite:F0}",
                            "(별표 참조)"));
                    }
                    sb.AppendLine();
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 라과디아 여유의 단조성 정밀 확인 (0.25 s 간격)
        //
        // 기하 고도는 푸고이드로 진동하지만, 에너지 고도는 무동력에서 항력이
        // 계속 에너지를 소산하므로 증가할 수 없다. 그래도 여유는
        //   여유 = h_e - Dubins 경로 소모 - FAF 필요
        // 이고 경로 소모는 위치·기수에 따라 줄어들 수도 있으므로
        // 단조성을 가정하지 않고 실제로 훑어 확인한다.
        // =====================================================================
        public static string VerifyDubinsDelayFineScan()
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 지연 여유의 단조성 정밀 확인 (0.25 s 간격, 활주로만) ===");
            sb.AppendLine("  수면은 폴리곤 격자 탐색이 무거워 제외한다(별도 측정에서 70 s 까지 +200 m 유지).");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var ac = DitchSimHarness.Create(def.StartPositionWorld, def.StartRotation, def.StartVelocityWorld,
                                                def.AircraftOrDefault);
                ac.EnsureGlidePolar();
                float bestLD = ac.BestGlideLD, bestSpeed = ac.BestGlideSpeed();
                ac.elevatorTrimDeg = ac.BestGlideTrimDeg;
                Physics.SyncTransforms();
                ac.ResetRun();

                var run = new RunResult();
                var runways = new List<TerrainPolygon>();
                foreach (var s in def.LandingSites) if (s.kind == TerrainKind.Runway) runways.Add(s);

                var ts = new List<float>();
                var he = new List<float>();
                var lga = new List<float>();
                var teb = new List<float>();

                float next = 0f;
                const float Step = 0.25f, MaxT = 70f;
                while (!ac.HasTouched && next <= MaxT)
                {
                    if (ac.SimTime >= next)
                    {
                        Vector3 p = ac.Rb.worldCenterOfMass;
                        Vector3 v = ac.Rb.linearVelocity;
                        Vector2 xz = new Vector2(p.x, p.z);
                        float track = Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg;
                        float e = DubinsReachability.EnergyHeight(ac.Altitude, ac.Airspeed, bestSpeed);

                        float bl = float.NegativeInfinity, bt = float.NegativeInfinity;
                        foreach (var s in runways)
                            foreach (float b in Banks)
                                foreach (var m in DubinsReachability.EvaluateSite(def, s, xz, track,
                                         e, bestLD, bestSpeed, b))
                                {
                                    if (!m.valid) continue;
                                    if (m.group == "라과디아") bl = Mathf.Max(bl, m.marginM);
                                    else if (m.group == "테터보로") bt = Mathf.Max(bt, m.marginM);
                                }

                        ts.Add(next); he.Add(e); lga.Add(bl); teb.Add(bt);
                        next += Step;
                    }
                    DitchSimHarness.Step(ac, run);
                }
                DitchSimHarness.Destroy(ac);

                // 단조성 검사
                float worstHeRise = 0f, worstLgaRise = 0f, worstTebRise = 0f;
                int lgaRises = 0, heRises = 0;
                for (int i = 1; i < ts.Count; i++)
                {
                    float dh = he[i] - he[i - 1];
                    float dl = lga[i] - lga[i - 1];
                    float dt = teb[i] - teb[i - 1];
                    if (dh > 0f) { heRises++; worstHeRise = Mathf.Max(worstHeRise, dh); }
                    if (dl > 0f) { lgaRises++; worstLgaRise = Mathf.Max(worstLgaRise, dl); }
                    if (dt > 0f) worstTebRise = Mathf.Max(worstTebRise, dt);
                }

                // 부호 교차 전부 찾기
                var crossDown = new List<float>();
                var crossUp = new List<float>();
                for (int i = 1; i < ts.Count; i++)
                {
                    if (lga[i - 1] >= 0f && lga[i] < 0f)
                        crossDown.Add(ts[i - 1] + Step * lga[i - 1] / (lga[i - 1] - lga[i]));
                    if (lga[i - 1] < 0f && lga[i] >= 0f)
                        crossUp.Add(ts[i - 1] + Step * (-lga[i - 1]) / (lga[i] - lga[i - 1]));
                }

                sb.AppendLine($"  표본 {ts.Count}개 (0 ~ {ts[ts.Count - 1]:F2} s, {Step:F2} s 간격)");
                sb.AppendLine();
                sb.AppendLine("  [단조성]");
                sb.AppendLine($"    에너지 고도 h_e : 증가한 구간 {heRises}개, 최대 증가폭 {worstHeRise:E2} m");
                sb.AppendLine($"    라과디아 여유    : 증가한 구간 {lgaRises}개, 최대 증가폭 {worstLgaRise:F3} m");
                sb.AppendLine($"    테터보로 여유    : 최대 증가폭 {worstTebRise:F3} m");
                sb.AppendLine();
                sb.AppendLine("  [부호 교차]");
                sb.AppendLine($"    양 -> 음 : {crossDown.Count}회" +
                    (crossDown.Count == 0 ? "" : "  @ " + string.Join(", ", crossDown.ConvertAll(x => $"{x:F2} s"))));
                sb.AppendLine($"    음 -> 양 : {crossUp.Count}회" +
                    (crossUp.Count == 0 ? "" : "  @ " + string.Join(", ", crossUp.ConvertAll(x => $"{x:F2} s"))));
                sb.AppendLine();

                sb.AppendLine("  [교차 부근 상세 (0.25 s 간격)]");
                sb.AppendLine(string.Format("    {0,7} {1,12} {2,12} {3,10}", "N[s]", "h_e[m]", "라과디아여유", "차분"));
                for (int i = 0; i < ts.Count; i++)
                {
                    if (ts[i] < 15f || ts[i] > 22f) continue;
                    string d = i == 0 ? "-" : $"{lga[i] - lga[i - 1]:+0.000;-0.000}";
                    sb.AppendLine(string.Format("    {0,7:F2} {1,12:F2} {2,12:F3} {3,10}", ts[i], he[i], lga[i], d));
                }
                sb.AppendLine();

                sb.AppendLine("  [전체 궤적 : 라과디아 여유, 1 s 간격 수열]");
                var seq = new List<string>();
                for (int i = 0; i < ts.Count; i++)
                    if (Mathf.Abs(ts[i] - Mathf.Round(ts[i])) < 0.01f) seq.Add($"{lga[i]:F0}");
                for (int i = 0; i < seq.Count; i += 12)
                    sb.AppendLine("    N=" + (i).ToString("D2") + " : " +
                        string.Join(", ", seq.GetRange(i, Mathf.Min(12, seq.Count - i))));

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        static Dictionary<string, float> GroupMax(float[] row, List<string> groups)
        {
            var d = new Dictionary<string, float>();
            for (int i = 0; i < row.Length && i < groups.Count; i++)
            {
                if (float.IsNaN(row[i])) continue;
                if (!d.ContainsKey(groups[i]) || row[i] > d[groups[i]]) d[groups[i]] = row[i];
            }
            return d;
        }

        // =====================================================================
        // 지리 데이터 민감도
        //
        // 활주로 좌표·방위는 전부 근사값이다. 여유가 +122 m 처럼 작으면
        // 결론이 데이터 오차에 먹힐 수 있으므로, 먹히는지 아닌지를 측정해 둔다.
        // =====================================================================
        /// <summary>
        /// [BL-005, 2026-09-22] 활주로 좌표가 지도 눈대중이던 시절의 값 (공항 도면 없이 위경도만으로 찍은 오차 규모로 잡음).
        /// 이제는 OurAirports 실측 진입단 좌표를 쓰므로 이 폭은 더는 대표성이 없다 — VerifyGeometryDataSensitivity(참) 를 대신 본다.
        /// 회귀·역사 비교용으로만 남긴다.
        /// </summary>
        public static readonly float[] LegacyGeometryPositionOffsetsM = { -300f, 0f, 300f };
        public static readonly float[] LegacyGeometryHeadingOffsetsDeg = { -10f, 0f, 10f };

        /// <summary>
        /// [BL-005] 실측(OurAirports) 좌표의 잔여 불확실성으로 잡은 폭. 이 데이터셋 자체의 공식 측정 오차 사양은
        /// 확보하지 못했다 — 공개 공항 진입단 좌표가 통상 갖는 정밀도(수 m ~ 수십 m 규모, GPS 측량 기반 항공 데이터베이스에
        /// 흔한 값)를 근거로 보수적으로 잡은 가정값이다. 옛 ±300 m/±10 deg(지도 눈대중) 보다 한 자릿수 좁다.
        /// 검증되지 않은 가정임을 분명히 남긴다.
        /// </summary>
        public const float GeometryPositionUncertaintyM = 30f;
        public const float GeometryHeadingUncertaintyDeg = 2f;

        static string GeometrySensitivityTable(float[] dxs, float[] dhs, string label, string basis)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"=== 지리 데이터에 대한 Dubins 여유의 민감도 — {label} ===");
            sb.AppendLine($"  활주로 중심을 ±{dxs[dxs.Length - 1]:F0} m, 방위를 ±{dhs[dhs.Length - 1]:F0} deg 흔들어 각 착륙 방향의 여유가 얼마나 움직이는지 본다.");
            sb.AppendLine($"  ({basis})");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var baseDef = HudsonScenario.Create();
                Probe(baseDef, out float bestLD, out float bestSpeed);
                float he = DubinsReachability.EnergyHeight(baseDef.startAltitudeM, baseDef.startAirspeedMps, bestSpeed);

                // 후보 이름 목록 (기준 상태에서)
                var names = new List<string>();
                foreach (var s in baseDef.LandingSites)
                {
                    if (s.kind != TerrainKind.Runway) continue;
                    foreach (var m in DubinsReachability.EvaluateSite(baseDef, s, baseDef.startPositionXZ,
                             baseDef.startHeadingDeg, he, bestLD, bestSpeed, 25f))
                        names.Add($"{m.siteName} {m.dirLabel}");
                }

                var lo = new Dictionary<string, float>();
                var hi = new Dictionary<string, float>();
                var mid = new Dictionary<string, float>();

                foreach (float dx in dxs)
                    foreach (float dz in dxs)
                        foreach (float dh in dhs)
                        {
                            var def = HudsonScenario.Create();
                            foreach (var s in def.polygons)
                            {
                                if (s.kind != TerrainKind.Runway) continue;
                                var c = s.Centroid() + new Vector2(dx, dz);
                                float h = s.preferredHeadingDeg + dh;
                                // 길이·폭은 그대로 두고 중심과 방위만 흔든다.
                                float len = 0f, wid = 0f;
                                if (s.TryGetRunwayEnds(out _, out _, out len)) { }
                                wid = 46f;
                                s.preferredHeadingDeg = h;
                                s.pointsXZ = PolygonBuilder.Rect(c, h, len, wid);
                            }

                            int idx = 0;
                            foreach (var s in def.LandingSites)
                            {
                                if (s.kind != TerrainKind.Runway) continue;
                                var perDir = new List<float>();
                                foreach (float b in Banks)
                                {
                                    var all = DubinsReachability.EvaluateSite(def, s, def.startPositionXZ,
                                        def.startHeadingDeg, he, bestLD, bestSpeed, b);
                                    for (int i = 0; i < all.Count; i++)
                                    {
                                        while (perDir.Count <= i) perDir.Add(float.NegativeInfinity);
                                        if (all[i].valid && all[i].marginM > perDir[i]) perDir[i] = all[i].marginM;
                                    }
                                }
                                foreach (float v in perDir)
                                {
                                    if (idx >= names.Count) break;
                                    string k = names[idx++];
                                    if (!lo.ContainsKey(k) || v < lo[k]) lo[k] = v;
                                    if (!hi.ContainsKey(k) || v > hi[k]) hi[k] = v;
                                    if (dx == 0f && dz == 0f && dh == 0f) mid[k] = v;
                                }
                            }
                        }

                sb.AppendLine(string.Format("  {0,-22} {1,10} {2,10} {3,10} {4,12}",
                    "착륙 방향", "기준[m]", "최소[m]", "최대[m]", "부호 뒤집힘"));
                sb.AppendLine("  " + new string('-', 68));
                foreach (var k in names)
                {
                    float a = mid.TryGetValue(k, out var v0) ? v0 : float.NaN;
                    float l = lo[k], h2 = hi[k];
                    bool flip = (l < 0f) != (h2 < 0f);
                    sb.AppendLine(string.Format("  {0,-22} {1,10} {2,10} {3,10} {4,12}",
                        k, $"{a:+0;-0}", $"{l:+0;-0}", $"{h2:+0;-0}", flip ? "예" : "아니오"));
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>[BL-005] 실측 좌표 잔여 불확실성(±30 m/±2 deg, 가정값) 위에서의 민감도. 지금 쓰는 기본 표다.</summary>
        public static string VerifyGeometryDataSensitivity()
            => GeometrySensitivityTable(
                new[] { -GeometryPositionUncertaintyM, 0f, GeometryPositionUncertaintyM },
                new[] { -GeometryHeadingUncertaintyDeg, 0f, GeometryHeadingUncertaintyDeg },
                "실측 좌표 (OurAirports), 잔여 불확실성 가정",
                "±30 m/±2 deg 는 검증된 공식 사양이 아니라 공개 항공 데이터베이스의 통상 정밀도 규모로 잡은 가정값이다. BL-005 참조.");

        /// <summary>[BL-005] 지도 눈대중 시절 폭(±300 m/±10 deg) — 역사 비교용으로만 남긴다. 이제는 대표성이 없다.</summary>
        public static string VerifyLegacyGeometryDataSensitivity()
            => GeometrySensitivityTable(LegacyGeometryPositionOffsetsM, LegacyGeometryHeadingOffsetsDeg,
                "지도 눈대중 시절 (참고, 더는 대표성 없음)",
                "옛 ±300 m 는 공항 도면 없이 위경도만으로 찍은 좌표의 오차 규모였다. BL-005 이후 실측 좌표로는 과대평가된 폭이다.");

        // =====================================================================
        // D 민감도
        // =====================================================================
        public static string VerifyDubinsDSensitivity()
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== Dubins 여유의 FAF 거리 D 민감도 (활주로만 해당) ===");
            sb.AppendLine("  각 D 에서 뱅크 20~50deg 를 훑어 최선을 취한 값이다.");
            sb.AppendLine("  수면(허드슨강)은 고정 진입단이 없어 FAF 개념이 성립하지 않으므로 제외한다.");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                Probe(def, out float bestLD, out float bestSpeed);
                float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);

                var labels = new List<string>();
                foreach (var site in def.LandingSites)
                {
                    if (site.kind != TerrainKind.Runway) continue;
                    var p0 = DubinsReachability.EvaluateSite(def, site, def.startPositionXZ,
                        def.startHeadingDeg, he, bestLD, bestSpeed, 25f, 4630f);
                    foreach (var m in p0) labels.Add($"{m.siteName} {m.dirLabel}");
                }

                sb.Append(string.Format("  {0,-8}", "D[m]"));
                foreach (var l in labels) sb.Append(string.Format(" {0,20}", l));
                sb.AppendLine(string.Format(" {0,12} {1,12}", "라과디아대표", "테터보로대표"));
                sb.AppendLine("  " + new string('-', 8 + labels.Count * 21 + 26));

                foreach (float D in Ds)
                {
                    var vals = new List<float>();
                    var groupMax = new Dictionary<string, float>();
                    foreach (var site in def.LandingSites)
                    {
                        if (site.kind != TerrainKind.Runway) continue;
                        List<DubinsMargin> bestRow = null;
                        foreach (float b in Banks)
                        {
                            var all = DubinsReachability.EvaluateSite(def, site, def.startPositionXZ,
                                def.startHeadingDeg, he, bestLD, bestSpeed, b, D);
                            if (bestRow == null) { bestRow = all; continue; }
                            for (int i = 0; i < all.Count && i < bestRow.Count; i++)
                                if (all[i].valid && (!bestRow[i].valid || all[i].marginM > bestRow[i].marginM))
                                    bestRow[i] = all[i];
                        }
                        foreach (var m in bestRow)
                        {
                            vals.Add(m.valid ? m.marginM : float.NaN);
                            string g = m.group;
                            if (!groupMax.ContainsKey(g) || m.marginM > groupMax[g]) groupMax[g] = m.marginM;
                        }
                    }

                    sb.Append(string.Format("  {0,-8:F0}", D));
                    foreach (var v in vals) sb.Append(string.Format(" {0,20}", float.IsNaN(v) ? "--" : $"{v:+0;-0}"));
                    sb.AppendLine(string.Format(" {0,12} {1,12}",
                        groupMax.TryGetValue("라과디아", out var lg) ? $"{lg:+0;-0}" : "--",
                        groupMax.TryGetValue("테터보로", out var tb) ? $"{tb:+0;-0}" : "--"));
                }

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 도달 기준 비교 : FAF 기준 vs 느슨한 기준
        //
        // FAF 기준 : 진입단 D 앞의 FAF 를 활주로 방위로 통과하고, 그 뒤 직진 활공에 D/(L/D) = 304.8 m 를 남긴다 (안정화 접근 게이트).
        // 느슨한 기준 : 진입단에 활주로 방위로 도달만 하면 된다 (잔여 고도 0 이상). 정상 운항의 안정화 접근을 요구하지 않는다.
        // 둘 다 같은 Dubins 경로 계산이며 목표점(FAF vs 진입단)과 요구 잔여 고도(304.8 vs 0)만 다르다 (EvaluateSite 의 D 오버라이드 0).
        // 기존 FAF 기준은 없애지 않는다 — 게임 판정은 그쪽을 쓴다.
        // =====================================================================
        public static string VerifyThresholdCriterion(out Dictionary<string, float> looseGroupBest, out float lgaLooseCrossSec)
            => VerifyThresholdCriterion(out looseGroupBest, out lgaLooseCrossSec, out _, out _, out _);

        public static string VerifyThresholdCriterion(out Dictionary<string, float> looseGroupBest, out float lgaLooseCrossSec,
                                                      out string[] dirLabels, out float[] fafPerDir, out float[] loosePerDir)
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            looseGroupBest = new Dictionary<string, float>();
            lgaLooseCrossSec = float.NaN;
            dirLabels = null; fafPerDir = null; loosePerDir = null;
            sb.AppendLine("=== 도달 기준 비교 : FAF 기준 (D = " + $"{def.finalApproachFixDistanceM:F0}" + " m, 잔여 304.8 m) vs 느슨한 기준 (진입단, 잔여 0) ===");
            sb.AppendLine("  느슨한 기준 = 진입단에 활주로 방위로 도달하기만 하면 된다. 안정화 접근 게이트를 요구하지 않는다.");
            sb.AppendLine("  두 기준의 차이 = FAF 필요 고도 304.8 m + 목표점을 D 만큼 뒤로 옮긴 데 따른 Dubins 경로 길이 차이 (시작점이 가까우면 D 를 왕복하는 몫까지 — 최대 약 2D/(L/D) ≈ 610 m).");
            sb.AppendLine("  느슨 ≥ FAF 는 정리가 아니다 (Dubins 는 길이 최단이지 비용 최소가 아니다) — 이 시작점에서 측정된 사실로만 단언한다 (T48).");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                Probe(def, out float bestLD, out float bestSpeed);
                float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);
                var sites = new List<TerrainPolygon>();
                foreach (var st in def.LandingSites) if (st.kind == TerrainKind.Runway) sites.Add(st);

                var labels = new List<string>(); var groups = new List<string>();
                foreach (var st in sites)
                    foreach (var m in DubinsReachability.EvaluateSite(def, st, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, 25f))
                    { labels.Add($"{m.siteName} {m.dirLabel}"); groups.Add(m.group); }

                int n = labels.Count;
                var faf = new float[n]; var fafB = new float[n]; var fafT = new DubinsType[n];
                var loose = new float[n]; var looseB = new float[n]; var looseT = new DubinsType[n];
                BestPerDirection(def, sites, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, -1f, faf, fafB, fafT);
                BestPerDirection(def, sites, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, 0f, loose, looseB, looseT);
                dirLabels = labels.ToArray(); fafPerDir = faf; loosePerDir = loose;

                sb.AppendLine($"  h_e = {he:F1} m, L/D = {bestLD:F2}, V_best = {bestSpeed:F1} m/s, 시작 ({def.startPositionXZ.x:F0}, {def.startPositionXZ.y:F0}) 방위 {def.startHeadingDeg:F0} deg");
                sb.AppendLine("  [표 1] 착륙 방향별 여유 [m] (뱅크 20~50 deg 중 최선)");
                sb.AppendLine(string.Format("  {0,-22} {1,12} {2,8} {3,12} {4,8} {5,10} {6,10}",
                    "착륙 방향", "FAF기준[m]", "뱅크", "느슨한기준[m]", "뱅크", "차이[m]", "판정 변화"));
                sb.AppendLine("  " + new string('-', 90));
                var fafGroup = new Dictionary<string, float>();
                for (int i = 0; i < n; i++)
                {
                    bool flip = (faf[i] < 0f) != (loose[i] < 0f);
                    sb.AppendLine(string.Format("  {0,-22} {1,12} {2,8} {3,12} {4,8} {5,10} {6,10}",
                        labels[i], $"{faf[i]:+0;-0}", $"{fafB[i]:F0}deg", $"{loose[i]:+0;-0}", $"{looseB[i]:F0}deg",
                        $"{loose[i] - faf[i]:+0;-0}", flip ? "뒤집힘" : "-"));
                    string g = groups[i];
                    if (!fafGroup.ContainsKey(g) || faf[i] > fafGroup[g]) fafGroup[g] = faf[i];
                    if (!looseGroupBest.ContainsKey(g) || loose[i] > looseGroupBest[g]) looseGroupBest[g] = loose[i];
                }
                sb.AppendLine();
                sb.AppendLine("  [표 2] 공항 대표값");
                foreach (var kv in fafGroup)
                    sb.AppendLine($"    {kv.Key,-10} FAF 기준 {kv.Value,+7:F0} m ({(kv.Value >= 0f ? "가능" : "불가")})   느슨한 기준 {looseGroupBest[kv.Key],+7:F0} m ({(looseGroupBest[kv.Key] >= 0f ? "가능" : "불가")})");
                sb.AppendLine();

                // 지연 허용치도 두 기준으로
                var sc = ScanDecisionDelay(def);
                var sF = sc.Series(false); var sL = sc.Series(true);
                sb.AppendLine("  [표 3] 결정 지연 허용치 (부호 교차 시각 [s], 선형 보간 ; 0 = 즉시 선회해도 음수, 미교차 = 70 s 까지 양수)");
                sb.AppendLine(string.Format("  {0,-12} {1,14} {2,14} {3,14} {4,14}", "공항", "FAF기준 N=0", "FAF기준 교차", "느슨 N=0", "느슨 교차"));
                sb.AppendLine("  " + new string('-', 72));
                foreach (var g in sc.groupNames)
                {
                    float cF = DelayScan.CrossSec(sF[g], sc.tN), cL = DelayScan.CrossSec(sL[g], sc.tN);
                    if (g == "라과디아") lgaLooseCrossSec = cL;
                    string Fmt(float c, float v0) => float.IsNaN(c) ? (v0 >= 0f ? "미교차" : "-") : $"{c:F2}";
                    sb.AppendLine(string.Format("  {0,-12} {1,14} {2,14} {3,14} {4,14}",
                        g, $"{sF[g][0]:+0;-0}", Fmt(cF, sF[g][0]), $"{sL[g][0]:+0;-0}", Fmt(cL, sL[g][0])));
                }
                sb.AppendLine();
                sb.AppendLine("  [판단 근거는 보고서 12 장] '닿을 수 있었는가' 는 느슨한 기준의 질문이다 (NTSB 시뮬레이터의 성공 = 활주로 접지, 안정화 게이트 없음).");
                sb.AppendLine("  FAF 기준은 '안전하게 착륙할 수 있었는가' (정상 운항 안정화 접근) 의 질문이며 게임 판정에 남긴다.");

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 시작 상태 민감도
        //
        // 지리 좌표는 ±300 m/±10 deg 로 흔들어 봤지만 시작 상태(고도·속도·비행경로각)는 흔들지 않았다.
        // NTSB 시뮬레이터가 Dubins 상한을 넘는 결과(즉시 선회 시 LGA 22 2/6 성공)를 냈으므로 시작 상태를 의심한다.
        //   고도 ±100 m, 속도 ±10 m/s, 비행경로각 0 / +2.5 / +5 deg (상승).
        // 즉시 선회 Dubins 여유는 h_e = h + (V^2 - V_best^2)/2g 만 보므로 비행경로각과 무관하다 (운동에너지는 방향을 갖지 않는다).
        // 비행경로각은 지연 구간의 시뮬레이션(트림 활공, 줌 상승)에만 들어간다.
        // 어느 시작 상태가 NTSB 결과와 부합하는지 찾아 보고만 한다. 시나리오는 고치지 않는다.
        // =====================================================================
        public struct StartStateRow
        {
            public float dh, dv, gamma, altitude, speed, energyHeight, bestSpeed;
            public float lga13Faf, lga22Faf, teb19Faf, lga13Loose, lga22Loose, teb19Loose;
            public float lgaCrossFaf, lgaCrossLoose, tebCrossLoose;
            public bool capped;
            /// <summary>NTSB 성공 관측(13 5/7, 22 2/6, TEB 19 1/2)의 필요조건 : 세 여유가 모두 양수. 상한이 양수라는 것은 "불가능하지 않다" 이지 성공이 아니다.</summary>
            public bool MatchesNtsbLoose => lga13Loose > 0f && lga22Loose > 0f && teb19Loose > 0f;
            public bool MatchesNtsbFaf => lga13Faf > 0f && lga22Faf > 0f && teb19Faf > 0f;
            /// <summary>35 s 지연 시점에 라과디아 상한이 이미 음수인가 (그러면 NTSB 의 35 s 실패는 필연). 상한이 양수여도 실패할 수 있으므로 이것은 부합 조건이 아니라 정보다.</summary>
            public bool LgaBoundNegativeAt35Loose => !float.IsNaN(lgaCrossLoose) && lgaCrossLoose < 35f;
            public bool LgaBoundNegativeAt35Faf => !float.IsNaN(lgaCrossFaf) && lgaCrossFaf < 35f;
        }

        static int IndexOf(List<string> labels, string siteContains, string dirLabel)
        {
            for (int i = 0; i < labels.Count; i++)
                if (labels[i].Contains(siteContains) && labels[i].EndsWith(dirLabel)) return i;
            return -1;
        }

        public static string VerifyStartStateSensitivity(out List<StartStateRow> rows)
        {
            rows = new List<StartStateRow>();
            var sb = new StringBuilder();
            float[] dhs = { -100f, 0f, 100f };
            float[] dvs = { -10f, 0f, 10f };
            // [BL-005 후속, 2026-09-22, 14 장] 공식 상승각이 0 -> 3.8 deg(FDR 실측)로 바뀌면서 옛 스윕 {0, 2.5, 5} 에는
            // 더는 "공식 상태"가 없었다 — T49 의 기준 행(0,0,0) 검증이 실제로는 공식 상태가 아닌 걸 공식 상태로 착각해 실패했다.
            // 공식값(HudsonScenario.StartPitchDeg)을 스윕에 직접 넣어 고친다 — 표에 실제 기준 행이 보이는 편이 더 정직하다.
            float[] gammas = { 0f, 2.5f, HudsonScenario.StartPitchDeg, 5f };

            sb.AppendLine("=== 시작 상태 민감도 : 고도 ±100 m, 속도 ±10 m/s, 비행경로각 0 / +2.5 / 공식(" + HudsonScenario.StartPitchDeg.ToString("F1") + ") / +5 deg ===");
            sb.AppendLine("  즉시 선회 여유(Dubins)는 h_e 만 보므로 비행경로각과 무관하다. 비행경로각은 지연 구간 시뮬레이션(트림 활공)에만 들어간다.");
            sb.AppendLine("  비행경로각은 ScenarioDefinition.startPitchDeg 로 준다 (속도 벡터가 기수 방향 = 시작 순간 받음각 0, 그 뒤 트림으로 수렴 — 기준 상태와 같은 관례).");
            sb.AppendLine("  NTSB 부합(필요조건) = LGA 13 > 0, LGA 22 > 0, TEB 19 > 0 (즉시 선회 13 5/7 · 22 2/6 · TEB 19 1/2 성공 — 상한이 양수여야 가능).");
            sb.AppendLine("  35 s 지연 1/1 실패는 상한이 검증할 수 없다 (상한이 양수여도 실패할 수 있다). '35s<0' 열 = 35 s 시점에 LGA 상한이 이미 음수(실패가 필연)인지 — 정보용.");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                sb.AppendLine(string.Format("  {0,5} {1,5} {2,5} {3,7} {4,7} {5,7} | {6,7} {7,7} {8,7} | {9,7} {10,7} {11,7} | {12,8} {13,8} {14,8} | {15,-9} {16,-9}",
                    "dh", "dV", "γ", "h[m]", "V[m/s]", "h_e[m]", "13 FAF", "22 FAF", "19 FAF", "13 느슨", "22 느슨", "19 느슨", "LGA교차F", "LGA교차L", "TEB교차L", "부합F/35s<0", "부합L/35s<0"));
                sb.AppendLine("  " + new string('-', 150));

                foreach (float dh in dhs)
                    foreach (float dv in dvs)
                        foreach (float gamma in gammas)
                        {
                            var def = HudsonScenario.Create();
                            def.startAltitudeM += dh;
                            def.startAirspeedMps += dv;
                            def.startPitchDeg = gamma;

                            Probe(def, out float bestLD, out float bestSpeed);
                            float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);

                            var sites = new List<TerrainPolygon>(def.LandingSites);
                            var labels = new List<string>();
                            foreach (var st in sites)
                                foreach (var m in DubinsReachability.EvaluateSite(def, st, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, 25f))
                                    labels.Add($"{m.siteName} {m.dirLabel}");
                            int n = labels.Count;
                            var faf = new float[n]; var loose = new float[n];
                            BestPerDirection(def, sites, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, -1f, faf, null, null);
                            BestPerDirection(def, sites, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, 0f, loose, null, null);
                            int i13 = IndexOf(labels, "라과디아", "RWY 13"), i22 = IndexOf(labels, "라과디아", "RWY 22"), i19 = IndexOf(labels, "테터보로", "RWY 19");

                            var sc = ScanDecisionDelay(def);
                            var sF = sc.Series(false); var sL = sc.Series(true);

                            var row = new StartStateRow
                            {
                                dh = dh, dv = dv, gamma = gamma, altitude = def.startAltitudeM, speed = def.startAirspeedMps,
                                energyHeight = he, bestSpeed = bestSpeed,
                                lga13Faf = faf[i13], lga22Faf = faf[i22], teb19Faf = faf[i19],
                                lga13Loose = loose[i13], lga22Loose = loose[i22], teb19Loose = loose[i19],
                                lgaCrossFaf = DelayScan.CrossSec(sF["라과디아"], sc.tN),
                                lgaCrossLoose = DelayScan.CrossSec(sL["라과디아"], sc.tN),
                                tebCrossLoose = DelayScan.CrossSec(sL["테터보로"], sc.tN),
                                capped = sc.cappedAtMaxN,
                            };
                            rows.Add(row);

                            string C(float c) => float.IsNaN(c) ? (row.capped ? ">70" : "-") : $"{c:F1}";
                            sb.AppendLine(string.Format("  {0,5:+0;-0;0} {1,5:+0;-0;0} {2,5:F1} {3,7:F0} {4,7:F0} {5,7:F1} | {6,7} {7,7} {8,7} | {9,7} {10,7} {11,7} | {12,8} {13,8} {14,8} | {15,-9} {16,-9}",
                                dh, dv, gamma, def.startAltitudeM, def.startAirspeedMps, he,
                                $"{row.lga13Faf:+0;-0}", $"{row.lga22Faf:+0;-0}", $"{row.teb19Faf:+0;-0}",
                                $"{row.lga13Loose:+0;-0}", $"{row.lga22Loose:+0;-0}", $"{row.teb19Loose:+0;-0}",
                                C(row.lgaCrossFaf), C(row.lgaCrossLoose), C(row.tebCrossLoose),
                                (row.MatchesNtsbFaf ? "예" : "아니오") + "/" + (row.LgaBoundNegativeAt35Faf ? "예" : "아니오"),
                                (row.MatchesNtsbLoose ? "예" : "아니오") + "/" + (row.LgaBoundNegativeAt35Loose ? "예" : "아니오")));
                        }

                sb.AppendLine();
                int mF = 0, mL = 0, nF = 0, nL = 0;
                foreach (var r in rows) { if (r.MatchesNtsbFaf) mF++; if (r.MatchesNtsbLoose) mL++; if (r.LgaBoundNegativeAt35Faf) nF++; if (r.LgaBoundNegativeAt35Loose) nL++; }
                sb.AppendLine($"  NTSB 부합(필요조건 세 여유 > 0) : FAF 기준 {mF}/{rows.Count} 행, 느슨한 기준 {mL}/{rows.Count} 행. 35 s 시점 LGA 상한 음수 : FAF {nF}/{rows.Count}, 느슨 {nL}/{rows.Count}.");
                sb.AppendLine("  (기록으로 뒷받침되는 시작 상태인지가 먼저다. 부합하는 행이 있어도 시나리오는 고치지 않는다.)");

                // ---- 추가 : 시작 위치·기수 (요청 격자 밖. NTSB 본문 '활주로 22 진입단에서 약 4.5 mi 북북서' 를 좌표로 옮긴 값) ----
                sb.AppendLine();
                sb.AppendLine("  [추가] 시작 위치·기수 변형 (즉시 선회 여유만, 비행경로각 0)");
                sb.AppendLine("    NTSB AAR-10/03 p.2 : 충돌 시 '활주로 22 진입단에서 약 4.5 마일 북북서' (1 mi = 1,609 m). 모델 시작 (0, 7000) 은 진입단에서 3.9 mi 북.");
                {
                    var baseDef = HudsonScenario.Create();
                    Vector2 thr22 = Vector2.zero;
                    foreach (var st in baseDef.LandingSites)
                    {
                        if (st.kind != TerrainKind.Runway || !st.displayName.Contains("라과디아") || !st.displayName.Contains("04/22")) continue;
                        if (st.TryGetRunwayEnds(out var a, out var b, out _))
                        {
                            float hAB = Mathf.Repeat(Mathf.Atan2((b - a).x, (b - a).y) * Mathf.Rad2Deg, 360f);
                            thr22 = Mathf.Abs(Mathf.DeltaAngle(hAB, 220f)) < 45f ? a : b;   // 22 로 착륙 = 진입단에서 far 로 220 deg
                        }
                    }
                    float mi = 4.5f * 1609.344f;
                    Vector2 Off(float bearingDeg) => thr22 + mi * new Vector2(Mathf.Sin(bearingDeg * Mathf.Deg2Rad), Mathf.Cos(bearingDeg * Mathf.Deg2Rad));
                    // NTSB 본문의 두 번째 거리 진술 : '테터보로 활주로 24 진입단에서 약 9.5 mi 동북동' (p.2 각주 10 은 활주로 4, 2.3.2 는 24 — 본문 불일치).
                    // 모델 지리에서 두 거리(THR22 4.5 mi, TEB24 진입단 9.5 mi)를 동시에 만족하는 점을 THR22 기준 방위를 훑어 찾는다.
                    Vector2 thr24 = Vector2.zero;
                    foreach (var st in baseDef.LandingSites)
                    {
                        if (st.kind != TerrainKind.Runway || !st.displayName.Contains("테터보로") || !st.displayName.Contains("06/24")) continue;
                        if (st.TryGetRunwayEnds(out var a, out var b, out _))
                        {
                            float hAB = Mathf.Repeat(Mathf.Atan2((b - a).x, (b - a).y) * Mathf.Rad2Deg, 360f);
                            thr24 = Mathf.Abs(Mathf.DeltaAngle(hAB, 240f)) < 45f ? a : b;
                        }
                    }
                    float bestBearing = 0f, bestErr = float.MaxValue;
                    for (float bdeg = 0f; bdeg < 360f; bdeg += 0.5f)
                    {
                        float err = Mathf.Abs(Vector2.Distance(Off(bdeg), thr24) - 9.5f * 1609.344f);
                        if (err < bestErr) { bestErr = err; bestBearing = bdeg; }
                    }
                    Vector2 both = Off(bestBearing);
                    var positions = new (string name, Vector2 xz)[]
                    {
                        ("모델 (0, 7000)", baseDef.startPositionXZ),
                        ("주석 위경도 40.8496N 73.8618W → (1029, 8092)", new Vector2(1029f, 8092f)),
                        ("NTSB 본문 4.5 mi NNW(337.5°) of THR22", Off(337.5f)),
                        ("NTSB 본문 4.5 mi N(360°) of THR22", Off(0f)),
                        ("NTSB 본문 4.5 mi NW(315°) of THR22", Off(315f)),
                        ($"두 거리 진술 교점 (THR22 4.5 mi @ {bestBearing:F1}°, TEB24 9.5 mi)", both),
                    };
                    float[] headings = { 285f, 315f, 345f };
                    sb.AppendLine($"    RWY 22 진입단 좌표 ({thr22.x:F0}, {thr22.y:F0}) m, TEB RWY 24 진입단 ({thr24.x:F0}, {thr24.y:F0}) m");
                    foreach (var (name, xz) in positions)
                        sb.AppendLine($"      {name,-46} → ({xz.x:F0}, {xz.y:F0}) : THR22 에서 {Vector2.Distance(xz, thr22) / 1609.344f:F2} mi @ {Mathf.Repeat(Mathf.Atan2(xz.x - thr22.x, xz.y - thr22.y) * Mathf.Rad2Deg, 360f):F0}°, " +
                                      $"TEB24 진입단에서 {Vector2.Distance(xz, thr24) / 1609.344f:F2} mi @ {Mathf.Repeat(Mathf.Atan2(xz.x - thr24.x, xz.y - thr24.y) * Mathf.Rad2Deg, 360f):F0}°, LGA 원점에서 {xz.magnitude / 1609.344f:F2} mi");
                    sb.AppendLine(string.Format("    {0,-46} {1,6} {2,9} | {3,7} {4,7} {5,7} {6,7} | {7,7} {8,7} {9,7} {10,7} | {11,8} {12,8}",
                        "시작 위치", "기수", "진입단거리", "13 FAF", "22 FAF", "19 FAF", "24 FAF", "13 느슨", "22 느슨", "19 느슨", "24 느슨", "LGA교차F", "LGA교차L"));
                    sb.AppendLine("    " + new string('-', 146));
                    Probe(baseDef, out float bestLD0, out float bestSpeed0);
                    float he0 = DubinsReachability.EnergyHeight(baseDef.startAltitudeM, baseDef.startAirspeedMps, bestSpeed0);
                    var sites0 = new List<TerrainPolygon>(baseDef.LandingSites);
                    var labels0 = new List<string>();
                    foreach (var st in sites0)
                        foreach (var m in DubinsReachability.EvaluateSite(baseDef, st, baseDef.startPositionXZ, baseDef.startHeadingDeg, he0, bestLD0, bestSpeed0, 25f))
                            labels0.Add($"{m.siteName} {m.dirLabel}");
                    int j13 = IndexOf(labels0, "라과디아", "RWY 13"), j22 = IndexOf(labels0, "라과디아", "RWY 22"),
                        j19 = IndexOf(labels0, "테터보로", "RWY 19"), j24 = IndexOf(labels0, "테터보로", "RWY 24");
                    foreach (var (name, xz) in positions)
                        foreach (float hdg in headings)
                        {
                            var f = new float[labels0.Count]; var l = new float[labels0.Count];
                            BestPerDirection(baseDef, sites0, xz, hdg, he0, bestLD0, bestSpeed0, -1f, f, null, null);
                            BestPerDirection(baseDef, sites0, xz, hdg, he0, bestLD0, bestSpeed0, 0f, l, null, null);
                            // 지연 허용치 (시뮬레이션) 도 같은 위치·기수로
                            var dDef = HudsonScenario.Create();
                            dDef.startPositionXZ = xz; dDef.startHeadingDeg = hdg;
                            var dsc = ScanDecisionDelay(dDef);
                            float cF = DelayScan.CrossSec(dsc.Series(false)["라과디아"], dsc.tN);
                            float cL = DelayScan.CrossSec(dsc.Series(true)["라과디아"], dsc.tN);
                            string Cx(float c) => float.IsNaN(c) ? (dsc.cappedAtMaxN ? ">70" : "-") : $"{c:F1}";
                            sb.AppendLine(string.Format("    {0,-46} {1,6:F0} {2,9:F0} | {3,7} {4,7} {5,7} {6,7} | {7,7} {8,7} {9,7} {10,7} | {11,8} {12,8}",
                                name, hdg, Vector2.Distance(xz, thr22),
                                $"{f[j13]:+0;-0}", $"{f[j22]:+0;-0}", $"{f[j19]:+0;-0}", $"{f[j24]:+0;-0}",
                                $"{l[j13]:+0;-0}", $"{l[j22]:+0;-0}", $"{l[j19]:+0;-0}", $"{l[j24]:+0;-0}", Cx(cF), Cx(cL)));
                        }
                }

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // [BL-005 후속, 2026-09-22 14 장] FDR 시작 상태를 공식 채택한 뒤로 역할이 바뀌었다.
        // 예전에는 이 함수가 "FDR 상태면 어떻게 되는가" what-if 였다 — 이제 HudsonScenario.Create() 자체가 FDR 상태이므로
        // 그 비교는 의미가 없어졌다(자기 자신과 비교하게 된다). 대신 이 함수는 "옛(FDR 이전) 가정이면 어떻게 되었는가" 를
        // 재는 legacy 비교로 용도를 바꿨다 — 위치·고도·기수·상승각·속도를 옛 값(StartXZ 등 위 주석의 "이전")으로 덮어써 측정한다.
        // "FDR 이후"(현재 공식값)는 이 함수를 거치지 않고 HudsonScenario.Create() 그대로 쓰면 된다 — GoldenValues.A320 등이 그 값이다.
        // =====================================================================
        public static string VerifyPreFdrLegacyStartStateComparison()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== FDR 이전(옛 가정) 시작 상태 비교 — 공식 채택 전 값이면 어떻게 되었는가 (BL-005 후속, 14 장) ===");
            sb.AppendLine("  공식 시작 상태는 2026-09-22 부로 FDR 원자료 값으로 채택됐다(HudsonScenario.cs 상단 주석·DITCHING_REPORT.md 14 장).");
            sb.AppendLine("  아래는 그 채택 전 옛 가정(위치 (0,7000), 고도 850 m, 속도 113 m/s, 기수 315 deg 북서, 상승각 0 수평)으로 덮어써 다시 잰 값이다 — 비교용.");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var def = HudsonScenario.Create();
                var legacyXZ = new Vector2(0f, 7000f);
                const float legacyAltM = 850f;
                const float legacySpeedMps = 113f;
                const float legacyHdgDeg = 315f;
                const float legacyPitchDeg = 0f;

                def.startPositionXZ = legacyXZ;
                def.startAltitudeM = legacyAltM;
                def.startHeadingDeg = legacyHdgDeg;
                def.startPitchDeg = legacyPitchDeg;
                def.startAirspeedMps = legacySpeedMps;

                Probe(def, out float bestLD, out float bestSpeed);
                float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);
                sb.AppendLine($"  상태(이전) : 위치 ({legacyXZ.x:F0}, {legacyXZ.y:F0}) m, 고도 {legacyAltM:F0} m, 속도 {legacySpeedMps:F1} m/s TAS 가정, " +
                              $"기수 {legacyHdgDeg:F1} deg, 상승각 {legacyPitchDeg:F1} deg  (참고 : 공식/FDR 이후 시작 상태는 " +
                              $"({HudsonScenario.StartXZ.x:F1}, {HudsonScenario.StartXZ.y:F1}) m / {HudsonScenario.StartAltitudeM:F1} m / " +
                              $"{HudsonScenario.StartAirspeedMps:F1} m/s / {HudsonScenario.StartHeadingDeg:F1} deg / {HudsonScenario.StartPitchDeg:F1} deg)");
                sb.AppendLine($"  h_e = {he:F1} m");
                sb.AppendLine();

                var sites = new List<TerrainPolygon>(def.LandingSites);
                var labels = new List<string>();
                foreach (var st in sites)
                    foreach (var m in DubinsReachability.EvaluateSite(def, st, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, 25f))
                        labels.Add($"{m.siteName} {m.dirLabel}");
                int n = labels.Count;
                var faf = new float[n]; var loose = new float[n];
                BestPerDirection(def, sites, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, -1f, faf, null, null);
                BestPerDirection(def, sites, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, 0f, loose, null, null);

                sb.AppendLine(string.Format("  {0,-22} {1,12} {2,12}", "착륙 방향", "FAF기준[m]", "느슨한기준[m]"));
                sb.AppendLine("  " + new string('-', 48));
                for (int i = 0; i < n; i++)
                    sb.AppendLine(string.Format("  {0,-22} {1,12} {2,12}", labels[i], $"{faf[i]:+0;-0}", $"{loose[i]:+0;-0}"));
                sb.AppendLine();

                var sc = ScanDecisionDelay(def);
                var sF = sc.Series(false); var sL = sc.Series(true);
                float cF = DelayScan.CrossSec(sF["라과디아"], sc.tN), cL = DelayScan.CrossSec(sL["라과디아"], sc.tN);
                string Cx(float c) => float.IsNaN(c) ? (sc.cappedAtMaxN ? ">70" : "-") : $"{c:F1}";
                sb.AppendLine($"  라과디아 지연 허용치(이전 가정) : FAF 기준 {Cx(cF)} s, 느슨한 기준 {Cx(cL)} s  " +
                              $"(공식/FDR 이후 : {GoldenValues.A320.lgaDelayCrossSec:F2} s FAF — 느슨한 기준은 14 장 표 참조)");
                sb.AppendLine();
                sb.AppendLine("  주의 : 이 함수는 비교용으로 옛 가정을 덮어써 측정한다 — 시나리오 공식 시작 상태(HudsonScenario.Create() 기본값)는 FDR 값 그대로다.");

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // [BL-005 후속, 2026-09-22, 14 장 ■3] TEB 01/19 이설 착륙대(770/767 ft) 반영 전후 비교.
        // 13-4 에서 what-if 로만 쟀던 것을 판정 코드(TerrainPolygon.DisplacedThresholdM, DubinsReachability.EvaluateSite)에
        // 넣었으므로, 이제 "반영됨(코드 기본값)" 과 "반영 안 됨(그 필드만 null 로 되돌림)" 을 같은 시작 상태(공식/FDR)에서
        // 나란히 재서 이설 반영 자체의 순수한 효과만 본다 — 시작 상태 효과와 섞이지 않도록.
        // =====================================================================
        public static string VerifyTebDisplacedThresholdBeforeAfter()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== TEB 01/19 이설 착륙대 반영 전후 비교 (공식/FDR 시작 상태 고정, 14 장 ■3) ===");
            sb.AppendLine("  '이전' = runwayDisplacedThresholdM 을 null 로 되돌린 것(13-4 의 what-if 와 같은 조건). '이후' = 코드 기본값(770/767 ft 반영).");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var defAfter = HudsonScenario.Create();
                var defBefore = HudsonScenario.Create();
                foreach (var p in defBefore.polygons)
                    if (p.displayName == "테터보로 01/19") p.runwayDisplacedThresholdM = null;

                Probe(defAfter, out float bestLD, out float bestSpeed);   // 극선은 지형과 무관 — 두 정의에서 같다
                float he = DubinsReachability.EnergyHeight(defAfter.startAltitudeM, defAfter.startAirspeedMps, bestSpeed);

                var sitesAfter = new List<TerrainPolygon>(defAfter.LandingSites);
                var sitesBefore = new List<TerrainPolygon>(defBefore.LandingSites);
                var labels = new List<string>();
                foreach (var st in sitesAfter)
                    foreach (var m in DubinsReachability.EvaluateSite(defAfter, st, defAfter.startPositionXZ, defAfter.startHeadingDeg, he, bestLD, bestSpeed, 25f))
                        labels.Add($"{m.siteName} {m.dirLabel}");
                int n = labels.Count;
                var fafA = new float[n]; var looseA = new float[n]; var fafB = new float[n]; var looseB = new float[n];
                BestPerDirection(defAfter, sitesAfter, defAfter.startPositionXZ, defAfter.startHeadingDeg, he, bestLD, bestSpeed, -1f, fafA, null, null);
                BestPerDirection(defAfter, sitesAfter, defAfter.startPositionXZ, defAfter.startHeadingDeg, he, bestLD, bestSpeed, 0f, looseA, null, null);
                BestPerDirection(defBefore, sitesBefore, defBefore.startPositionXZ, defBefore.startHeadingDeg, he, bestLD, bestSpeed, -1f, fafB, null, null);
                BestPerDirection(defBefore, sitesBefore, defBefore.startPositionXZ, defBefore.startHeadingDeg, he, bestLD, bestSpeed, 0f, looseB, null, null);

                sb.AppendLine(string.Format("  {0,-22} {1,12} {2,12} {3,12} {4,12} {5,10} {6,10}",
                    "착륙 방향", "FAF이전[m]", "FAF이후[m]", "느슨이전[m]", "느슨이후[m]", "FAF부호", "느슨부호"));
                sb.AppendLine("  " + new string('-', 92));
                for (int i = 0; i < n; i++)
                {
                    if (!labels[i].StartsWith("테터보로 01/19")) continue;
                    bool flipF = (fafB[i] >= 0f) != (fafA[i] >= 0f);
                    bool flipL = (looseB[i] >= 0f) != (looseA[i] >= 0f);
                    sb.AppendLine(string.Format("  {0,-22} {1,12} {2,12} {3,12} {4,12} {5,10} {6,10}",
                        labels[i], $"{fafB[i]:+0;-0}", $"{fafA[i]:+0;-0}", $"{looseB[i]:+0;-0}", $"{looseA[i]:+0;-0}",
                        flipF ? "뒤집힘" : "-", flipL ? "뒤집힘" : "-"));
                }
                sb.AppendLine();
                sb.AppendLine("  참고 : 나머지 6 방향(라과디아 4·허드슨강 2)은 TEB 01/19 필드와 무관해 이 표에서 뺐다 — 두 정의에서 항상 동일하다.");
            }
            return sb.ToString();
        }
    }
}
