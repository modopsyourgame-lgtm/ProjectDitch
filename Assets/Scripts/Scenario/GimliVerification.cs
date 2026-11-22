using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 김리 시나리오 검증 — [8] 지형·시작 상태 기하, [9] Dubins 도달성 판정.
    /// 허드슨 검증과 같은 함수(DubinsVerification)를 시나리오만 바꿔 돌린다. 김리 전용 판정 코드는 없다.
    /// 결과를 사고 기록에 맞추려고 조정하는 값은 없다. what-if 표는 해석용이며 시나리오 데이터를 바꾸지 않는다.
    /// </summary>
    public static class GimliVerification
    {
        const float NM = 1852f;

        static TerrainField MakeTerrain(ScenarioDefinition def, out GameObject host)
        {
            host = new GameObject("VerifyTerrainGimli");
            var tf = host.AddComponent<TerrainField>();
            tf.Build(def);
            return tf;
        }

        // =====================================================================
        // [8] 지형 데이터와 시작 상태
        // =====================================================================
        public static string VerifyGeometry(out TerrainKind startKind, out float bestLD, out float bestSpeedTas)
        {
            var def = GimliScenario.Create();
            var spec = def.AircraftOrDefault;
            var sb = new StringBuilder();
            sb.AppendLine("=== [8] 김리 시나리오 : 지형 데이터와 시작 상태 ===");
            sb.AppendLine($"시나리오 : {def.displayName}  (모든 좌표는 근사값, 지도·공항도 검증 필요)");
            sb.AppendLine($"기체 : {spec.displayName}  질량 {spec.massKg:F0} kg");

            float rho = Atmosphere.Density(def.startAltitudeM);
            float ias = def.startAirspeedMps * Mathf.Sqrt(rho / 1.225f);
            sb.AppendLine($"시작 : 좌표 ({def.startPositionXZ.x:F0}, {def.startPositionXZ.y:F0}) m, 고도 {def.startAltitudeM:F0} m " +
                          $"({def.startAltitudeM / 0.3048f:F0} ft), 속도 {def.startAirspeedMps:F1} m/s TAS " +
                          $"(모델 대기 rho = {rho:F4} -> {ias:F1} m/s = {ias * 1.94384f:F0} kt IAS), 방위 {def.startHeadingDeg:F1} deg, 시각 {def.startClockTime}");
            sb.AppendLine("  근거 : 조사 보고서 — 양 엔진 정지 시 35,000 ft, 위니펙 65 마일, 김리 45 마일 (해리로 읽음). 41,000 ft 는 첫 경고 시점이라 쓰지 않았다.");

            // 기록의 두 거리가 데이터에서 재현되는지
            float dYwg = Vector2.Distance(def.startPositionXZ, GimliScenario.WinnipegArpXZ);
            float dGim = Vector2.Distance(def.startPositionXZ, GimliScenario.Gimli32LCenterXZ);
            sb.AppendLine($"  시작점 -> 위니펙 ARP {dYwg / 1000f:F1} km = {dYwg / NM:F1} NM (기록 65),  -> 김리 32L {dGim / 1000f:F1} km = {dGim / NM:F1} NM (기록 45)");
            sb.AppendLine($"  위니펙 ARP -> 김리 32L {Vector2.Distance(GimliScenario.WinnipegArpXZ, GimliScenario.Gimli32LCenterXZ) / NM:F1} NM");
            sb.AppendLine();

            sb.AppendLine("  규모 (표시 전용) :");
            sb.AppendLine($"    격자 {def.palette.gridSpacingM:F0} m, 굵은 선 {def.palette.gridMajorEvery} 칸마다 ({def.palette.gridSpacingM * def.palette.gridMajorEvery / 1000f:F0} km), " +
                          $"카메라 farClip {def.palette.cameraFarClipM / 1000f:F0} km");
            {
                // farClip 근거 : 시작점에서 가장 먼 지형 정점 + 열린 수면 패드 12 km
                float far = 0f; string farName = "";
                foreach (var p in def.polygons)
                    foreach (var v in p.pointsXZ)
                    {
                        float dd = Vector2.Distance(def.startPositionXZ, v);
                        if (dd > far) { far = dd; farName = p.displayName; }
                    }
                sb.AppendLine($"    시작점에서 가장 먼 지형 정점 : {farName} {far / 1000f:F0} km, + 열린 수면 패드 12 km = {(far + 12000f) / 1000f:F0} km " +
                              $"-> farClip {def.palette.cameraFarClipM / 1000f:F0} km 는 {(def.palette.cameraFarClipM >= far + 12000f ? "충분" : "부족")}");
            }
            sb.AppendLine();

            var tf = MakeTerrain(def, out var host);
            var below = new Vector3(def.startPositionXZ.x, 0f, def.startPositionXZ.y);
            startKind = tf.Classify(below, out string name);
            sb.AppendLine($"  시작 지점 바로 아래 : {name} ({startKind})  -> {(startKind == TerrainKind.Land ? "Land — 올바름 (매니토바 평원)" : "Land 가 아님 — 육지 폴리곤이 덮지 못함")}");
            sb.AppendLine("  지형 폴리곤 목록 :");
            foreach (var p in def.polygons)
                sb.AppendLine($"    {p.displayName,-14} {p.kind,-8} 정점 {p.pointsXZ.Length,3}개  후보지 {(p.isLandingSite ? "예" : "아니오")}  " +
                              $"그룹 {ScenarioDefinition.GroupOf(p),-8} 권장방위 {p.preferredHeadingDeg:F1} deg");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DubinsVerification.Probe(def, out bestLD, out bestSpeedTas);
                float alt = def.startAltitudeM;
                sb.AppendLine($"  최적 L/D = {bestLD:F2},  시작 고도의 최적 활공속도 = {bestSpeedTas:F1} m/s TAS,  " +
                              $"도달 가능 거리(고도만) = {bestLD:F2} x {alt:F0} m = {bestLD * alt / 1000f:F1} km = {bestLD * alt / NM:F1} NM");
                sb.AppendLine(string.Format("  {0,-14} {1,8} {2,12} {3,10} {4,12} {5,10}",
                    "후보지", "종류", "직선거리[km]", "[NM]", "필요 L/D", "판정(직선)"));
                sb.AppendLine("  " + new string('-', 72));
                foreach (var site in def.LandingSites)
                {
                    float d = TerrainField.DistanceToSite(def.StartPositionWorld, site);
                    float need = d / alt;
                    sb.AppendLine(string.Format("  {0,-14} {1,8} {2,12:F2} {3,10:F1} {4,12:F2} {5,10}",
                        site.displayName, site.kind == TerrainKind.Runway ? "활주로" : site.kind == TerrainKind.Water ? "수면" : "육지",
                        d / 1000f, d / NM, need, need <= bestLD ? "도달 가능" : "도달 불가"));
                }
            }
            Object.DestroyImmediate(host);
            return sb.ToString();
        }

        // =====================================================================
        // [9] Dubins 판정
        // =====================================================================
        public struct DubinsSummary
        {
            public float bestLD, bestSpeedTas, energyHeightM, wingOnlyLD;
            public string[] labels;          // 착륙 방향 8 개
            public float[] marginModel;      // 모델 L/D, h_e 그대로
            public float winnipegBest, gimliBest;
            public float winnipegAtLD12, gimliAtLD12;             // what-if : L/D = 12 (김리 실측)
            public float winnipegNoKinetic, gimliNoKinetic;       // what-if : 운동에너지 보너스 없이 (h_e = h)
            public float winnipegAtLD12NoKinetic;
        }

        public static string VerifyDubins(out DubinsSummary s, bool useMaximumBank = false)
        {
            var def = GimliScenario.Create();
            var spec = def.AircraftOrDefault;
            s = new DubinsSummary();
            var sb = new StringBuilder();
            sb.AppendLine("=== [9] 김리 시나리오 : Dubins 도달성 판정 (허드슨과 같은 함수, 시나리오만 교체) ===");
            sb.AppendLine("  주의 : 방향 표기 'RWY nn' 은 진방위에서 만든 번호라 1983 년 자기방위 표기(14/32, 13/31, 18/36) 와 한 단위 다르다.");
            sb.AppendLine("         RWY 33 = 1983 년 32 방향(NW 착륙), RWY 15 = 14 방향, RWY 32 = 31, RWY 14 = 13, RWY 19 = 18, RWY 01 = 36.");
            sb.AppendLine();

            sb.Append(DubinsVerification.VerifyDubinsReachability(def, out var groupBest, out var best, useMaximumBank));
            sb.AppendLine();

            s.labels = new string[best.Count];
            s.marginModel = new float[best.Count];
            for (int i = 0; i < best.Count; i++)
            {
                s.labels[i] = $"{best[i].siteName} {best[i].dirLabel}";
                s.marginModel[i] = best[i].valid ? best[i].marginM : float.NaN;
            }
            s.winnipegBest = groupBest.TryGetValue("위니펙", out var w) ? w : float.NaN;
            s.gimliBest = groupBest.TryGetValue("김리", out var g) ? g : float.NaN;

            // ---- what-if : 같은 기하에서 L/D 와 에너지 가정만 바꾼다 (시나리오 데이터는 그대로) ----
            float k = 1f / (Mathf.PI * spec.aspectRatio * spec.oswald);
            s.wingOnlyLD = 1f / (2f * Mathf.Sqrt(spec.cd0 * k));

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DubinsVerification.Probe(def, out s.bestLD, out s.bestSpeedTas);
                s.energyHeightM = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, s.bestSpeedTas);
                float kinetic = s.energyHeightM - def.startAltitudeM;

                sb.AppendLine("  [what-if] 같은 기하·같은 시작점에서 L/D 와 에너지 가정만 바꾼 공항 대표 여유 [m] (해석용, 데이터 변경 아님)");
                sb.AppendLine($"    모델 L/D {s.bestLD:F2} / 날개 단독 공식 {s.wingOnlyLD:F2} (사용자 인용 15.9) / 김리 실측 12.0");
                sb.AppendLine($"    h_e = {s.energyHeightM:F0} m = 고도 {def.startAltitudeM:F0} + 운동에너지 항 {kinetic:+0;-0} m " +
                              $"(220 kt IAS = {def.startAirspeedMps:F0} m/s TAS 가 모델 V_best {s.bestSpeedTas:F0} m/s TAS 보다 빠른 몫)");
                sb.AppendLine(string.Format("    {0,-22} {1,14} {2,14} {3,14} {4,14}",
                    "L/D 가정", "위니펙(h_e)", "김리(h_e)", "위니펙(h만)", "김리(h만)"));
                sb.AppendLine("    " + new string('-', 80));

                var lds = new[] { ("모델 " + s.bestLD.ToString("F2"), s.bestLD), ("날개 단독 " + s.wingOnlyLD.ToString("F2"), s.wingOnlyLD), ("김리 실측 12.00", 12f) };
                foreach (var (label, ld) in lds)
                {
                    GroupBestAt(def, s.energyHeightM, ld, s.bestSpeedTas, useMaximumBank, out float wE, out float gE);
                    GroupBestAt(def, def.startAltitudeM, ld, s.bestSpeedTas, useMaximumBank, out float wH, out float gH);
                    sb.AppendLine(string.Format("    {0,-22} {1,14} {2,14} {3,14} {4,14}",
                        label, $"{wE:+0;-0}", $"{gE:+0;-0}", $"{wH:+0;-0}", $"{gH:+0;-0}"));
                    if (ld == 12f) { s.winnipegAtLD12 = wE; s.gimliAtLD12 = gE; s.winnipegAtLD12NoKinetic = wH; }
                    if (ld == s.bestLD) { s.winnipegNoKinetic = wH; s.gimliNoKinetic = gH; }
                }
                sb.AppendLine();
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }

            // ---- 해석 : 전부 위 수치에서 분기 ----
            // '0 에 가까운 양수' 의 폭은 시작 고도의 10 % (약 1,000 m = L/D 12 로 12 km, 6.5 NM) 로 잡는다. 판정 임계가 아니라 읽기 기준이다.
            float nearZero = 0.1f * def.startAltitudeM;
            string Verdict(float m) => float.IsNaN(m) ? "해 없음"
                                    : m > nearZero ? $"여유 있게 도달 가능 (> {nearZero:F0} m)"
                                    : m >= 0f ? $"0 에 가까운 양수 (0 ~ {nearZero:F0} m, 한계적)"
                                    : "음수 — 기하학적으로 불가능";
            sb.AppendLine("  [해석 — 수치에서 분기]");
            sb.AppendLine($"    김리 대표 여유 {s.gimliBest:+0;-0} m -> {(s.gimliBest > nearZero ? "명확한 양수, 도달 가능" : s.gimliBest > 0f ? "양수이나 한계적 — 데이터 점검 필요" : "양수가 아님 — 데이터 오류 의심")}.");
            sb.AppendLine($"    위니펙 대표 여유 {s.winnipegBest:+0;-0} m (모델 L/D {s.bestLD:F2}, h_e {s.energyHeightM:F0} m) -> {Verdict(s.winnipegBest)}.");
            sb.AppendLine($"      what-if L/D 12 : {s.winnipegAtLD12:+0;-0} m (h_e) -> {Verdict(s.winnipegAtLD12)} ;  " +
                          $"{s.winnipegAtLD12NoKinetic:+0;-0} m (고도만) -> {Verdict(s.winnipegAtLD12NoKinetic)}");
            if (s.winnipegBest > nearZero)
            {
                sb.AppendLine("    => 결론 : 모델 클린 극선의 L/D 로는 위니펙이 여유 있게 닿아 부기장이 위니펙을 기각한 결정을 재현하지 못한다.");
                sb.AppendLine("       따라서 풍차 회전 엔진 항력 모델링은 선택 사항이 아니라 필수 조건이다.");
                sb.AppendLine($"       운동에너지 항 {s.energyHeightM - def.startAltitudeM:+0;-0} m 도 모델 V_best({s.bestSpeedTas * Mathf.Sqrt(Atmosphere.Density(def.startAltitudeM) / 1.225f) * 1.94384f:F0} kt IAS) 가 " +
                              "실기보다 낮아서 생긴 값이므로, 극선 자체(CD0 배분)의 재검토가 함께 필요하다.");
            }
            else
                sb.AppendLine("    => 모델 L/D 로 기록(위니펙 불가)이 재현된다. 풍차 항력 없이도 판정이 맞는다.");
            return sb.ToString();
        }

        /// <summary>주어진 에너지 고도·L/D 로 모든 후보의 뱅크별 최선을 취해 공항 대표값을 낸다.</summary>
        static void GroupBestAt(ScenarioDefinition def, float he, float ld, float bestSpeed, bool useMaximumBank,
                                out float winnipeg, out float gimli)
        {
            winnipeg = float.NegativeInfinity; gimli = float.NegativeInfinity;
            foreach (var site in def.LandingSites)
                foreach (float b in DubinsVerification.Banks)
                    foreach (var m in DubinsReachability.EvaluateSite(def, site, def.startPositionXZ, def.startHeadingDeg,
                                                                      he, ld, bestSpeed, b, useMaximumBank: useMaximumBank))
                    {
                        if (!m.valid) continue;
                        if (m.group == "위니펙") winnipeg = Mathf.Max(winnipeg, m.marginM);
                        else if (m.group == "김리") gimli = Mathf.Max(gimli, m.marginM);
                    }
        }
    }
}
