using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>Dubins 경로 기반 도달성 판정 결과 한 건.</summary>
    public struct DubinsMargin
    {
        public bool valid;
        public string siteName, group, dirLabel;
        public TerrainKind kind;

        public float bankDeg, radiusM, turnMultiplier;
        public DubinsType type;
        public float pathLengthM, turnLengthM, straightLengthM;
        public float flightTimeSec;
        public float TurnFraction => pathLengthM > 1f ? turnLengthM / pathLengthM : 0f;

        public float energyHeightM;    // 쓸 수 있는 에너지 고도
        public float altCostM;         // Dubins 경로 소모 고도
        public float fafRequiredM;     // FAF 에서 진입단까지 남겨야 할 고도 (수면은 0)
        public float marginM;          // energyHeight - altCost - fafRequired

        public Vector2 goalXZ, thresholdXZ;
        public float goalHeadingDeg, fafDistanceM;

        // ---- 잉여 고도 소진 (수면 후보에만 의미가 있다) ----
        /// <summary>목표점에서 착륙 방향으로 폴리곤 경계까지 남은 거리 [m].</summary>
        public float remainingAlongM;
        /// <summary>그 거리가 흡수할 수 있는 에너지 고도 [m]. remainingAlong/LD - 운동에너지 항.</summary>
        public float absorbBudgetM;
        /// <summary>margin 이 예산 안에 드는가. false 면 착륙대를 지나친다.</summary>
        public bool absorbFeasible;
    }

    /// <summary>
    /// 도달성을 '기하'로 판정한다. 비행 방식을 규정하지 않는다.
    ///
    /// 이전 모델들의 결함:
    ///   점 조준   — 목표점만 보고 날아가므로 도착 시 기수 정렬 비용을 빼먹는다(과대평가).
    ///   직선 요격 — 중심선을 직선으로만 가로지르게 강제하므로
    ///               실제 조종사가 도는 곡선 선회를 금지한다(과소평가).
    /// 둘 다 내가 임의로 정한 경로 제약이었다.
    ///
    /// Dubins 경로는 최소 선회 반경 R 을 갖는 이동체가
    /// (시작 위치, 시작 기수) -> (목표 위치, 목표 기수) 로 가는 '최단' 경로다.
    /// 여섯 후보(LSL/RSR/LSR/RSL/RLR/LRL) 중 최단을 고르므로 어떤 경로도 이보다 짧을 수 없다.
    /// 따라서 여기서 나오는 여유는 '조종사가 아무리 잘해도 이보다 나을 수 없는' 기하학적 상한이다.
    /// 음수면 기량과 무관하게 불가능하다는 뜻이다.
    ///
    /// 한계(정직하게 적어 둔다):
    ///   - 반경 R 이 경로 내내 고정이다. 구간마다 뱅크를 바꾸면 더 짧아질 여지가 있으므로
    ///     뱅크를 훑어 그중 최선을 취한다.
    ///   - 켠 경우 풍속이 일정한 수평풍으로 공기 경로를 지상 좌표계에 옮긴다.
    ///   - 선회 중에도 속도를 최적 활공속도로 유지한다고 본다(아래 배율 유도의 전제).
    /// </summary>
    public static class DubinsReachability
    {
        internal static readonly float[] StandardBankLimits = { 20f, 25f, 30f, 35f, 40f, 45f, 50f };

        internal static DubinsMargin BestPlanningBank(ScenarioDefinition definition, TerrainPolygon site,
            Vector2 position, float heading, float energy, float bestLD, float bestSpeed, out float bank)
        {
            DubinsMargin best = default;
            bank = StandardBankLimits[0];
            foreach (float limit in StandardBankLimits)
                foreach (var candidate in EvaluateSite(definition, site, position, heading, energy, bestLD, bestSpeed, limit))
                    if (candidate.valid && (!best.valid || candidate.marginM > best.marginM))
                    {
                        best = candidate;
                        bank = limit;
                    }
            return best;
        }

        // =====================================================================
        // 평가
        // =====================================================================

        public static DubinsMargin Evaluate(Vector2 fromXZ, float fromHeadingDeg,
                                            float energyHeightM, float bestLD, float bestSpeed,
                                            float bankDeg, Vector2 goalXZ, float goalHeadingDeg,
                                            float fafRequiredM, Vector2 windMps = default)
        {
            var m = new DubinsMargin
            {
                bankDeg = bankDeg,
                radiusM = DubinsPath.TurnRadius(bestSpeed, bankDeg),
                turnMultiplier = DubinsPath.TurnSinkMultiplier(bankDeg),
                energyHeightM = energyHeightM,
                fafRequiredM = fafRequiredM,
                goalXZ = goalXZ,
                goalHeadingDeg = goalHeadingDeg
            };

            var path = WindKinematics.Present(windMps)
                ? DubinsPath.SolveDrifting(fromXZ, fromHeadingDeg, goalXZ, goalHeadingDeg, m.radiusM, bestSpeed, windMps)
                : DubinsPath.SolveCompass(fromXZ, fromHeadingDeg, goalXZ, goalHeadingDeg, m.radiusM);
            if (!path.valid) { m.marginM = float.NegativeInfinity; return m; }

            m.valid = true;
            m.type = path.type;
            m.pathLengthM = path.TotalLength;
            m.flightTimeSec = m.pathLengthM / bestSpeed;
            m.turnLengthM = path.TurnLength;
            m.straightLengthM = path.StraightLength;
            m.altCostM = DubinsPath.AltitudeCost(path, bestLD, bankDeg);
            m.marginM = energyHeightM - m.altCostM - fafRequiredM;
            return m;
        }

        /// <summary>진방위에서 활주로 번호 두 자리를 만든다. 표 읽기용이며 판정에는 쓰지 않는다.
        /// 주의 : 실제 활주로 번호는 자기방위(magnetic) x 10 관례라 진방위(true)에서 그대로 역산하면
        /// 자기편차만큼 어긋난다 — 실제 명칭을 안다면 RunwayLabel(site, hdg) 로 site.runwayIdentOverride 를 먼저 쓸 것.</summary>
        public static string RunwayNumber(float headingDeg)
        {
            int n = Mathf.RoundToInt(Mathf.Repeat(headingDeg, 360f) / 10f);
            if (n <= 0) n += 36;
            if (n > 36) n -= 36;
            return n.ToString("D2");
        }

        /// <summary>
        /// 착륙 방향 라벨. site 에 runwayIdentOverride(실제 공식 명칭)가 있으면 이 방향(hdg)에 진방위가 가장 가까운
        /// 쪽의 실제 명칭을 쓰고, 없으면 옛 방식대로 진방위에서 역산한다(활주로 번호는 자기방위 관례이므로 근사값이다).
        /// site.kind 만 보고 특정 공항을 하드코딩하지 않는다 — 실제 명칭을 아는 어떤 활주로에도 같은 방식으로 적용된다.
        /// </summary>
        public static string RunwayLabel(TerrainPolygon site, float hdg)
        {
            var idents = site.runwayIdentOverride;
            var hdgs = site.runwayIdentHeadingDeg;
            if (idents != null && hdgs != null && idents.Length == hdgs.Length && idents.Length > 0)
            {
                int best = 0;
                float bestDelta = float.MaxValue;
                for (int i = 0; i < idents.Length; i++)
                {
                    float delta = Mathf.Abs(Mathf.DeltaAngle(hdg, hdgs[i]));
                    if (delta < bestDelta) { bestDelta = delta; best = i; }
                }
                return idents[best];
            }
            return RunwayNumber(hdg);
        }

        /// <summary>
        /// 한 후보지의 모든 착륙 방향을 평가한다.
        ///   Runway : 진입단이 둘이므로 착륙 방향도 둘. 각각 FAF 를 목표 자세로 삼는다.
        ///   그 외   : 강처럼 진입단이 없는 착륙대는 축 방향 양쪽이 후보다.
        ///            목표점은 폴리곤 내부를 훑어 가장 유리한 곳을 기하가 고르게 한다.
        ///            FAF 는 없다(고정 진입단이 없으므로 안정화 게이트를 걸 대상이 없다).
        ///            즉 목표 자세가 곧 접지점이고 필요 잔여 고도는 0 이다.
        /// 이 분기는 kind 만 본다. 표시 이름은 보지 않는다.
        /// </summary>
        public static List<DubinsMargin> EvaluateSite(ScenarioDefinition def, TerrainPolygon site,
                                                      Vector2 fromXZ, float fromHeadingDeg,
                                                      float energyHeightM, float bestLD, float bestSpeed,
                                                      float maxBankDeg, float fafDistanceOverride = -1f,
                                                      float waterGridStepM = 250f, bool useMaximumBank = false)
        {
            // 최대뱅크 경로는 이전 판정의 재현에만 쓴다.
            float bankDeg = useMaximumBank ? maxBankDeg : GlideAutopilot.PlanningBankDeg(maxBankDeg);
            var list = new List<DubinsMargin>();
            float fafD = fafDistanceOverride >= 0f ? fafDistanceOverride : def.FafDistanceFor(site);
            Vector2 wind = def.ActiveHorizontalWind;
            bool windy = WindKinematics.Present(wind);

            if (site.kind == TerrainKind.Runway)
            {
                if (!site.TryGetRunwayEnds(out var endA, out var endB, out _)) return list;
                float reqAlt = fafD / bestLD;

                for (int i = 0; i < 2; i++)
                {
                    Vector2 thrPhysical = i == 0 ? endA : endB;
                    Vector2 far = i == 0 ? endB : endA;
                    Vector2 dir = (far - thrPhysical).normalized;
                    float hdg = Mathf.Repeat(Mathf.Atan2(dir.x, dir.y) * Mathf.Rad2Deg, 360f);
                    // [BL-005 후속] 이설 착륙대 : 판정용 임계점만 안쪽으로 옮긴다. 폴리곤 기하는 그대로다.
                    Vector2 thr = thrPhysical + dir * site.DisplacedThresholdM(hdg);
                    Vector2 faf = thr - dir * fafD;
                    float approachAlt = windy
                        ? WindKinematics.TravelTime(fafD, dir, bestSpeed, wind) * (bestSpeed / bestLD)
                        : reqAlt;

                    var m = Evaluate(fromXZ, fromHeadingDeg, energyHeightM, bestLD, bestSpeed,
                                     bankDeg, faf, hdg, approachAlt, wind);
                    m.siteName = site.displayName;
                    m.group = ScenarioDefinition.GroupOf(site);
                    m.dirLabel = "RWY " + RunwayLabel(site, hdg);
                    m.kind = site.kind;
                    m.thresholdXZ = thr;
                    m.fafDistanceM = fafD;
                    list.Add(m);
                }
            }
            else
            {
                // 축 방향 양쪽. 강은 폭이 유한하므로 축을 크게 벗어난 접지는 물리적으로 불가하다.
                float[] headings = { site.preferredHeadingDeg,
                                     Mathf.Repeat(site.preferredHeadingDeg + 180f, 360f) };

                Bounds2(site, out var lo, out var hi);
                float step = Mathf.Max(25f, waterGridStepM);   // 격자 간격 [m]

                // 잉여 고도 소진에서 빼야 할 운동에너지 항.
                //
                // Dubins 여유는 '최적 활공속도 기준' 에너지 고도다 (EnergyHeight 의 기준속도가 V_best).
                // 그런데 착륙대는 접수 속도까지 감속하면서 거리를 더 먹는다.
                // 그 몫이 (V_best^2 - V_td^2) / 2g 이고, 남은 거리 예산에서 먼저 떼어야 한다.
                //
                // 이 항을 빼지 않으면 판정이 h <= 1137 m 로 나오는데
                // 실측 경계는 750~800 m 다(T31). 빼면 782.6 m 로 실측 구간 안에 들어온다.
                float kineticBleed = (bestSpeed * bestSpeed - def.AircraftOrDefault.touchdownSpeedMps * def.AircraftOrDefault.touchdownSpeedMps)
                                     / (2f * 9.81f);

                foreach (float hdg in headings)
                {
                    var best = new DubinsMargin { marginM = float.NegativeInfinity };
                    bool haveFeasible = false;
                    for (float x = lo.x; x <= hi.x; x += step)
                        for (float z = lo.y; z <= hi.y; z += step)
                        {
                            var g = new Vector2(x, z);
                            if (!site.Contains(g)) continue;
                            var m = Evaluate(fromXZ, fromHeadingDeg, energyHeightM, bestLD, bestSpeed,
                                             bankDeg, g, hdg, 0f, wind);
                            if (!m.valid) continue;

                            m.remainingAlongM = site.DistanceAlongChannel(g, hdg);
                            if (windy)
                            {
                                float glideLoss = WindKinematics.ChannelTravelTime(site, g, hdg, bestSpeed, wind) *
                                    (bestSpeed / bestLD);
                                m.absorbBudgetM = float.IsInfinity(glideLoss)
                                    ? float.NegativeInfinity : glideLoss - kineticBleed;
                            }
                            else m.absorbBudgetM = m.remainingAlongM / Mathf.Max(0.01f, bestLD) - kineticBleed;
                            m.absorbFeasible = m.marginM >= 0f && m.marginM <= m.absorbBudgetM;

                            // 예산 안에 드는 목표점을 우선한다. 그런 점이 하나도 없으면
                            // 여유가 가장 큰 점을 남겨 '도달은 하나 지나친다' 를 표시할 수 있게 한다.
                            if (m.absorbFeasible)
                            {
                                if (!haveFeasible || m.marginM > best.marginM) { best = m; haveFeasible = true; }
                            }
                            else if (!haveFeasible && m.marginM > best.marginM) best = m;
                        }
                    if (!best.valid) continue;
                    best.siteName = site.displayName;
                    best.group = ScenarioDefinition.GroupOf(site);
                    best.dirLabel = "축 " + Mathf.RoundToInt(hdg).ToString("D3");
                    best.kind = site.kind;
                    best.thresholdXZ = best.goalXZ;
                    best.fafDistanceM = 0f;
                    list.Add(best);
                }
            }
            return list;
        }

        static void Bounds2(TerrainPolygon p, out Vector2 lo, out Vector2 hi)
        {
            lo = new Vector2(float.MaxValue, float.MaxValue);
            hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var v in p.pointsXZ)
            {
                lo = Vector2.Min(lo, v);
                hi = Vector2.Max(hi, v);
            }
        }

        /// <summary>쓸 수 있는 에너지 고도 [m]. h + (V^2 - V_best^2)/(2g).</summary>
        public static float EnergyHeight(float altitudeM, float speedMps, float bestSpeedMps)
            => altitudeM + (speedMps * speedMps - bestSpeedMps * bestSpeedMps) / (2f * 9.81f);

        // =====================================================================
        // 자체 검증 — 본 측정 전에 반드시 통과해야 한다
        // =====================================================================

        /// <summary>재현 가능한 난수 (UnityEngine.Random 은 전역 상태라 쓰지 않는다).</summary>
        struct Lcg
        {
            uint s;
            public Lcg(uint seed) { s = seed == 0 ? 1u : seed; }
            public float Next01() { s = s * 1664525u + 1013904223u; return (s >> 8) / 16777216f; }
            public float Range(float a, float b) => a + (b - a) * Next01();
        }

        public static bool SelfTest(out string report)
        {
            var sb = new StringBuilder();
            bool ok = true;
            void Check(string name, bool pass, string detail)
            {
                ok &= pass;
                sb.AppendLine($"  [{(pass ? "PASS" : "FAIL")}] {name,-42} {detail}");
            }

            sb.AppendLine("=== Dubins 구현 자체 검증 (해석적으로 검산 가능한 경우) ===");

            // A. 같은 위치·같은 기수 -> 길이 0
            {
                var r = DubinsPath.Solve(Vector2.zero, 0f, Vector2.zero, 0f, 1000f);
                Check("A 동일 자세 -> 길이 0", r.valid && r.TotalLength < 1e-2f,
                      $"길이 {(r.valid ? r.TotalLength : float.NaN):F6} m");
            }

            // B. 같은 직선 위 같은 기수 -> 길이 = 직선거리 (이론상 t=q=0 인 CSC)
            {
                float worst = 0f; DubinsType ty = DubinsType.None;
                foreach (float R in new[] { 500f, 1000f, 2500f })
                    foreach (float L in new[] { 1f, 100f, 3000f, 20000f })
                    {
                        var r = DubinsPath.Solve(Vector2.zero, 0f, new Vector2(L, 0f), 0f, R);
                        worst = Mathf.Max(worst, Mathf.Abs(r.TotalLength - L));
                        ty = r.type;
                    }
                Check("B 동일 직선·동일 기수 -> 길이 = 직선거리", worst < 1e-2f,
                      $"최대오차 {worst:E2} m, 형식 {ty}");
            }

            // C. 사분원 : (0,0)@0deg -> (R,R)@90deg 는 좌선회 90도. 길이 = pi R / 2
            {
                const float R = 1500f;
                var r = DubinsPath.Solve(Vector2.zero, 0f, new Vector2(R, R), Mathf.PI * 0.5f, R);
                float exact = Mathf.PI * R * 0.5f;
                Check("C 좌 90도 선회 -> pi R / 2", r.valid && Mathf.Abs(r.TotalLength - exact) < 1e-1f,
                      $"{r.TotalLength:F3} vs {exact:F3} m, 형식 {r.type}");
            }

            // D. 반원 : (0,0)@0deg -> (0,2R)@180deg 는 좌선회 180도. 길이 = pi R
            {
                const float R = 1500f;
                var r = DubinsPath.Solve(Vector2.zero, 0f, new Vector2(0f, 2f * R), Mathf.PI, R);
                float exact = Mathf.PI * R;
                Check("D 좌 180도 선회 -> pi R", r.valid && Mathf.Abs(r.TotalLength - exact) < 1e-1f,
                      $"{r.TotalLength:F3} vs {exact:F3} m, 형식 {r.type}");
            }

            // E. 경로를 적분해 얻은 종점이 목표 자세와 일치하는가 (여섯 공식 전부의 검산)
            {
                var rng = new Lcg(20090115u);
                float wPos = 0f, wHdg = 0f; int n = 0;
                for (int i = 0; i < 500; i++)
                {
                    float R = rng.Range(300f, 3000f);
                    var p0 = new Vector2(rng.Range(-9000f, 9000f), rng.Range(-9000f, 9000f));
                    var p1 = new Vector2(rng.Range(-9000f, 9000f), rng.Range(-9000f, 9000f));
                    float h0 = rng.Range(0f, 2f * Mathf.PI), h1 = rng.Range(0f, 2f * Mathf.PI);
                    var r = DubinsPath.Solve(p0, h0, p1, h1, R);
                    if (!r.valid) continue;
                    n++;
                    DubinsPath.EndPose(r, p0, h0, out var ep, out var eh);
                    wPos = Mathf.Max(wPos, Vector2.Distance(ep, p1) / R);
                    float dh = Mathf.Abs(Mathf.DeltaAngle(eh * Mathf.Rad2Deg, h1 * Mathf.Rad2Deg));
                    wHdg = Mathf.Max(wHdg, dh);
                }
                Check("E 경로 적분 종점 = 목표 자세 (난수 500)", n == 500 && wPos < 2e-3f && wHdg < 0.05f,
                      $"유효 {n}/500, 위치오차 <= {wPos:E2} R, 기수오차 <= {wHdg:F4} deg");
            }

            // F. 경로 길이는 직선거리 이상이다
            {
                var rng = new Lcg(1549u);
                float worst = 0f; int n = 0;
                for (int i = 0; i < 500; i++)
                {
                    float R = rng.Range(300f, 3000f);
                    var p0 = new Vector2(rng.Range(-9000f, 9000f), rng.Range(-9000f, 9000f));
                    var p1 = new Vector2(rng.Range(-9000f, 9000f), rng.Range(-9000f, 9000f));
                    float h0 = rng.Range(0f, 2f * Mathf.PI), h1 = rng.Range(0f, 2f * Mathf.PI);
                    var r = DubinsPath.Solve(p0, h0, p1, h1, R);
                    if (!r.valid) continue;
                    n++;
                    worst = Mathf.Min(worst, r.TotalLength - Vector2.Distance(p0, p1));
                }
                Check("F 경로 길이 >= 직선거리 (난수 500)", n == 500 && worst > -1e-2f,
                      $"유효 {n}/500, 최소여유 {worst:F4} m");
            }

            // G. 고른 해가 유효한 여섯 후보 중 실제로 최단인가
            {
                var rng = new Lcg(7331u);
                float worst = 0f; int n = 0, cnt = 0;
                for (int i = 0; i < 500; i++)
                {
                    float R = rng.Range(300f, 3000f);
                    var p0 = new Vector2(rng.Range(-9000f, 9000f), rng.Range(-9000f, 9000f));
                    var p1 = new Vector2(rng.Range(-9000f, 9000f), rng.Range(-9000f, 9000f));
                    float h0 = rng.Range(0f, 2f * Mathf.PI), h1 = rng.Range(0f, 2f * Mathf.PI);
                    var best = DubinsPath.Solve(p0, h0, p1, h1, R);
                    if (!best.valid) continue;
                    n++;
                    foreach (var c in DubinsPath.AllCandidates(p0, h0, p1, h1, R))
                    {
                        if (!c.valid) continue;
                        cnt++;
                        worst = Mathf.Min(worst, c.TotalLength - best.TotalLength);
                    }
                }
                Check("G 선택된 해 = 유효 후보 중 최단 (난수 500)", n == 500 && worst > -1e-2f,
                      $"검사한 후보 {cnt}개, 최소차 {worst:F4} m");
            }

            // H. 진방위 입력판 : 북쪽으로 L 만큼, 둘 다 방위 0 -> 길이 = L
            {
                const float L = 5000f;
                var r = DubinsPath.SolveCompass(Vector2.zero, 0f, new Vector2(0f, L), 0f, 1800f);
                Check("H 진방위 변환 (북 0deg 직선)", r.valid && Mathf.Abs(r.TotalLength - L) < 1e-2f,
                      $"{r.TotalLength:F4} vs {L:F0} m");
                // 방위 90(동)으로 (L,0) 도 같은 값이어야 한다
                var r2 = DubinsPath.SolveCompass(Vector2.zero, 90f, new Vector2(L, 0f), 90f, 1800f);
                Check("H2 진방위 변환 (동 90deg 직선)", r2.valid && Mathf.Abs(r2.TotalLength - L) < 1e-2f,
                      $"{r2.TotalLength:F4} vs {L:F0} m");
            }

            // I. 선회 강하 배율 (1 + n^2)/2, n = 1/cos(phi)
            {
                float m0 = DubinsPath.TurnSinkMultiplier(0f);
                float m45 = DubinsPath.TurnSinkMultiplier(45f);        // n = sqrt2 -> (1+2)/2 = 1.5
                float m60 = DubinsPath.TurnSinkMultiplier(60f);        // n = 2     -> (1+4)/2 = 2.5
                Check("I 선회 강하 배율 = (1+n^2)/2",
                      Mathf.Abs(m0 - 1f) < 1e-6f && Mathf.Abs(m45 - 1.5f) < 1e-4f &&
                      Mathf.Abs(m60 - 2.5f) < 1e-4f,
                      $"0deg={m0:F6}, 45deg={m45:F4}, 60deg={m60:F4}");
            }

            // J. 선회 반경 R = V^2/(g tan phi)
            {
                float R = DubinsPath.TurnRadius(100f, 45f);   // 10000/9.81
                Check("J 선회 반경 = V^2/(g tan phi)", Mathf.Abs(R - 10000f / 9.81f) < 1e-2f,
                      $"{R:F3} vs {10000f / 9.81f:F3} m");
            }

            sb.AppendLine($"  => {(ok ? "전부 통과" : "실패 있음")}");
            report = sb.ToString();
            return ok;
        }
    }
}
