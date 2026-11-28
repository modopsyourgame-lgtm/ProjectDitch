using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// US Airways 1549 허드슨강 착수 재현.
    ///
    /// ############################################################################
    /// # 이 파일의 모든 좌표·치수는 근사값이며 NTSB 보고서 및 지도로 검증이 필요하다.
    /// # 게임 코드는 이 데이터만 읽으므로, 값만 고치면 정확도를 올릴 수 있다.
    /// # 1549 전용 분기나 하드코딩된 판정은 어디에도 없다.
    /// ############################################################################
    ///
    /// 좌표계 : 라과디아 공항(LGA) 활주로 04/22 중심을 원점으로 하는 평면 [m].
    ///          X = 동, Z = 북. 지형 고도는 전부 해면(y = 0).
    ///
    /// 위경도 -> 평면 환산에 쓴 값 (근사, 검증 필요):
    ///   위도 1도  = 111,320 m
    ///   경도 1도  = 111,320 x cos(40.7773 deg) = 84,298 m
    ///   원점 LGA  = 40.777300 N, 73.877399 W  (BL-005, 2026-09-22 : LGA 04/22 두 진입단 실좌표의 중점 — 아래 출처.
    ///               옛 값 40.7769 N, 73.8740 W 는 지도 눈대중 추정이었다. 원점 자체는 코드에 lat/lon 이 박혀 있지 않아
    ///               이 보정은 문서화일 뿐 실행에 영향이 없다 — 영향은 아래 활주로 4 개의 중심·방위 보정에 있다.)
    ///
    /// [BL-005] 출처 : OurAirports runways.csv (davidmegginson.github.io/ourairports-data, 2026-09 스냅샷).
    ///   김리([9])에서 쓴 것과 같은 출처·같은 방법이다. 진입단 위경도·진방위(true heading)를 직접 담고 있어
    ///   '활주로 번호 x 10' 같은 자성방위 추정을 쓰지 않아도 된다. 2009년 사고 당시와 활주로 구성이 달라졌다는
    ///   근거는 찾지 못했다 (LGA 04/22·13/31, TEB 06/24·01/19 는 수십 년째 같은 활주로다 — 검증판 자료 대조 시도는
    ///   `DITCHING_REPORT.md` 13 장 참조, 독립 출처 교차검증 결과 포함).
    /// </summary>
    public static class HudsonScenario
    {
        // =====================================================================
        // 지리 상수 — 전부 근사값, NTSB 보고서 및 지도로 검증 필요
        // =====================================================================

        // --- 시작 지점 --- [BL-005 후속] NTSB 도킷 FDR 원자료(충돌 순간 실측)로 공식 채택 (2026-09-22, 14 장).
        // 옛 값(지도 눈대중, 위경도·기수 모두 출처 미상)은 삭제하지 않고 아래에 "이전"으로 남긴다 :
        //   이전 StartXZ = (0, 7000) m, StartAltitudeM = 850 m, StartAirspeedMps = 113 m/s(TAS 가정),
        //   StartHeadingDeg = 315 deg(북서, "실제는 좌선회 중이었다"는 주석 자체가 근거 없었다), StartPitchDeg = 0(수평 가정).
        //   재현하려면 이 네 개를 그대로 넣으면 된다 — 골라 쓸 별도 스위치는 만들지 않았다(코드가 아니라 회귀값 하나뿐이라 과함).
        //
        // 출처 : NTSB 도킷 DCA09MA026, "Flight Data Recorder 10B - Attachment 1 - Tabular Data"(docBLOB 40311997).
        //   앵커 시각 EST 55630.4 s = 15:27:10.4(CVR "birds" 콜아웃). Latitude/Longitude/AltR2(전파고도)/IAS/Heading 채널을
        //   각 채널의 실측 표본 두 개 사이에서 선형 보간(약 4 s 간격), 상승각만 고도 변화율(두 채널 평균, ±8 s 회귀)에서 유도.
        //   교차검증 : IAS 184.4 vs NTSB 본문 "약 185 KCAS"(15:27:30), 전파고도 1,642~1,653 vs "약 1,650 ft"(15:28:10),
        //   N1 82.3~82.6 % vs "82 percent"(충돌 직전), N1 급락 시각 55632~55633 s vs CVR "1527:13 엔진음 감소" — 전부 일치.
        //   기수(0.5도)는 별도 1차 자료로 한 번 더 교차검증된다 : NTSB ATC Group Factual Report("ATC 3A")가 "the flightcrew
        //   was instructed to turn left heading 360 ... in the pre-departure clearance"(활주로 4 이륙 전 사전허가)를 명시하고,
        //   같은 문서가 충돌 시점 항적을 "turned northbound and climbed as instructed"로 기술한다 — FDR 실측(0.5≈360, 거의 정북)과
        //   독립적으로 일치. CVR 무선 교신 자체에는 이 지시가 재녹음돼 있지 않다(사전허가라 이륙 후 육성 재지시가 없었다) — 있는
        //   그대로 적는다. 상세 유도 과정·불확도(위치 ±15~30 m)는 `DITCHING_REPORT.md` 13-2b, 재계산·이 교차검증은 14 장 참조.
        public static readonly Vector2 StartXZ = new Vector2(137.2f, 7581.3f);   // Lat/Lon 채널 보간 → BL-005 원점 기준 로컬 XZ
        public const float StartAltitudeM = 845.3f;   // AltR2(전파고도) 2점 보간 (2,773 ft) — 회귀는 상승률에만 썼다
        public const float StartIasKt = 219.4f;       // IAS 채널 보간값
        // TAS 환산(이 모델의 지수 대기, 해면 1.225·스케일고도 8500 m — 김리·다른 시나리오와 같은 방식). const 로 못 접는 식이라 static readonly.
        public static readonly float StartAirspeedMps = (StartIasKt * 0.514444f) / Mathf.Sqrt(Mathf.Exp(-StartAltitudeM / 8500f));
        public const float StartHeadingDeg = 0.5f;    // Heading 채널 보간값 — 거의 정북. 옛 315(북서) 가정은 출처 미상이었다
        public const float StartPitchDeg = 3.8f;      // 상승각 γ(고도 변화율 → TAS 기준 환산). 원자료 범위 3.6~4.1 deg 의 대표값
        public const string StartClock = "15:27:10";  // NTSB/CVR 기준 새떼 충돌(콜아웃) 시각

        // --- 허드슨강 ---
        // 중심선 근사. 북쪽 조지워싱턴교 -> 남쪽 배터리파크. 검증 필요.
        //   GW 브리지  40.8517 N, 73.9527 W
        //   미드타운   40.7690 N, 74.0040 W  (실제 착수 지점 부근)
        //   배터리파크 40.7020 N, 74.0170 W
        public static readonly Vector2[] HudsonCenterline =
        {
            new Vector2(-6640f,  8320f),   // 조지워싱턴교
            new Vector2(-8200f,  3500f),
            new Vector2(-10964f, -880f),   // 미드타운 (실제 착수 지점 부근)
            new Vector2(-12060f, -8340f)   // 배터리파크
        };
        public const float HudsonWidthM = 1200f;   // 근사값. 실제 폭 약 1.1~1.6 km. 검증 필요

        // --- 맨해튼 (강 동안) ---
        public const float ManhattanOffsetM = 1900f;   // 강 중심선에서 동쪽으로
        public const float ManhattanWidthM = 2400f;    // 근사값. 검증 필요

        // --- 뉴저지 (강 서안) ---
        public const float NewJerseyOffsetM = 3100f;   // 강 중심선에서 서쪽으로
        public const float NewJerseyWidthM = 5000f;    // 근사값. 검증 필요

        // --- 라과디아 공항 (LGA) --- [BL-005] OurAirports 실좌표로 확정 (2026-09-22). 옛 추정값은 활주로 번호 x 10 을
        // 진방위로 오인한 것이었다 (예 : "04" -> 040, 실제 진방위는 032). 두 진입단 위경도를 직접 이 평면으로
        // 환산해 중심·진방위를 구했다 — 더는 지도 눈대중이 아니다. 길이는 OurAirports 의 실측 필드(7,002 ft, 04/22·13/31 동일)를 쓴다.
        //   04 진입단 40.769199 N, 73.884102 W (원점) / 22 진입단 40.785400 N, 73.870697 W (원점 정의상 (0,0) 은 이 둘의 중점)
        public static readonly Vector2 LgaCenterXZ = Vector2.zero;   // 원점 (정의상)
        public const float LgaHeadingDeg = 32.1f;    // 04/22 진방위. [BL-005] OurAirports 실좌표 (옛 40 은 활주로 번호 오인)
        public const float LgaLengthM = 2134f;       // 7,002 ft [OurAirports]
        public const float LgaWidthM = 45f;          // 150 ft [OurAirports]

        //   13 진입단 40.782299 N, 73.878502 W / 31 진입단 40.772099 N, 73.857101 W
        public static readonly Vector2 Lga13CenterXZ = new Vector2(809.1f, -11.3f);   // [BL-005] 옛 추정 (-150,50) 에서 961 m 이동
        public const float Lga13HeadingDeg = 122.2f; // 13/31 진방위. [BL-005] OurAirports 실좌표 (옛 130 은 활주로 번호 오인)
        public const float Lga13LengthM = 2134f;     // 7,002 ft [OurAirports]
        public const float Lga13WidthM = 46f;        // 150 ft [OurAirports]

        // --- 테터보로 공항 (TEB) --- [BL-005] OurAirports 실좌표로 확정 (2026-09-22).
        //   06 진입단 40.846734 N, 74.070300 W / 24 진입단 40.857748 N, 74.054097 W
        public static readonly Vector2 TebCenterXZ = new Vector2(-15578.1f, 8342.4f);   // [BL-005] 옛 추정에서 262 m 이동
        public const float TebHeadingDeg = 48.1f;    // 06/24 진방위. [BL-005] OurAirports 실좌표 (옛 60 은 활주로 번호 오인)
        public const float TebLengthM = 1833f;       // 6,014 ft [OurAirports]
        public const float TebWidthM = 46f;          // 150 ft [OurAirports]

        //   01 진입단 40.838687 N, 74.060376 W / 19 진입단 40.857868 N, 74.058962 W. TEB 의 주 활주로다.
        public static readonly Vector2 Teb01CenterXZ = new Vector2(-15364.9f, 7901.2f);   // [BL-005] 옛 추정에서 597 m 이동 (가장 큰 보정)
        public const float Teb01HeadingDeg = 3.2f;   // 01/19 진방위. [BL-005] OurAirports 실좌표 (옛 10 은 활주로 번호 오인)
        public const float Teb01LengthM = 2133f;     // 6,997 ft [OurAirports] (포장 전체 길이 — 아래 이설 착륙대 참고)
        public const float Teb01WidthM = 46f;        // 150 ft [OurAirports]
        // [BL-005] 이설 착륙대(displaced threshold, 접근로 장애물 때문으로 알려짐).
        // OurAirports 는 양 끝 775 ft로 기록했으나, 독립 교차검증(FAA NFDC 1차 자료 + AirNav + FlightAware, 셋 다 수렴)
        // 결과 실제 값은 비대칭이다 : 01 쪽 770 ft(FAA NFDC 770.5), 19 쪽 767 ft — OurAirports 값은 여기서는 살짝 틀렸다.
        // 실사용(착지 가능) 길이는 2,133 - (770+767)x0.3048 = 1,665 m 로 전체 포장의 78 % 뿐이다.
        // 이 프로젝트의 활주로 판정 코드(TryGetRunwayEnds 등)는 끝점 하나로 진입단을 정의하므로 이설을 반영하려면
        // 끝별 오프셋을 추가해야 한다 — 이번에는 넣지 않았다 (판정 로직 변경은 BL-005 범위 밖).
        // `DITCHING_REPORT.md` 13 장에 이설 반영 what-if 수치를 별도로 낸다.
        public const float Teb01DisplacedThresholdFtEnd01 = 770f;   // FAA NFDC 770.5, AirNav 770
        public const float Teb19DisplacedThresholdFtEnd19 = 767f;   // FAA NFDC/AirNav/FlightAware 전부 767

        // --- 브롱크스 (LGA 북쪽 육지) ---
        // 대략 40.80~40.92 N, 73.76~73.93 W. 근사값, 지도로 검증 필요.
        public static readonly Vector2 BronxMin = new Vector2(-4700f, 2600f);
        public static readonly Vector2 BronxMax = new Vector2(9600f, 15900f);

        // --- 퀸즈 / 브루클린 (LGA 남쪽·동쪽 육지) ---
        // 대략 40.68~40.80 N, 73.70~73.96 W. 이스트강 동쪽만 잡았다. 근사값, 검증 필요.
        public static readonly Vector2 QueensMin = new Vector2(-3000f, -10800f);
        public static readonly Vector2 QueensMax = new Vector2(14700f, 2600f);

        // --- 권장 접근 방위 (폴리곤 진입 후 정렬해 남은 고도를 소진할 방향) ---
        // 허드슨강 축 : 중심선 북단 -> 남단 방향 = atan2(-5420, -16660) = 198 deg. 검증 필요.
        public const float HudsonAxisHeadingDeg = 198f;

        // --- 최종 접근 FAF 거리 ---
        // 정의 : FSF ALAR 안정화 게이트 1,000 ft (304.8 m) x 이 기체(A320 모델)의 정적 최적 L/D, 10 m 반올림.
        // 2026-09-15 [10-a]+BL-004 극선의 L/D 17.49491 (GoldenValues.A320.bestLD) -> 304.8 x 17.49491 = 5,332 -> 5,330 m (2.88 NM).
        // (옛 값 4,630 m = 304.8 x 15.23 = 4,642 를 2.5 NM 로 반올림한 것. 옛 황금값 재현은 RegressionInputs 가 되돌린다.)
        // FAF 필요 고도 = D / (L/D) 는 정의상 304.8 m 로 극선과 무관하다. D 는 목표점 위치만 옮긴다.
        public const float FafDistanceM = 5330f;

        // =====================================================================

        public static ScenarioDefinition Create()
        {
            var d = new ScenarioDefinition
            {
                displayName = "US Airways 1549 — 허드슨강",
                notes = "모든 좌표·치수는 근사값이며 NTSB 보고서 및 지도로 검증이 필요하다. " +
                        "게임 코드는 이 데이터만 읽으므로 값만 고치면 정확도가 올라간다.",
                startPositionXZ = StartXZ,
                startAltitudeM = StartAltitudeM,
                startAirspeedMps = StartAirspeedMps,
                startHeadingDeg = StartHeadingDeg,
                startPitchDeg = StartPitchDeg,
                startRollDeg = 0f,
                startClockTime = StartClock,
                finalApproachFixDistanceM = RegressionInputs.HudsonFafM ?? FafDistanceM,
                aircraft = A320Spec.CreateA320214()
            };

            d.failures.Add(new FailureEvent { kind = FailureKind.BothEnginesOut, timeSeconds = 0f });

            // 육지를 먼저 넣고 강·활주로를 나중에 넣는다.
            // 판정은 Runway > Water > Land 우선순위로 TerrainField 가 처리하므로 순서와 무관하지만,
            // 렌더링은 나중 것이 위로 오도록 renderY 를 준다.
            var njCenter = OffsetCenterline(HudsonCenterline, -NewJerseyOffsetM);
            var manCenter = OffsetCenterline(HudsonCenterline, +ManhattanOffsetM);

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "브롱크스",
                kind = TerrainKind.Land,
                pointsXZ = PolygonBuilder.Box(BronxMin, BronxMax),
                renderY = 0.05f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "퀸즈/브루클린",
                kind = TerrainKind.Land,
                pointsXZ = PolygonBuilder.Box(QueensMin, QueensMax),
                renderY = 0.05f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "뉴저지",
                kind = TerrainKind.Land,
                pointsXZ = PolygonBuilder.Strip(njCenter, NewJerseyWidthM),
                renderY = 0.10f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "맨해튼",
                kind = TerrainKind.Land,
                pointsXZ = PolygonBuilder.Strip(manCenter, ManhattanWidthM),
                renderY = 0.10f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "허드슨강",
                siteGroup = "허드슨강",
                kind = TerrainKind.Water,
                isLandingSite = true,
                preferredHeadingDeg = HudsonAxisHeadingDeg,
                pointsXZ = PolygonBuilder.Strip(HudsonCenterline, HudsonWidthM),
                renderY = 0.20f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "라과디아 04/22",
                trackFinalCenterline = true,
                siteGroup = "라과디아",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = LgaHeadingDeg,
                pointsXZ = PolygonBuilder.Rect(LgaCenterXZ, LgaHeadingDeg, LgaLengthM, LgaWidthM),
                runwayIdentOverride = new[] { "04", "22" },      // [BL-005] 진방위는 자기편차만큼 어긋나 번호를 역산 못 함
                runwayIdentHeadingDeg = new[] { 32.1f, 212.1f },
                renderY = 0.30f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "라과디아 13/31",
                siteGroup = "라과디아",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = Lga13HeadingDeg,
                pointsXZ = PolygonBuilder.Rect(Lga13CenterXZ, Lga13HeadingDeg, Lga13LengthM, Lga13WidthM),
                runwayIdentOverride = new[] { "13", "31" },
                runwayIdentHeadingDeg = new[] { 122.2f, 302.2f },
                renderY = 0.31f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "테터보로 06/24",
                siteGroup = "테터보로",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = TebHeadingDeg,
                pointsXZ = PolygonBuilder.Rect(TebCenterXZ, TebHeadingDeg, TebLengthM, TebWidthM),
                runwayIdentOverride = new[] { "06", "24" },
                runwayIdentHeadingDeg = new[] { 48.1f, 228.1f },
                renderY = 0.30f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "테터보로 01/19",
                siteGroup = "테터보로",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = Teb01HeadingDeg,
                pointsXZ = PolygonBuilder.Rect(Teb01CenterXZ, Teb01HeadingDeg, Teb01LengthM, Teb01WidthM),
                runwayIdentOverride = new[] { "01", "19" },
                runwayIdentHeadingDeg = new[] { 3.2f, 183.2f },
                // [BL-005 후속, 2026-09-22, 14 장] 이설 착륙대 판정 반영 — 13-1/13-4 에서 what-if 로만 쟀던 것을 이번에 넣었다.
                // ft -> m 환산만 하고 값 자체(770/767 ft)는 그대로다. 폴리곤 기하(위 pointsXZ)는 바꾸지 않는다 — 판정 임계점만 안쪽으로 옮긴다.
                runwayDisplacedThresholdM = new[] { Teb01DisplacedThresholdFtEnd01 * 0.3048f, Teb19DisplacedThresholdFtEnd19 * 0.3048f },
                renderY = 0.31f
            });

            // 기상 — 지금은 무풍
            // NTSB DCA09MA026 Docket 10A Table 1/Fig. 9, Docket 10B raw CSV (EST).
            // 15:27:11.108 14 kt / 15:27:11.608 324 deg true.
            // 15:27:07.108 12 kt / 15:27:07.608 322 deg true.
            // Each pair is used as a separate constant horizontal test condition.
            // https://data.ntsb.gov/Docket/Document/docBLOB?ID=40311997
            d.weather = new WeatherData
            {
                windMps = WeatherData.FromTrueWind(324f, 14f),
                secondaryWindMps = WeatherData.FromTrueWind(322f, 12f),
                windLabel = "324°·14kt",
                secondaryWindLabel = "322°·12kt"
            };
            // NTSB AAR-10/03 결론 14, CVR 15:29:14.9. 마지막 50/30ft 콜아웃은 구분 불가.
            d.alertConditions = new FlightAlertConditions
            {
                power = FlightAlertPower.Main,
                controlLaw = FlightControlLaw.Normal,
                useScenarioCallouts = true,
                scenarioCalloutsFeet = new[] { 1000 }
            };
            return d;
        }

        /// <summary>중심선을 좌(+)/우(-) 방향으로 평행 이동. 강 양안 육지를 만드는 데 쓴다.</summary>
        static Vector2[] OffsetCenterline(Vector2[] line, float offset)
        {
            int n = line.Length;
            var outLine = new Vector2[n];
            for (int i = 0; i < n; i++)
            {
                Vector2 dir;
                if (i == 0) dir = (line[1] - line[0]).normalized;
                else if (i == n - 1) dir = (line[n - 1] - line[n - 2]).normalized;
                else dir = (line[i + 1] - line[i - 1]).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);   // 좌측 법선
                outLine[i] = line[i] + nrm * offset;
            }
            return outLine;
        }
    }
}
