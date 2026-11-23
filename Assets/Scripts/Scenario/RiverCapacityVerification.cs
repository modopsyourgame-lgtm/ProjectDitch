using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 강이 흡수할 수 있는 최대 진입 고도.
    ///
    /// Dubins 여유가 양수인 것이 '약한 결론' 인 이유는 잉여 고도 소진을 세지 않기 때문이다.
    /// 여기서 그 한계를 수치로 잡는다.
    ///
    /// 방법 : 허드슨강 북단에 여러 고도로, 강 축 방위로 진입시킨다.
    ///        추가 기동 없이 축을 따라 활공해 고도를 소진하고 플레어한다.
    ///        접지점이 강 폴리곤 안이면 흡수 성공, 남단을 지나쳤으면 실패다.
    ///
    /// 이 값을 넘는 진입 고도는 S 선회 등 추가 기동이 필요하다는 뜻이다.
    /// </summary>
    public static class RiverCapacityVerification
    {
        public struct EntryResult
        {
            public float entryAltM;
            public bool insideAtTouch;
            public Vector2 entryXZ, touchXZ;
            public float alongTravelM;     // 진입점에서 접지점까지 축 방향 이동
            public float flightTime, impactPitch, impactRoll, impactSink, impactSpeed, maxG;
            public string grade, touchSiteName;
            public float overshootM;       // 남단을 지난 거리 (음수면 안쪽)
        }

        public static string Verify(out float maxAbsorbableAltM)
            => Verify(HudsonScenario.Create(), out maxAbsorbableAltM);

        public static string Verify(ScenarioDefinition def, out float maxAbsorbableAltM)
        {
            var sb = new StringBuilder();
            maxAbsorbableAltM = -1f;

            sb.AppendLine("=== 강이 흡수할 수 있는 최대 진입 고도 ===");
            sb.AppendLine("  허드슨강 북단에 강 축 방위(198 deg)로 진입시키고, 추가 기동 없이");
            sb.AppendLine("  축을 따라 활공해 고도를 소진한다. 접지점이 폴리곤 안이면 흡수 성공이다.");
            sb.AppendLine();

            TerrainPolygon river = null;
            foreach (var s in def.LandingSites) if (s.kind == TerrainKind.Water) river = s;
            if (river == null) { sb.AppendLine("  허드슨 폴리곤을 찾지 못했다."); return sb.ToString(); }

            // 강 축과 양 끝
            float rad = river.preferredHeadingDeg * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));   // 북 -> 남
            float smin = float.MaxValue, smax = float.MinValue;
            foreach (var v in river.pointsXZ)
            {
                float t = Vector2.Dot(v, axis);
                smin = Mathf.Min(smin, t); smax = Mathf.Max(smax, t);
            }
            float riverLen = smax - smin;

            // 북단 안쪽 300 m 지점의 중심선 위치를 진입점으로 삼는다.
            // (경계에 딱 붙이면 첫 스텝에 폴리곤 밖으로 나갈 수 있다)
            Vector2 centroid = river.Centroid();
            float sEntry = smin + 300f;
            Vector2 perp = new Vector2(axis.y, -axis.x);
            Vector2 entryXZ = axis * sEntry + perp * Vector2.Dot(centroid, perp);

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var probe = DitchSimHarness.Create(new Vector3(0, 3000, 0), Quaternion.identity, Vector3.zero,
                                                  def.AircraftOrDefault);
                probe.EnsureGlidePolar();
                float bestLD = probe.BestGlideLD;
                float bestSpeed = probe.BestGlideSpeed();
                DitchSimHarness.Destroy(probe);

                sb.AppendLine($"  강 축 길이 = {riverLen / 1000f:F2} km,  최적 L/D = {bestLD:F2},  최적 활공속도 = {bestSpeed:F1} m/s");
                sb.AppendLine($"  이론 상한(직선 활공만) = {riverLen:F0} / {bestLD:F2} = {riverLen / bestLD:F0} m");
                sb.AppendLine($"  진입점 = ({entryXZ.x:F0}, {entryXZ.y:F0}),  진입 방위 = {river.preferredHeadingDeg:F0} deg");
                sb.AppendLine();

                sb.AppendLine(string.Format("  {0,8} {1,9} {2,10} {3,18} {4,9} {5,8} {6,8} {7,7} {8,6}",
                    "진입고도", "접지판정", "축이동[m]", "접지좌표", "초과[m]", "강하율", "속도", "최대G", "등급"));
                sb.AppendLine("  " + new string('-', 96));

                float[] alts = { 400f, 600f, 800f, 1000f, 1200f };
                foreach (float h in alts)
                {
                    var r = FlyAlongRiver(def, river, entryXZ, axis, h, bestSpeed, smax);
                    sb.AppendLine(string.Format(
                        "  {0,8:F0} {1,9} {2,10:F0} {3,18} {4,9} {5,8:F2} {6,8:F1} {7,7:F2} {8,6}",
                        h, r.insideAtTouch ? "폴리곤 안" : "폴리곤 밖", r.alongTravelM,
                        $"({r.touchXZ.x:F0}, {r.touchXZ.y:F0})",
                        r.overshootM > 0f ? $"+{r.overshootM:F0}" : $"{r.overshootM:F0}",
                        r.impactSink, r.impactSpeed, r.maxG, r.grade));
                    if (r.insideAtTouch) maxAbsorbableAltM = Mathf.Max(maxAbsorbableAltM, h);
                }

                // 경계 세밀 탐색 : 성공한 최고 고도와 실패한 최저 고도 사이를 50 m 로 좁힌다
                sb.AppendLine();
                sb.AppendLine("  --- 경계 세밀 탐색 (50 m 간격) ---");
                float lo = maxAbsorbableAltM < 0f ? 200f : maxAbsorbableAltM;
                float hi = lo + 300f;
                for (float h = lo; h <= hi + 0.1f; h += 50f)
                {
                    var r = FlyAlongRiver(def, river, entryXZ, axis, h, bestSpeed, smax);
                    sb.AppendLine(string.Format("  {0,8:F0} {1,9} 축이동 {2,7:F0} m  초과 {3,7}",
                        h, r.insideAtTouch ? "폴리곤 안" : "폴리곤 밖", r.alongTravelM,
                        r.overshootM > 0f ? $"+{r.overshootM:F0}" : $"{r.overshootM:F0}"));
                    if (r.insideAtTouch) maxAbsorbableAltM = Mathf.Max(maxAbsorbableAltM, h);
                }

                sb.AppendLine();
                sb.AppendLine($"  >>> 강이 흡수 가능한 최대 진입 고도 = {maxAbsorbableAltM:F0} m");
                sb.AppendLine("      (참고 : [10-a] 항력 장부 정리 이전 극선의 T14 완주는 550 m 로 진입해 10.70 km 를 썼다. 현 극선의 완주 값은 T14 출력을 볼 것 — 여기서 정합 여부를 단정하지 않는다.)");

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>강 축 방위를 유지한 채 활공 -> 플레어. 추가 기동 없음.</summary>
        static EntryResult FlyAlongRiver(ScenarioDefinition def, TerrainPolygon river,
                                         Vector2 entryXZ, Vector2 axis, float altM,
                                         float speedMps, float sMaxSouth)
        {
            var res = new EntryResult { entryAltM = altM, entryXZ = entryXZ };

            float headingDeg = river.preferredHeadingDeg;
            var wind = def.ActiveHorizontalWind;
            bool windy = WindKinematics.Present(wind);
            if (windy) headingDeg = WindKinematics.CrabHeading(headingDeg, speedMps, wind);
            var rot = Quaternion.Euler(0f, headingDeg, 0f);
            var pos = new Vector3(entryXZ.x, altM, entryXZ.y);
            var vel = (rot * Vector3.forward).normalized * speedMps;
            if (windy) vel += def.ActiveWindWorld;

            var ac = DitchSimHarness.Create(pos, rot, vel, def.AircraftOrDefault);
            ac.AmbientWindWorld = def.ActiveWindWorld;
            ac.EnsureGlidePolar();
            ac.elevatorTrimDeg = ac.BestGlideTrimDeg;
            Physics.SyncTransforms();
            ac.ResetRun();

            var host = new GameObject("RiverTerrain");
            var tf = host.AddComponent<TerrainField>();
            tf.Build(def);

            var ap = new GlideAutopilot(ac) { maxBankDeg = 25f };
            var run = new RunResult();

            // 강은 굽어 있다. 고정 방위로 직진하면 굽은 수로를 가로질러
            // 고도와 무관하게 옆으로 벗어난다(400 m 진입이 동쪽으로 700 m 벗어났다).
            // 중심선 위 전방 주시점을 따라간다.
            river.TryGetStripCenterline(out Vector2[] centerline);

            while (!ac.HasTouched && ac.SimTime < 400f)
            {
                if (ac.LowestPointAltitude() <= 30f) ap.Flare(10f);
                else if (centerline != null)
                {
                    Vector3 cp = ac.Rb.worldCenterOfMass;
                    Vector2 aim = LookAheadOnCenterline(centerline, new Vector2(cp.x, cp.z), axis, LookAheadM);
                    ap.SteerToPoint(new Vector3(aim.x, 0f, aim.y));
                }
                else ap.SteerToGroundTrack(river.preferredHeadingDeg);
                DitchSimHarness.Step(ac, run);
            }

            Vector3 p = ac.Rb.worldCenterOfMass;
            res.touchXZ = new Vector2(p.x, p.z);
            res.insideAtTouch = river.Contains(res.touchXZ);
            res.alongTravelM = Vector2.Dot(res.touchXZ, axis) - Vector2.Dot(entryXZ, axis);
            res.overshootM = Vector2.Dot(res.touchXZ, axis) - sMaxSouth;
            res.flightTime = ac.SimTime;
            res.impactPitch = ac.ImpactPitchDeg;
            res.impactRoll = ac.ImpactRollDeg;
            res.impactSink = ac.ImpactSinkRate;
            res.impactSpeed = ac.ImpactAirspeed;
            res.maxG = ac.MaxDecelG;
            res.grade = ac.Grade();
            res.touchSiteName = tf.Classify(p, out string n) == TerrainKind.Water ? n : n;

            Object.DestroyImmediate(host);
            DitchSimHarness.Destroy(ac);
            return res;
        }

        /// <summary>
        /// 흡수 예산 판정이 T31 의 실측 경계를 재현하는가.
        ///
        ///   판정 : 0 &lt;= margin &lt;= remainingAlong / L_D_best - (V_best^2 - V_td^2)/2g
        ///
        /// 운동에너지 항이 왜 필요한가:
        ///   Dubins 여유는 '최적 활공속도 기준' 에너지 고도다. 목표점에 V_best 로 도착한다는 뜻이다.
        ///   그런데 착륙대는 접수 속도(77.4 m/s)까지 감속하며 거리를 더 먹는다.
        ///   그 몫을 남은 거리 예산에서 먼저 떼지 않으면 예산을 과대평가한다.
        /// </summary>
        public static string VerifyAbsorbCriterion() => VerifyAbsorbCriterion(out _, out _, out _);

        /// <summary>황금값 검증이 판정 예산과 실측 경계를 읽을 수 있게 돌려준다.</summary>
        public static string VerifyAbsorbCriterion(out float budgetM, out float lastOkM, out float firstFailM)
            => VerifyAbsorbCriterion(HudsonScenario.Create(), out budgetM, out lastOkM, out firstFailM);

        public static string VerifyAbsorbCriterion(ScenarioDefinition def, out float budgetM, out float lastOkM, out float firstFailM)
        {
            budgetM = lastOkM = firstFailM = float.NaN;
            var sb = new StringBuilder();
            sb.AppendLine("=== 흡수 예산 판정의 실측 재현 검증 ===");

            TerrainPolygon river = null;
            foreach (var s in def.LandingSites) if (s.kind == TerrainKind.Water) river = s;
            if (river == null) { sb.AppendLine("  허드슨 폴리곤을 찾지 못했다."); return sb.ToString(); }

            float rad = river.preferredHeadingDeg * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(rad), Mathf.Cos(rad));
            float smin = float.MaxValue, smax = float.MinValue;
            foreach (var v in river.pointsXZ)
            {
                float t = Vector2.Dot(v, axis);
                smin = Mathf.Min(smin, t); smax = Mathf.Max(smax, t);
            }
            Vector2 centroid = river.Centroid();
            Vector2 perp = new Vector2(axis.y, -axis.x);
            Vector2 entryXZ = axis * (smin + 300f) + perp * Vector2.Dot(centroid, perp);

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var probe = DitchSimHarness.Create(new Vector3(0, 3000, 0), Quaternion.identity, Vector3.zero,
                                                  def.AircraftOrDefault);
                probe.EnsureGlidePolar();
                float bestLD = probe.BestGlideLD;
                float bestSpeed = probe.BestGlideSpeed();
                DitchSimHarness.Destroy(probe);

                float ke = (bestSpeed * bestSpeed - def.AircraftOrDefault.touchdownSpeedMps * def.AircraftOrDefault.touchdownSpeedMps) / (2f * 9.81f);
                float rayRemain = river.DistanceToBoundaryAlong(entryXZ, river.preferredHeadingDeg);
                float remaining = river.DistanceAlongChannel(entryXZ, river.preferredHeadingDeg);
                var wind = def.ActiveHorizontalWind;
                bool windy = WindKinematics.Present(wind);
                float glideLoss = windy
                    ? WindKinematics.ChannelTravelTime(river, entryXZ, river.preferredHeadingDeg, bestSpeed, wind) *
                        (bestSpeed / bestLD) : remaining / bestLD;
                // Keep the pre-wind expression intact. Storing its quotient first shifted the Legacy result by one ULP.
                float budget = windy ? glideLoss - ke : remaining / bestLD - ke;
                budgetM = budget;

                sb.AppendLine($"  진입점 = ({entryXZ.x:F0}, {entryXZ.y:F0}),  착륙 방위 = {river.preferredHeadingDeg:F0} deg");
                sb.AppendLine($"  최적 L/D = {bestLD:F2},  최적 활공속도 = {bestSpeed:F1} m/s,  접수 속도 = {def.AircraftOrDefault.touchdownSpeedMps:F1} m/s");
                sb.AppendLine($"  운동에너지 항 = ({bestSpeed:F1}^2 - {def.AircraftOrDefault.touchdownSpeedMps:F1}^2)/(2g) = {ke:F1} m");
                sb.AppendLine($"  남은 거리 : 직선 광선 {rayRemain:F0} m,  수로 따라 {remaining:F0} m   <- 수로 기준을 쓴다");
                sb.AppendLine("    (직선 광선은 굽은 띠에서 옆으로 빠져나가 크게 과소평가한다)");
                sb.AppendLine();
                sb.AppendLine($"  운동에너지 항 없이 : h <= {glideLoss:F1} m");
                sb.AppendLine($"  운동에너지 항 포함 : h <= {glideLoss:F1} - {ke:F1} = {budget:F1} m   <- 채택");
                sb.AppendLine();

                // 진입점을 목표로 삼으면 Dubins 경로 길이 0, 즉 margin = 진입 고도.
                // 실측값은 하드코딩하지 않고 이 자리에서 실제로 날려 얻는다.
                // (앞 판에서는 낡은 상수 표를 들고 있다가 예산이 197 m 로 틀렸는데도
                //  "실측 구간 안에 있다" 는 결론을 그대로 출력했다.)
                sb.AppendLine("  [판정 vs 실측] 진입점에서 시작하므로 Dubins 경로 길이 = 0, 즉 margin = 진입 고도");
                sb.AppendLine(string.Format("  {0,8} {1,10} {2,12} {3,12} {4,12}",
                    "진입[m]", "margin", "예산[m]", "판정", "실측"));
                sb.AppendLine("  " + new string('-', 58));

                float lastOk = -1f, firstFail = -1f;
                int agree = 0, total = 0;
                for (float h = 400f; h <= 1200.1f; h += 50f)
                {
                    var rr = FlyAlongRiver(def, river, entryXZ, axis, h, bestSpeed, smax);
                    bool pred = h >= 0f && h <= budget;
                    if (rr.insideAtTouch) lastOk = h;
                    else if (firstFail < 0f && lastOk > 0f) firstFail = h;
                    total++;
                    if (pred == rr.insideAtTouch) agree++;
                    sb.AppendLine(string.Format("  {0,8:F0} {1,10:F0} {2,12:F1} {3,12} {4,12}",
                        h, h, budget, pred ? "흡수 가능" : "지나침",
                        rr.insideAtTouch ? "폴리곤 안" : "폴리곤 밖"));
                }

                bool inBracket = firstFail > 0f && budget >= lastOk - 100f && budget <= firstFail + 50f;
                lastOkM = lastOk; firstFailM = firstFail;
                sb.AppendLine();
                sb.AppendLine($"  판정-실측 일치 : {agree}/{total} 개 지점");
                sb.AppendLine($"  >>> 판정 경계 {budget:F1} m  vs  실측 구간 [{lastOk:F0}, {firstFail:F0}]");
                sb.AppendLine($"      오차 : 마지막 성공 대비 {budget - lastOk:+0.0;-0.0} m, " +
                              $"첫 실패 대비 {budget - firstFail:+0.0;-0.0} m");
                sb.AppendLine($"      {(inBracket ? "재현 성공" : "재현 실패 - 원인 분석 필요")}" +
                              (budget < lastOk ? " (보수적 : 실제보다 낮게 잡는다)" : ""));

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        public const float LookAheadM = 2000f;

        /// <summary>
        /// 중심선 위에서 현재 위치보다 축 방향으로 lookAhead 만큼 앞선 점.
        /// 꺾은선을 따라 보간하므로 굽은 수로도 따라간다.
        /// [14-b] ScenarioVerification.FlyStraight 도 진입 후 굽은 수로를 따라갈 때 이 함수를 재사용한다
        /// (원래 여기 전용이었으나 같은 문제라 새로 만들지 않았다) — public 으로 열었다.
        /// </summary>
        public static Vector2 LookAheadOnCenterline(Vector2[] cl, Vector2 pos, Vector2 axis, float lookAhead)
        {
            float sNow = Vector2.Dot(pos, axis);
            float sWant = sNow + lookAhead;
            for (int i = 0; i + 1 < cl.Length; i++)
            {
                float s0 = Vector2.Dot(cl[i], axis), s1 = Vector2.Dot(cl[i + 1], axis);
                if (s1 <= s0) continue;
                if (sWant >= s0 && sWant <= s1)
                    return Vector2.Lerp(cl[i], cl[i + 1], (sWant - s0) / (s1 - s0));
            }
            // 축 방향으로 중심선 끝을 지났으면 마지막 구간을 연장한다.
            Vector2 a = cl[cl.Length - 2], b = cl[cl.Length - 1];
            Vector2 d = (b - a).normalized;
            float sEnd = Vector2.Dot(b, axis), da = Vector2.Dot(d, axis);
            return da > 1e-3f ? b + d * ((sWant - sEnd) / da) : b;
        }

        // =====================================================================
        // Dubins HUD 비용 측정
        // =====================================================================
        public static string VerifyHudCost(out float fullMs, out float chosenIntervalSec)
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== HUD Dubins 여유 계산 비용 ===");
            sb.AppendLine("  후보 10개(착륙 방향) x 뱅크 7단계. 수면 후보는 폴리곤 내부를 격자로 훑는다.");
            sb.AppendLine();

            float[] banks = { 20f, 25f, 30f, 35f, 40f, 45f, 50f };
            fullMs = 0f;

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var ac = DitchSimHarness.Create(def.StartPositionWorld, def.StartRotation, def.StartVelocityWorld,
                                                def.AircraftOrDefault);
                ac.EnsureGlidePolar();
                float bestLD = ac.BestGlideLD, bestSpeed = ac.BestGlideSpeed();
                float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);
                Vector2 xz = def.startPositionXZ;
                float track = def.startHeadingDeg;

                sb.AppendLine(string.Format("  {0,-14} {1,12} {2,12} {3,14}",
                    "수면 격자[m]", "1회[ms]", "60fps 예산", "필요 주기[s]"));
                sb.AppendLine("  " + new string('-', 56));

                float chosen = 0.5f, chosenCost = 0f;
                foreach (float grid in new[] { 250f, 500f, 1000f })
                {
                    // 워밍업
                    Measure(def, xz, track, he, bestLD, bestSpeed, banks, grid);
                    float best = float.MaxValue;
                    for (int i = 0; i < 3; i++)
                        best = Mathf.Min(best, Measure(def, xz, track, he, bestLD, bestSpeed, banks, grid));

                    if (Mathf.Approximately(grid, 250f)) fullMs = best;
                    if (Mathf.Approximately(grid, 500f)) chosenCost = best;

                    // 프레임 시간의 5 % 이하로 유지하려면 필요한 최소 주기
                    float needInterval = best / (16.7f * 0.05f) / 1000f;
                    sb.AppendLine(string.Format("  {0,-14:F0} {1,12:F2} {2,12} {3,14:F3}",
                        grid, best, best <= 16.7f ? "안에 듦" : "초과", needInterval));
                }

                // 수면/활주로 분해
                float rwOnly = MeasureRunwaysOnly(def, xz, track, he, bestLD, bestSpeed, banks);
                sb.AppendLine();
                sb.AppendLine($"  분해 : 활주로 8방향만 = {rwOnly:F3} ms,  " +
                              $"수면 격자(250 m)가 나머지 {fullMs - rwOnly:F2} ms 를 차지한다");

                // 주기 결정
                chosenIntervalSec = 0.5f;
                chosen = chosenIntervalSec;
                sb.AppendLine();
                sb.AppendLine("  [주기 결정]");
                sb.AppendLine($"    60 fps 프레임 예산 = 16.7 ms. 전체 계산(격자 500 m) = {chosenCost:F2} ms.");
                sb.AppendLine($"    매 프레임 돌리면 프레임의 {chosenCost / 16.7f * 100f:F1} % 를 먹는다.");
                sb.AppendLine($"    채택 주기 = {chosenIntervalSec:F2} s -> 평균 부하 " +
                              $"{chosenCost / (chosenIntervalSec * 1000f) * 100f:F3} % (한 번에 {chosenCost:F2} ms 히치).");
                sb.AppendLine("    근거 : 여유는 에너지 고도에서 나오고 그 변화율은 실측 4.6~11 m/s 다.");
                sb.AppendLine($"           {chosenIntervalSec:F2} s 주기면 표시값이 최대 {11f * chosenIntervalSec:F1} m 뒤처지는데,");
                sb.AppendLine("           여유가 수백 m 규모이므로 판정(부호)을 바꿀 수 없는 크기다.");
                sb.AppendLine("    수면 격자는 실행 중 500 m 를 쓴다(검증은 250 m). 이 차이의 영향은 아래 참조.");

                // 격자 성김의 정확도 비용
                float m250 = BestWaterMargin(def, xz, track, he, bestLD, bestSpeed, banks, 250f);
                float m500 = BestWaterMargin(def, xz, track, he, bestLD, bestSpeed, banks, 500f);
                float m1000 = BestWaterMargin(def, xz, track, he, bestLD, bestSpeed, banks, 1000f);
                sb.AppendLine();
                sb.AppendLine("  [격자 성김의 정확도 비용] 허드슨 여유 [m]");
                sb.AppendLine($"    250 m 격자 : {m250:F1}   500 m : {m500:F1} (차 {m500 - m250:+0.0;-0.0})   " +
                              $"1000 m : {m1000:F1} (차 {m1000 - m250:+0.0;-0.0})");
                sb.AppendLine("    격자를 성기게 하면 최적 진입점을 덜 촘촘히 찾으므로 여유가 과소평가된다");
                sb.AppendLine("    (보수적 방향이라 '불가' 를 '가능' 으로 뒤집지 않는다).");

                DitchSimHarness.Destroy(ac);
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        static float Measure(ScenarioDefinition def, Vector2 xz, float track, float he,
                             float bestLD, float bestSpeed, float[] banks, float grid)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var site in def.LandingSites)
                foreach (float b in banks)
                    DubinsReachability.EvaluateSite(def, site, xz, track, he, bestLD, bestSpeed, b, -1f, grid);
            sw.Stop();
            return (float)sw.Elapsed.TotalMilliseconds;
        }

        static float MeasureRunwaysOnly(ScenarioDefinition def, Vector2 xz, float track, float he,
                                        float bestLD, float bestSpeed, float[] banks)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int rep = 0; rep < 10; rep++)
                foreach (var site in def.LandingSites)
                {
                    if (site.kind != TerrainKind.Runway) continue;
                    foreach (float b in banks)
                        DubinsReachability.EvaluateSite(def, site, xz, track, he, bestLD, bestSpeed, b);
                }
            sw.Stop();
            return (float)sw.Elapsed.TotalMilliseconds / 10f;
        }

        static float BestWaterMargin(ScenarioDefinition def, Vector2 xz, float track, float he,
                                     float bestLD, float bestSpeed, float[] banks, float grid)
        {
            float best = float.NegativeInfinity;
            foreach (var site in def.LandingSites)
            {
                if (site.kind != TerrainKind.Water) continue;
                foreach (float b in banks)
                    foreach (var m in DubinsReachability.EvaluateSite(def, site, xz, track, he,
                             bestLD, bestSpeed, b, -1f, grid))
                        if (m.valid) best = Mathf.Max(best, m.marginM);
            }
            return best;
        }
    }
}
