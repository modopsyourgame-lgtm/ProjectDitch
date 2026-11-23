using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Ditching.Scenario;
using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 황금값 검증.
    ///
    /// 기체 제원을 데이터로 빼는 작업은 '값을 바꾸는' 작업이 아니라 '값이 흐르는 배관을 바꾸는' 작업이다.
    /// 따라서 배관을 바꾼 뒤 A320 데이터로 돌리면 모든 물리 검증 결과가
    /// 배관을 바꾸기 전과 **비트 단위로** 같아야 한다.
    ///
    /// 이 클래스는 배관을 바꾸기 전에 현재 코드에서 나온 값을 상수로 박아 두고,
    /// 이후 매 실행마다 같은 값이 나오는지 허용 오차 1e-6 으로 비교한다.
    ///
    /// 절차(검증은 먼저 실패시켜라 규칙):
    ///   1. 현재 코드에서 Measure() 를 돌려 상수를 채우고 통과를 확인한다.
    ///   2. 배관을 바꾼다.
    ///   3. 일부러 spec 값 하나를 바꿔 여기가 실패하는 것을 확인한다.
    ///   4. 되돌리고 통과를 확인한다.
    /// </summary>
    public static class GoldenValues
    {
        public const float Tolerance = 1e-6f;

        public struct Snapshot
        {
            // T2 / T2A 활공
            public float bestLD, bestSpeedMps, bestTrimDeg, glideRatioMeasured;
            // T3 실속
            public float stallStaticPeakAlphaDeg, stallDynamicPeakAlphaDeg;
            // T6 조합표 최대 G (P0/R0, P0/R10, P6/R0, P6/R10, P10/R0, P10/R10, P20/R0, P20/R10)
            public float[] matrixMaxG;
            // T5 결정론
            public bool deterministic;
            // T22 Dubins 대표 여유
            public float dubinsHudsonM, dubinsLgaM, dubinsTebM;
            // T25 라과디아 지연 교차
            public float lgaDelayCrossSec;
            // T14 완주
            public float fullRunTouchX, fullRunTouchZ, fullRunFlightTime;
            public string fullRunGrade;
            // T31 / T32 흡수
            public float riverMaxAbsorbM, absorbBudgetM, absorbLastOkM, absorbFirstFailM;
        }

        // =====================================================================
        // A320 황금값 '이전' — 2026-09-14, 기체 제원을 데이터로 빼기 직전의 코드에서 측정.
        //
        // 이 값은 [10-a] 항력 장부 정리(BL-002) 이전의 극선, 즉 전기체 CD0 = 0.02 를 미익에도
        // 각자 면적으로 또 매기던 '우연한 상쇄 위' 에서 나온 값이다. 지우지 않고 보존한다 :
        //   - 회귀 비교 전용 스위치 DitchSimHarness.LegacyPerSurfaceCd0 = true 로 돌리면 지금도
        //     비트 단위로 재현되어야 한다 (T41L). 재현되면 [10-a] 이후 황금값의 변화가 전부
        //     장부 정리 때문임이 증명된다.
        //   - 정상 동작의 기준은 아래 A320 ('이후') 이다.
        // (아래 상수는 Measure() 의 덤프 출력을 그대로 옮긴 것이다. 손으로 고치지 말 것.)
        // =====================================================================
        public static readonly Snapshot A320Legacy = new Snapshot
        {
            bestLD = 15.2345428f,
            bestSpeedMps = 113.833107f,
            bestTrimDeg = 10.2106838f,
            glideRatioMeasured = 15.2303152f,
            stallStaticPeakAlphaDeg = 15f,
            stallDynamicPeakAlphaDeg = 13.1527109f,
            matrixMaxG = new[] { 13.2574711f, 9.732148f, 6.542915f, 7.288528f, 5.4321537f, 4.418546f, 5.612673f, 7.88189173f },
            deterministic = true,
            // [BL-005 후속, 2026-09-22, 14 장] FDR 시작 상태 공식 채택으로 이 열(Legacy 극선)도 전부 재측정 대상이다 — 이번에는
            // dubinsHudsonM 도 포함된다(활주로 좌표만 바뀐 지난 BL-005 라운드와 달리, 이번은 시작 위치·기수·고도·속도가 바뀌어
            // 허드슨강 평가에도 영향을 준다). 이 열(Legacy 극선) 자체의 직전(BL-005, 활주로 좌표만 실측 / 시작 상태는 옛
            // 315도·850m·113m/s) 값 : dubinsHudsonM 476.867126 / dubinsLgaM 105.903961 / dubinsTebM -197.88382 /
            // lgaDelayCrossSec 12.55427 / fullRunTouchX -10891.2637 / fullRunTouchZ -1426.07263 / fullRunFlightTime 177.940842 /
            // fullRunGrade "B" / riverMaxAbsorbM 800 / absorbBudgetM 792.710938 / absorbLastOkM 800 / absorbFirstFailM 850.
            // 그 이전(BL-005 이전, 지도 눈대중 좌표) : dubinsLgaM 121.939728 / dubinsTebM -118.35849 / lgaDelayCrossSec 18.0336246.
            // 2026-09-22 fdr_red.xml 덤프로 채움. [14-b 후속] 자동조종을 Dubins 경로 추종으로 고친 뒤
            // fullRunGrade 가 다시 "F"->"B" 로 돌아왔다(허드슨강 폴리곤 안에 정상 접지) — 아래 재측정 대상.
            dubinsHudsonM = 486.1286f,
            dubinsLgaM = 190.482178f,
            dubinsTebM = -169.821533f,
            lgaDelayCrossSec = 12.8546944f,
            fullRunTouchX = -10196.0371f,
            fullRunTouchZ = 179.618134f,
            fullRunFlightTime = 181.689438f,
            fullRunGrade = "B",
            riverMaxAbsorbM = 800f,
            absorbBudgetM = 792.710938f,
            absorbLastOkM = 800f,
            absorbFirstFailM = 850f,
        };

        // =====================================================================
        // A320 황금값 '장부 정리 후' — [10-a] 항력 장부 정리 후, BL-004(미익 자기 AR) 전에 측정 (2026-09-15).
        // 보존한다. 극선 모드 LedgerOnly 로 돌리면 재현되어야 한다 (T41M).
        // =====================================================================
        public static readonly Snapshot A320LedgerOnly = new Snapshot
        {
            // 2026-09-15 T40 덤프 (Logs/ledger_full_red_report.txt). NaN 인 채로 T41 이 26 항목 실패하는 것을 먼저 확인했다 (Logs/ledger_full_red.xml).
            bestLD = 17.92294f,
            bestSpeedMps = 124.845184f,
            bestTrimDeg = 8.786926f,
            glideRatioMeasured = 17.9166832f,
            stallStaticPeakAlphaDeg = 15f,
            stallDynamicPeakAlphaDeg = 11.9074221f,
            matrixMaxG = new[] { 13.1844168f, 9.550102f, 6.54573f, 7.50686169f, 5.377025f, 4.64707041f, 5.84761572f, 7.872424f },
            deterministic = true,
            // [BL-005 후속, 2026-09-22, 14 장] FDR 시작 상태 공식 채택으로 이 열(장부 정리 후 극선)도 전부 재측정 대상이다
            // (dubinsHudsonM 포함 — 이번은 시작 위치·기수·고도·속도가 바뀌어 허드슨강 평가에도 영향을 준다).
            // 이 열 자체의 직전(BL-005, 활주로 좌표만 실측 / 시작 상태는 옛 315도·850m·113m/s) 값 : dubinsHudsonM 431.479279 /
            // dubinsLgaM 98.24161 / dubinsTebM -135.202 / lgaDelayCrossSec 14.1695766 / fullRunTouchX -11863.7549 /
            // fullRunTouchZ -3693.558 / fullRunFlightTime 191.954666 / fullRunGrade "B" / riverMaxAbsorbM 500 /
            // absorbBudgetM 486.5785 / absorbLastOkM 500 / absorbFirstFailM 550.
            // 그 이전(BL-005 이전, 지도 눈대중 좌표) : dubinsLgaM 113.354706 / dubinsTebM -63.4732361 / lgaDelayCrossSec 19.127655.
            // 2026-09-22 fdr_red.xml 덤프로 채움. [14-b 후속] 자동조종 수정으로 fullRunGrade "B" 복귀 — 재측정 대상.
            dubinsHudsonM = 440.7579f,
            dubinsLgaM = 153.658142f,
            dubinsTebM = -108.220886f,
            lgaDelayCrossSec = 12.107008f,
            fullRunTouchX = -10870.3994f,
            fullRunTouchZ = -1025.06714f,
            fullRunFlightTime = 198.1874f,
            fullRunGrade = "B",
            riverMaxAbsorbM = 500f,
            absorbBudgetM = 486.5785f,
            absorbLastOkM = 500f,
            absorbFirstFailM = 550f,
        };

        // =====================================================================
        // A320 황금값 '출고' — BL-004 (미익 유도항력에 자기 기하 AR) 후 측정. 정상 동작의 기준값.
        // 값은 T40 덤프에서 채웠다. NaN 인 채로 돌려 T41 이 실패하는 것을 먼저 확인했다.
        // =====================================================================
        public static readonly Snapshot A320 = new Snapshot
        {
            // 2026-09-15 T40 덤프 (Logs/step3_red_report.txt) : [10-a] 장부 정리 + BL-004 미익 자기 AR + 파생 상수 재유도(FAF 5330, 접수 80.0).
            // NaN 인 채로 돌려 T41 이 실패하는 것을 먼저 확인했다 (Logs/step2_red.xml, step3_red.xml).
            bestLD = 17.49491f,
            bestSpeedMps = 127.4246f,
            bestTrimDeg = 8.462137f,
            glideRatioMeasured = 17.4924145f,
            stallStaticPeakAlphaDeg = 15f,
            stallDynamicPeakAlphaDeg = 11.5859137f,
            matrixMaxG = new[] { 13.1838646f, 9.563f, 6.542181f, 7.29888725f, 5.3779f, 4.51849461f, 5.58870649f, 7.88069773f },
            deterministic = true,
            // [BL-005 후속, 2026-09-22, 14 장] FDR 시작 상태(위치·고도·기수·상승각·속도) 공식 채택으로 아래 12 개 필드 전부
            // 재측정 대상이다 — dubinsHudsonM 포함(활주로 좌표만 바뀐 BL-005 때와 달리 이번은 시작 상태 자체가 바뀐다).
            // 이 열(출고 극선) 자체의 직전(BL-005, 활주로 좌표만 실측 / 시작 상태는 옛 315도·850m·113m/s 수평) 값 :
            //   dubinsHudsonM 390.1491 / dubinsLgaM -12.3041382 / dubinsTebM -217.057678 / lgaDelayCrossSec 0
            //   (0 은 미측정이 아니라 FAF 기준 라과디아 여유가 N=0 부터 이미 음수라 DelayScan.CrossSec 정의상 0) /
            //   fullRunTouchX -11537.1826 / fullRunTouchZ -2542.43213 / fullRunFlightTime 178.134079 / fullRunGrade "B" /
            //   riverMaxAbsorbM 550 / absorbBudgetM 498.141418 / absorbLastOkM 550 / absorbFirstFailM 600.
            // 그 이전(BL-005 이전, 지도 눈대중 좌표, 헤딩은 활주로 번호 x 10 오인) : dubinsLgaM 0.6722412 / dubinsTebM -132.195679 /
            //   lgaDelayCrossSec 0.46353507.
            // 2026-09-22 fdr_red.xml 덤프로 채움(T40 덤프, 전정밀). dubinsTebM 은 이설 착륙대 반영 후 값이다(14 장 ■3, DubinsReachability.EvaluateSite).
            // [14-b] 처음 FDR 채택 직후에는 fullRunGrade 가 "B" -> "F (육지 충돌)" 로 깨졌었다(원인 : 자동조종이 도달성
            // 판정과 다른 경로로 날았다 — Dubins 상한은 +396 m 로 여전히 크게 양수인데 자동조종은 못 갔다). GlideAutopilot 을
            // Dubins 경로 추종으로 고친 뒤 "B" 로 되돌아왔다 — 아래는 그 이후 재측정값이다(14-b 참조).
            dubinsHudsonM = 396.0487f,
            dubinsLgaM = 85.59326f,
            dubinsTebM = -186.476379f,
            // BL-010: RWY 22 무풍·클린 가정의 낙관적 상한. CONF 2 말단 구간 민감도는 1.67–3.20초다.
            lgaDelayCrossSec = 6.23480129f,
            fullRunTouchX = -9504.472f,
            fullRunTouchZ = 484.958527f,
            fullRunFlightTime = 181.279816f,
            fullRunGrade = "B",
            riverMaxAbsorbM = 550f,
            absorbBudgetM = 498.141418f,
            absorbLastOkM = 550f,
            absorbFirstFailM = 600f,
        };

        // =====================================================================
        // 측정
        // =====================================================================
        /// <summary>정상 동작(출고 극선)으로 측정한다.</summary>
        public static Snapshot Measure(StringBuilder log = null) => Measure(DitchSimHarness.PolarMode.Shipped, log);

        /// <summary>
        /// 극선 모드를 지정해 측정한다 (Legacy : 미익 CD0 이중 계상 / LedgerOnly : 장부 정리 후, 미익 날개 AR / Shipped : 출고).
        /// 측정 순서와 호출 경로는 모드와 무관하게 동일하다 — 모드는 표면별 유해항력 몫과 미익 AR 만 바꾼다.
        /// </summary>
        public static Snapshot Measure(DitchSimHarness.PolarMode mode, StringBuilder log = null)
        {
            // 옛 극선의 황금값은 옛 파생 상수(FAF 4630/4270, 접수 속도 77.4/62)로 측정된 것이므로 그 입력도 함께 되돌린다.
            if (mode == DitchSimHarness.PolarMode.Shipped)
                using (DitchSimHarness.PolarModeScope.Begin(mode))
                    return MeasureCore(log);
            using (RegressionInputs.HistoricalScope.Begin())
            using (DitchSimHarness.PolarModeScope.Begin(mode))
                return MeasureCore(log);
        }

        static Snapshot MeasureCore(StringBuilder log)
        {
            var s = new Snapshot();
            void L(string t) { if (log != null) log.AppendLine(t); }

            L("--- T2A 최적 활공 ---");
            Verification.VerifyBestGlide(out s.bestLD, out _);
            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var ac = DitchSimHarness.Create(new Vector3(0, 3000, 0), Quaternion.identity, Vector3.zero);
                ac.EnsureGlidePolar();
                s.bestLD = ac.BestGlideLD;
                s.bestSpeedMps = ac.BestGlideSpeed();
                s.bestTrimDeg = ac.BestGlideTrimDeg;
                DitchSimHarness.Destroy(ac);
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }

            L("--- T2 활공비 실측 ---");
            Verification.VerifyGlideRatio(out s.glideRatioMeasured, out _);

            L("--- T3 실속 ---");
            Verification.VerifyStall(out s.stallStaticPeakAlphaDeg, out s.stallDynamicPeakAlphaDeg);

            L("--- T6 조합표 ---");
            Verification.VerifyMatrix(out RunResult[] all);
            s.matrixMaxG = new float[all.Length];
            for (int i = 0; i < all.Length; i++) s.matrixMaxG[i] = all[i].maxG;

            L("--- T5 결정론 ---");
            Verification.VerifyDeterminism(out s.deterministic);

            L("--- T22 Dubins ---");
            DubinsVerification.VerifyDubinsReachability(out Dictionary<string, float> gb);
            gb.TryGetValue("허드슨강", out s.dubinsHudsonM);
            gb.TryGetValue("라과디아", out s.dubinsLgaM);
            gb.TryGetValue("테터보로", out s.dubinsTebM);

            L("--- T25 지연 교차 ---");
            DubinsVerification.VerifyDubinsDecisionDelay(out s.lgaDelayCrossSec);

            L("--- T14 완주 ---");
            ScenarioVerification.VerifyFullRun(out _, out var fr);
            s.fullRunTouchX = fr.touchXZ.x;
            s.fullRunTouchZ = fr.touchXZ.y;
            s.fullRunFlightTime = fr.flightTime;
            s.fullRunGrade = fr.grade;

            L("--- T31 강 흡수 ---");
            RiverCapacityVerification.Verify(out s.riverMaxAbsorbM);

            L("--- T32 흡수 판정 ---");
            RiverCapacityVerification.VerifyAbsorbCriterion(out s.absorbBudgetM, out s.absorbLastOkM, out s.absorbFirstFailM);

            return s;
        }

        /// <summary>같은 극선과 시나리오에서 계산 기준만 바꿔 기존 황금값과 대조한다.</summary>
        public static string CompareDubinsBankBases()
        {
            var report = new StringBuilder("=== 황금값의 Dubins 항목 : 보존값 / 최대뱅크 판정 / 계획뱅크 판정 ===\n");
            void Compare(DitchSimHarness.PolarMode mode, Snapshot gold)
            {
                using (DitchSimHarness.PolarModeScope.Begin(mode))
                using (DitchSimHarness.ScriptedPhysicsScope.Begin())
                {
                    var def = HudsonScenario.Create();
                    DubinsVerification.VerifyDubinsReachability(def, out var maximum, out _, useMaximumBank: true);
                    DubinsVerification.VerifyDubinsReachability(def, out var planned, out _);
                    var maximumDelay = DubinsVerification.ScanDecisionDelay(def, useMaximumBank: true);
                    var plannedDelay = DubinsVerification.ScanDecisionDelay(def);
                    float Crossing(DubinsVerification.DelayScan scan)
                        => DubinsVerification.DelayScan.CrossSec(scan.Series(false)["라과디아"], scan.tN);

                    report.AppendLine($"  {mode}");
                    report.AppendLine($"    허드슨 여유[m] {gold.dubinsHudsonM:R} / {maximum["허드슨강"]:R} / {planned["허드슨강"]:R}");
                    report.AppendLine($"    라과디아 여유[m] {gold.dubinsLgaM:R} / {maximum["라과디아"]:R} / {planned["라과디아"]:R}");
                    report.AppendLine($"    라과디아 지연[s] {gold.lgaDelayCrossSec:R} / {Crossing(maximumDelay):R} / {Crossing(plannedDelay):R}");
                    report.AppendLine($"    테터보로 여유[m] {gold.dubinsTebM:R} / {maximum["테터보로"]:R} / {planned["테터보로"]:R}");
                }
            }

            using (RegressionInputs.HistoricalScope.Begin())
            {
                Compare(DitchSimHarness.PolarMode.Legacy, A320Legacy);
                Compare(DitchSimHarness.PolarMode.LedgerOnly, A320LedgerOnly);
            }
            Compare(DitchSimHarness.PolarMode.Shipped, A320);
            return report.ToString();
        }

        // =====================================================================
        // 덤프 (상수를 채우기 위한 전정밀 출력)
        // =====================================================================
        static string R(float v) => v.ToString("R", CultureInfo.InvariantCulture) + "f";

        public static string Dump(Snapshot s)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 황금값 덤프 (전정밀, 그대로 상수에 붙여 넣을 것) ===");
            sb.AppendLine($"            bestLD = {R(s.bestLD)},");
            sb.AppendLine($"            bestSpeedMps = {R(s.bestSpeedMps)},");
            sb.AppendLine($"            bestTrimDeg = {R(s.bestTrimDeg)},");
            sb.AppendLine($"            glideRatioMeasured = {R(s.glideRatioMeasured)},");
            sb.AppendLine($"            stallStaticPeakAlphaDeg = {R(s.stallStaticPeakAlphaDeg)},");
            sb.AppendLine($"            stallDynamicPeakAlphaDeg = {R(s.stallDynamicPeakAlphaDeg)},");
            sb.Append("            matrixMaxG = new[] { ");
            for (int i = 0; i < s.matrixMaxG.Length; i++) sb.Append(R(s.matrixMaxG[i]) + (i + 1 < s.matrixMaxG.Length ? ", " : ""));
            sb.AppendLine(" },");
            sb.AppendLine($"            deterministic = {(s.deterministic ? "true" : "false")},");
            sb.AppendLine($"            dubinsHudsonM = {R(s.dubinsHudsonM)},");
            sb.AppendLine($"            dubinsLgaM = {R(s.dubinsLgaM)},");
            sb.AppendLine($"            dubinsTebM = {R(s.dubinsTebM)},");
            sb.AppendLine($"            lgaDelayCrossSec = {R(s.lgaDelayCrossSec)},");
            sb.AppendLine($"            fullRunTouchX = {R(s.fullRunTouchX)},");
            sb.AppendLine($"            fullRunTouchZ = {R(s.fullRunTouchZ)},");
            sb.AppendLine($"            fullRunFlightTime = {R(s.fullRunFlightTime)},");
            sb.AppendLine($"            fullRunGrade = \"{s.fullRunGrade}\",");
            sb.AppendLine($"            riverMaxAbsorbM = {R(s.riverMaxAbsorbM)},");
            sb.AppendLine($"            absorbBudgetM = {R(s.absorbBudgetM)},");
            sb.AppendLine($"            absorbLastOkM = {R(s.absorbLastOkM)},");
            sb.AppendLine($"            absorbFirstFailM = {R(s.absorbFirstFailM)},");
            return sb.ToString();
        }

        // =====================================================================
        // 비교
        // =====================================================================
        public static string Compare(Snapshot got, Snapshot gold, out int failures)
        {
            var sb = new StringBuilder();
            int fails = 0;
            sb.AppendLine("=== 황금값 비교 (허용 오차 1e-6) ===");
            sb.AppendLine(string.Format("  {0,-28} {1,18} {2,18} {3,12} {4,6}", "항목", "황금값", "측정값", "차이", "판정"));
            sb.AppendLine("  " + new string('-', 88));

            void F(string name, float g, float v)
            {
                float d = v - g;
                bool ok = float.IsNaN(g) ? float.IsNaN(v) : Mathf.Abs(d) <= Tolerance;
                if (!ok) fails++;
                sb.AppendLine(string.Format("  {0,-28} {1,18} {2,18} {3,12:E2} {4,6}",
                    name, g.ToString("R", CultureInfo.InvariantCulture), v.ToString("R", CultureInfo.InvariantCulture),
                    d, ok ? "OK" : "FAIL"));
            }

            F("bestLD", gold.bestLD, got.bestLD);
            F("bestSpeedMps", gold.bestSpeedMps, got.bestSpeedMps);
            F("bestTrimDeg", gold.bestTrimDeg, got.bestTrimDeg);
            F("glideRatioMeasured", gold.glideRatioMeasured, got.glideRatioMeasured);
            F("stallStaticPeakAlphaDeg", gold.stallStaticPeakAlphaDeg, got.stallStaticPeakAlphaDeg);
            F("stallDynamicPeakAlphaDeg", gold.stallDynamicPeakAlphaDeg, got.stallDynamicPeakAlphaDeg);
            string[] lbl = { "P0/R0", "P0/R10", "P6/R0", "P6/R10", "P10/R0", "P10/R10", "P20/R0", "P20/R10" };
            for (int i = 0; i < 8; i++)
                F("matrixMaxG[" + lbl[i] + "]",
                  gold.matrixMaxG != null && i < gold.matrixMaxG.Length ? gold.matrixMaxG[i] : float.NaN,
                  got.matrixMaxG != null && i < got.matrixMaxG.Length ? got.matrixMaxG[i] : float.NaN);
            {
                bool ok = gold.deterministic == got.deterministic;
                if (!ok) fails++;
                sb.AppendLine(string.Format("  {0,-28} {1,18} {2,18} {3,12} {4,6}",
                    "deterministic", gold.deterministic, got.deterministic, "-", ok ? "OK" : "FAIL"));
            }
            F("dubinsHudsonM", gold.dubinsHudsonM, got.dubinsHudsonM);
            F("dubinsLgaM", gold.dubinsLgaM, got.dubinsLgaM);
            F("dubinsTebM", gold.dubinsTebM, got.dubinsTebM);
            F("lgaDelayCrossSec", gold.lgaDelayCrossSec, got.lgaDelayCrossSec);
            F("fullRunTouchX", gold.fullRunTouchX, got.fullRunTouchX);
            F("fullRunTouchZ", gold.fullRunTouchZ, got.fullRunTouchZ);
            F("fullRunFlightTime", gold.fullRunFlightTime, got.fullRunFlightTime);
            {
                bool ok = gold.fullRunGrade == got.fullRunGrade;
                if (!ok) fails++;
                sb.AppendLine(string.Format("  {0,-28} {1,18} {2,18} {3,12} {4,6}",
                    "fullRunGrade", gold.fullRunGrade, got.fullRunGrade, "-", ok ? "OK" : "FAIL"));
            }
            F("riverMaxAbsorbM", gold.riverMaxAbsorbM, got.riverMaxAbsorbM);
            F("absorbBudgetM", gold.absorbBudgetM, got.absorbBudgetM);
            F("absorbLastOkM", gold.absorbLastOkM, got.absorbLastOkM);
            F("absorbFirstFailM", gold.absorbFirstFailM, got.absorbFirstFailM);

            sb.AppendLine();
            sb.AppendLine(fails == 0 ? "  >>> 전 항목 일치" : $"  >>> {fails} 개 항목 불일치");
            failures = fails;
            return sb.ToString();
        }

        // =====================================================================
        // 재기준화 보고 : 이전 / 장부 정리 후 / 출고(BL-004) 세 열
        // =====================================================================
        public static string SideBySide3(Snapshot legacy, Snapshot ledger, Snapshot shipped)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== A320 황금값 재기준화 : 이전(미익 CD0 이중 계상) / 장부 정리 후(미익 날개 AR) / 출고(BL-004 미익 자기 AR) ===");
            sb.AppendLine(string.Format("  {0,-26} {1,14} {2,14} {3,14} {4,10} {5,10}", "항목", "이전", "장부정리후", "출고", "장부/이전", "출고/장부"));
            sb.AppendLine("  " + new string('-', 94));
            void F(string name, float a, float b, float c)
            {
                string p1 = Mathf.Abs(a) > 1e-9f ? $"{(b - a) / a * 100f:+0.0;-0.0} %" : "-";
                string p2 = Mathf.Abs(b) > 1e-9f ? $"{(c - b) / b * 100f:+0.0;-0.0} %" : "-";
                sb.AppendLine(string.Format("  {0,-26} {1,14} {2,14} {3,14} {4,10} {5,10}",
                    name, a.ToString("R", CultureInfo.InvariantCulture), b.ToString("R", CultureInfo.InvariantCulture),
                    c.ToString("R", CultureInfo.InvariantCulture), p1, p2));
            }
            F("bestLD", legacy.bestLD, ledger.bestLD, shipped.bestLD);
            F("bestSpeedMps", legacy.bestSpeedMps, ledger.bestSpeedMps, shipped.bestSpeedMps);
            F("bestTrimDeg", legacy.bestTrimDeg, ledger.bestTrimDeg, shipped.bestTrimDeg);
            F("glideRatioMeasured", legacy.glideRatioMeasured, ledger.glideRatioMeasured, shipped.glideRatioMeasured);
            F("stallStaticPeakAlphaDeg", legacy.stallStaticPeakAlphaDeg, ledger.stallStaticPeakAlphaDeg, shipped.stallStaticPeakAlphaDeg);
            F("stallDynamicPeakAlphaDeg", legacy.stallDynamicPeakAlphaDeg, ledger.stallDynamicPeakAlphaDeg, shipped.stallDynamicPeakAlphaDeg);
            string[] lbl = { "P0/R0", "P0/R10", "P6/R0", "P6/R10", "P10/R0", "P10/R10", "P20/R0", "P20/R10" };
            for (int i = 0; i < 8; i++)
                F("matrixMaxG[" + lbl[i] + "]",
                  legacy.matrixMaxG != null && i < legacy.matrixMaxG.Length ? legacy.matrixMaxG[i] : float.NaN,
                  ledger.matrixMaxG != null && i < ledger.matrixMaxG.Length ? ledger.matrixMaxG[i] : float.NaN,
                  shipped.matrixMaxG != null && i < shipped.matrixMaxG.Length ? shipped.matrixMaxG[i] : float.NaN);
            sb.AppendLine(string.Format("  {0,-26} {1,14} {2,14} {3,14}", "deterministic", legacy.deterministic, ledger.deterministic, shipped.deterministic));
            F("dubinsHudsonM", legacy.dubinsHudsonM, ledger.dubinsHudsonM, shipped.dubinsHudsonM);
            F("dubinsLgaM", legacy.dubinsLgaM, ledger.dubinsLgaM, shipped.dubinsLgaM);
            F("dubinsTebM", legacy.dubinsTebM, ledger.dubinsTebM, shipped.dubinsTebM);
            F("lgaDelayCrossSec", legacy.lgaDelayCrossSec, ledger.lgaDelayCrossSec, shipped.lgaDelayCrossSec);
            F("fullRunTouchX", legacy.fullRunTouchX, ledger.fullRunTouchX, shipped.fullRunTouchX);
            F("fullRunTouchZ", legacy.fullRunTouchZ, ledger.fullRunTouchZ, shipped.fullRunTouchZ);
            F("fullRunFlightTime", legacy.fullRunFlightTime, ledger.fullRunFlightTime, shipped.fullRunFlightTime);
            sb.AppendLine(string.Format("  {0,-26} {1,14} {2,14} {3,14}", "fullRunGrade", legacy.fullRunGrade, ledger.fullRunGrade, shipped.fullRunGrade));
            F("riverMaxAbsorbM", legacy.riverMaxAbsorbM, ledger.riverMaxAbsorbM, shipped.riverMaxAbsorbM);
            F("absorbBudgetM", legacy.absorbBudgetM, ledger.absorbBudgetM, shipped.absorbBudgetM);
            F("absorbLastOkM", legacy.absorbLastOkM, ledger.absorbLastOkM, shipped.absorbLastOkM);
            F("absorbFirstFailM", legacy.absorbFirstFailM, ledger.absorbFirstFailM, shipped.absorbFirstFailM);
            return sb.ToString();
        }

        public static string SideBySide(Snapshot before, Snapshot after)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== A320 황금값 재기준화 : 이전(미익 CD0 이중 계상) / 이후(장부 정리) ===");
            sb.AppendLine(string.Format("  {0,-28} {1,16} {2,16} {3,12} {4,9}", "항목", "이전", "이후", "차이", "변화율"));
            sb.AppendLine("  " + new string('-', 86));
            void F(string name, float b, float a)
            {
                float d = a - b;
                string pct = Mathf.Abs(b) > 1e-9f ? $"{d / b * 100f:+0.0;-0.0} %" : "-";
                sb.AppendLine(string.Format("  {0,-28} {1,16} {2,16} {3,12:F4} {4,9}",
                    name, b.ToString("R", CultureInfo.InvariantCulture), a.ToString("R", CultureInfo.InvariantCulture), d, pct));
            }
            F("bestLD", before.bestLD, after.bestLD);
            F("bestSpeedMps", before.bestSpeedMps, after.bestSpeedMps);
            F("bestTrimDeg", before.bestTrimDeg, after.bestTrimDeg);
            F("glideRatioMeasured", before.glideRatioMeasured, after.glideRatioMeasured);
            F("stallStaticPeakAlphaDeg", before.stallStaticPeakAlphaDeg, after.stallStaticPeakAlphaDeg);
            F("stallDynamicPeakAlphaDeg", before.stallDynamicPeakAlphaDeg, after.stallDynamicPeakAlphaDeg);
            string[] lbl = { "P0/R0", "P0/R10", "P6/R0", "P6/R10", "P10/R0", "P10/R10", "P20/R0", "P20/R10" };
            for (int i = 0; i < 8; i++)
                F("matrixMaxG[" + lbl[i] + "]",
                  before.matrixMaxG != null && i < before.matrixMaxG.Length ? before.matrixMaxG[i] : float.NaN,
                  after.matrixMaxG != null && i < after.matrixMaxG.Length ? after.matrixMaxG[i] : float.NaN);
            sb.AppendLine(string.Format("  {0,-28} {1,16} {2,16} {3,12} {4,9}", "deterministic", before.deterministic, after.deterministic, "-", "-"));
            F("dubinsHudsonM", before.dubinsHudsonM, after.dubinsHudsonM);
            F("dubinsLgaM", before.dubinsLgaM, after.dubinsLgaM);
            F("dubinsTebM", before.dubinsTebM, after.dubinsTebM);
            F("lgaDelayCrossSec", before.lgaDelayCrossSec, after.lgaDelayCrossSec);
            F("fullRunTouchX", before.fullRunTouchX, after.fullRunTouchX);
            F("fullRunTouchZ", before.fullRunTouchZ, after.fullRunTouchZ);
            F("fullRunFlightTime", before.fullRunFlightTime, after.fullRunFlightTime);
            sb.AppendLine(string.Format("  {0,-28} {1,16} {2,16} {3,12} {4,9}", "fullRunGrade", before.fullRunGrade, after.fullRunGrade, "-", "-"));
            F("riverMaxAbsorbM", before.riverMaxAbsorbM, after.riverMaxAbsorbM);
            F("absorbBudgetM", before.absorbBudgetM, after.absorbBudgetM);
            F("absorbLastOkM", before.absorbLastOkM, after.absorbLastOkM);
            F("absorbFirstFailM", before.absorbFirstFailM, after.absorbFirstFailM);
            return sb.ToString();
        }
    }
}
