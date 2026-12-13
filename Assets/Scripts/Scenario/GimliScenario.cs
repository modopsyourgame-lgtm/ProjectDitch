using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// Air Canada 143 "김리 글라이더" (1983-07-23) 재현 데이터.
    ///
    /// ############################################################################
    /// # 이 파일의 모든 좌표·치수는 근사값이며 지도·공항도로 검증이 필요하다.
    /// # 게임 코드는 이 데이터만 읽는다. 143 전용 분기나 하드코딩된 판정은 어디에도 없다.
    /// # decisionTimeline 같은 각본 구조는 없다. 위니펙이 후보 목록에 있으면 판정은 기하가 한다.
    /// ############################################################################
    ///
    /// 좌표계 : 김리 32L(폐쇄 활주로, 당일 드래그 레이스) 중심을 원점으로 하는 평면 [m].
    ///          X = 동, Z = 북. 지형 고도는 전부 해면(y = 0). (김리 표고 229 m 는 무시 — 모든 지형이 같은 평면.)
    ///
    /// 위경도 -> 평면 환산 (근사, 검증 필요):
    ///   위도 1도 = 111,320 m
    ///   경도 1도 = 111,320 x cos(50.628 deg) = 70,616 m   (원점 위도 하나로 고정. 위니펙 위도 49.91 에서는
    ///              cos 가 1.5 % 커서 동서 거리에 최대 약 200 m 오차가 생긴다. 100 km 규모에서 무시할 수 있다.)
    ///   원점 32L 중심 = 32R 중심 (50.62790 N, 97.04205 W) 에서 활주로 축 왼쪽(진방위 240.3) 으로 300 m
    ///
    /// 출처
    ///   [Board]  Final Report of the Board of Inquiry (Lockwood, 1985; FAA 게시본) :
    ///            "The aircraft was then at 35,000 feet, 65 miles from Winnipeg and 45 miles from Gimli." (양 엔진 정지)
    ///            "at 8:32 p.m. ... redirected the aircraft towards Gimli, some 12 miles away"
    ///            "Without power, the aircraft had no flaps or slats", "7200 foot runway", "touched down within 800 feet of the threshold"
    ///   [OurAirports] runways.csv (2026-09) : CYGM 15/33 6,800 x 150 ft, 끝점 (50.63610, -97.04940)/(50.61970, -97.03470), 진방위 150.3/330.3
    ///                 CYWG 13/31 끝점 (49.9128, -97.252197)/(49.895302, -97.227203) 진방위 137/317
    ///                 CYWG 18/36 끝점 (49.92530, -97.23420)/(49.89560, -97.24170) 진방위 189.3/9.3, 11,000 ft
    ///   [Wiki]   Gimli Motorsports Park 50.62639 N 97.05139 W (구 활주로 위, 드래그 스트립 0.25 mi) ; Gimli Glider 문서 :
    ///            "In 10 nautical miles the aircraft lost 5,000 feet, giving a glide ratio of roughly 12:1", 220 kt
    /// </summary>
    public static class GimliScenario
    {
        // =====================================================================
        // 시작 상태 — [Board] 의 양 엔진 정지 시점
        //
        // 왜 12,500 m(41,000 ft) 가 아닌가 : 41,000 ft 는 첫 연료 압력 경고 시점이다. 기장은 그때 위니펙으로
        // 회항을 결정하고 '엔진이 살아 있는 채로' 강하를 시작했다. 양 엔진이 모두 꺼진 것은 35,000 ft 에서다.
        // 무동력 활공은 거기서 시작하므로 시나리오의 시작 고도는 35,000 ft = 10,668 m 다.
        //
        // 위치 : 위니펙 공항(ARP 49.910 N 97.240 W) 에서 65 NM, 김리 32L 에서 45 NM 인 두 원의 교점 중 동쪽 해
        //        (기체는 레드레이크 쪽, 즉 동북동에서 오고 있었다). 'miles' 는 항공 관제 거리이므로 해리로 읽었다.
        //        법정마일이면 시작점이 위니펙 쪽으로 약 16 km 당겨진다 (검증 필요).
        //        교점 = (82,952, -8,031) m. 이 점은 레드레이크-위니펙 직선에서 18 km 벗어나 있다 —
        //        기록의 두 거리가 근사값이거나 항로가 직선이 아니었다는 뜻이다. 그대로 둔다 (검증 필요).
        // 기수 : 위니펙으로 회항 중이었으므로 시작점에서 위니펙 ARP 를 향한 진방위 233.4 deg.
        // 속도 : 활공 속도 220 kt [Board] 는 지시속도다. 시뮬레이션 속도는 진대기속도이므로 모델 대기
        //        rho(10,668 m) = 1.225 exp(-10668/8500) = 0.349 kg/m^3 에서 환산한 113.2 x sqrt(1.225/0.349) = 212.0 m/s 를 쓴다.
        //        (ISA rho 0.380 이면 203 m/s. 엔진 정지 순간의 실제 속도는 기록에 없다 — 강하 중이었으므로 더 빨랐을 수 있다. 검증 필요.)
        // =====================================================================
        public static readonly Vector2 StartXZ = new Vector2(82952f, -8031f);
        public const float StartAltitudeM = 10668f;    // 35,000 ft [Board]
        public const float StartAirspeedMps = 212.0f;  // 220 kt IAS -> 모델 대기 TAS. 근사값, 검증 필요
        public const float StartHeadingDeg = 233.4f;   // 시작점 -> 위니펙 ARP 진방위. 근사값, 검증 필요
        public const string StartClock = "20:2x CDT (추정)";  // 20:00 경고 ~ 20:32 김리 전환 사이. 정확한 시각은 기록에 없다

        // =====================================================================
        // 김리 (구 RCAF Station Gimli). 평행 활주로 두 개, 진방위 150.3/330.3 (1983 년 자기방위 표기 14/32).
        //   32L : 폐쇄, 모터스포츠 파크(드래그 레이스, 당일 행사 중). 실제 착륙 활주로. 원점.
        //   32R : 운용 중 (현 CYGM 15/33). 32L 에서 축 오른쪽(진방위 60.3) 으로 약 300 m.
        // 평행 간격 300 m 는 위성 사진 기억에 의한 추정이다 (모터스포츠 파크 중심은 32R 축에서 왼쪽 656 m 에
        // 있으나 그것은 로드코스를 포함한 부지 중심이다). 지도·공항도 검증 필요.
        // 길이 : 현 CYGM 15/33 6,800 ft = 2,073 m [OurAirports]. [Board] 는 7,200 ft 라 적었다. 32L 도 같은 길이로 두었다. 검증 필요.
        // =====================================================================
        public static readonly Vector2 Gimli32LCenterXZ = Vector2.zero;          // 원점
        public static readonly Vector2 Gimli32RCenterXZ = new Vector2(261f, 149f);
        public const float GimliHeadingDeg = 330.3f;   // 32 방향 (착륙 방향 NW). [OurAirports] 진방위. 검증 필요
        public const float GimliLengthM = 2073f;       // 6,800 ft. 검증 필요 ([Board] 7,200 ft)
        public const float GimliWidthM = 46f;          // 150 ft. 검증 필요
        public const float GimliParallelSeparationM = 300f;   // 근사값, 검증 필요

        // =====================================================================
        // 위니펙 국제공항 (CYWG). ARP 49.910 N 97.240 W -> 원점 기준 (-13,718, -79,768).
        //   13/31 : 끝점 중점 (-13,697, -80,430), 진방위 137/317, 길이 끝점 거리 2,629 m (CSV 8,841 ft = 2,695 m). 2,650 으로 둔다.
        //   18/36 : 끝점 중점 (-13,573, -79,718), 진방위 189.3/9.3, 길이 11,000 ft = 3,353 m.
        //   1983 년 당시 길이는 현재와 다를 수 있다 (검증 필요). 폭 200 ft = 61 m.
        // =====================================================================
        public static readonly Vector2 WinnipegArpXZ = new Vector2(-13718f, -79768f);
        public static readonly Vector2 Ywg13CenterXZ = new Vector2(-13697f, -80430f);
        public const float Ywg13HeadingDeg = 137f;     // 13 방향. [OurAirports]. 검증 필요
        public const float Ywg13LengthM = 2650f;       // 근사값, 검증 필요
        public static readonly Vector2 Ywg18CenterXZ = new Vector2(-13573f, -79718f);
        public const float Ywg18HeadingDeg = 189.3f;   // 18 방향. [OurAirports]. 검증 필요
        public const float Ywg18LengthM = 3350f;       // 11,000 ft. 근사값, 검증 필요
        public const float YwgWidthM = 61f;            // 200 ft. 검증 필요

        // =====================================================================
        // 위니펙호 남부 분지 근사 폴리곤 (반시계). 김리는 서안에 있다. 지도 검증 필요.
        // 착륙 후보가 아니다 (isLandingSite = false) : 승무원은 호수 착수를 고려하지 않았고,
        // 후보로 넣으면 수면 목표점 격자 탐색(250 m)이 90 x 45 km 분지에서 수십만 회가 된다.
        // 지형 판정에는 그대로 쓰인다 (호수 위에 내리면 착수 물리).
        // =====================================================================
        public static readonly Vector2[] LakeWinnipegXZ =
        {
            new Vector2(17353f, -25221f),   // 50.40N 96.80W 남단 (네틀리 습지 부근)
            new Vector2(30064f, -19655f),   // 50.45N 96.62W
            new Vector2(45600f,  -2957f),   // 50.60N 96.40W 동안
            new Vector2(49131f,  30439f),   // 50.90N 96.35W
            new Vector2(42069f,  63835f),   // 51.20N 96.45W 협수로 부근
            new Vector2(13822f,  63835f),   // 51.20N 96.85W
            new Vector2( 6761f,  30439f),   // 50.90N 96.95W
            new Vector2( 3936f,    382f),   // 50.63N 96.99W 김리 마을 해안
            new Vector2( 6761f, -19655f),   // 50.45N 96.95W
        };

        // =====================================================================
        // 육지 : 매니토바 평원. 시작점·위니펙·호수를 전부 덮는 상자. 밖은 '열린 수면' 으로 판정되므로
        // 비행 범위보다 넉넉히 크게 잡았다 (시작점 x = 83 km, 위니펙 z = -80 km). 근사값.
        // =====================================================================
        public static readonly Vector2 LandMin = new Vector2(-60000f, -115000f);
        public static readonly Vector2 LandMax = new Vector2(115000f, 85000f);

        // =====================================================================
        // 규모 (표시 전용, 판정 무관)
        //   격자 5 km / 굵은 선 25 km : 장면 폭 약 150 km 의 1/30 (허드슨 30 km 에 1 km 와 같은 비율).
        //   farClip 250 km : 시작점(83, -8) km 에서 육지 상자 가장 먼 모서리(-60, -115) km 까지 181 km
        //                    + 열린 수면 패드 12 km = 193 km 에 여유. Unity 는 D3D11 이상에서 reversed-Z(float 깊이)라
        //                    near 1 m / far 250 km 비율에서도 깊이 정밀도가 문제되지 않는다.
        // =====================================================================
        public const float GridSpacingM = 5000f;
        public const int GridMajorEvery = 5;
        public const float CameraFarClipM = 250000f;

        // =====================================================================
        // 최종 접근 FAF 거리 : 허드슨과 같은 유도 — FSF ALAR 안정화 게이트 1,000 ft(304.8 m) 를 이 기체의 L/D 로 환산.
        // B767 모델 전기체 L/D 는 T44 실측값(B767Spec.MeasuredBestLD)을 쓴다. 304.8 x L/D 를 10 m 로 반올림.
        // FAF 필요 고도 = D / (L/D) 는 정의상 304.8 m 로 같다. D 자체는 목표점 위치만 수백 m 옮긴다.
        // 2026-09-15 [10-a]+BL-004 극선의 T44 실측 L/D 16.67264 -> 304.8 x 16.67264 = 5,082 -> 5,080 m (2.74 NM).
        // (옛 값 4,270 = 304.8 x 14.02 (장부 정리 전 극선). 옛 기준값 재현은 RegressionInputs 가 되돌린다.)
        // =====================================================================
        public const float FafDistanceM = 5080f;

        // =====================================================================
        // [9] 기준값 — 이 데이터 + B767 spec 으로 측정한 Dubins 공항 대표 여유 [m]. 데이터나 기체가 조용히 바뀌면 T46 에서 잡힌다.
        // 값은 T46 덤프에서 채웠다 (2026-09-14, FAF 4,270 m). NaN 인 채로 돌려 실패(NaN != 3241)를 먼저 확인했다. 사고 기록에 맞추려고 조정한 값이 아니다.
        // =====================================================================
        // '이전' ([10-a] 장부 정리 전 극선, L/D 14.02) — 보존.
        public const float LegacyExpectedDubinsWinnipegM = 3241.35327f;
        public const float LegacyExpectedDubinsGimliM = 5729.278f;
        // 출고 기준은 계획뱅크를 사용한다. 과거 두 극선의 기준은 당시 최대뱅크로 재현한다 (보고서 20-2).
        public const float ExpectedDubinsWinnipegM = 4350.40332f;
        public const float ExpectedDubinsGimliM = 6422.58545f;
        // '장부 정리 후 (BL-004 전)' — 2026-09-15 T46 덤프. 보존. 극선 모드 LedgerOnly 로 재현된다.
        public const float LedgerOnlyExpectedDubinsWinnipegM = 4413.75146f;
        public const float LedgerOnlyExpectedDubinsGimliM = 6479.47949f;

        public static ScenarioDefinition Create()
        {
            var d = new ScenarioDefinition
            {
                displayName = "Air Canada 143 — 김리",
                notes = "모든 좌표·치수는 근사값이며 지도·공항도로 검증이 필요하다. 시작 상태는 조사 보고서의 양 엔진 정지 시점 " +
                        "(35,000 ft, 위니펙 65 NM, 김리 45 NM). 게임 코드는 이 데이터만 읽는다.",
                startPositionXZ = StartXZ,
                startAltitudeM = StartAltitudeM,
                startAirspeedMps = StartAirspeedMps,
                startHeadingDeg = StartHeadingDeg,
                startPitchDeg = 0f,
                startRollDeg = 0f,
                startClockTime = StartClock,
                finalApproachFixDistanceM = RegressionInputs.GimliFafM ?? FafDistanceM,
                aircraft = B767Spec.Create()
            };

            d.failures.Add(new FailureEvent { kind = FailureKind.BothEnginesOut, timeSeconds = 0f });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "매니토바",
                kind = TerrainKind.Land,
                pointsXZ = PolygonBuilder.Box(LandMin, LandMax),
                renderY = 0.05f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "위니펙호",
                kind = TerrainKind.Water,
                isLandingSite = false,
                pointsXZ = LakeWinnipegXZ,
                renderY = 0.20f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "김리 32L",
                siteGroup = "김리",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = GimliHeadingDeg,
                pointsXZ = PolygonBuilder.Rect(Gimli32LCenterXZ, GimliHeadingDeg, GimliLengthM, GimliWidthM),
                renderY = 0.30f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "김리 32R",
                siteGroup = "김리",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = GimliHeadingDeg,
                pointsXZ = PolygonBuilder.Rect(Gimli32RCenterXZ, GimliHeadingDeg, GimliLengthM, GimliWidthM),
                renderY = 0.31f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "위니펙 13/31",
                siteGroup = "위니펙",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = Ywg13HeadingDeg,
                pointsXZ = PolygonBuilder.Rect(Ywg13CenterXZ, Ywg13HeadingDeg, Ywg13LengthM, YwgWidthM),
                renderY = 0.30f
            });

            d.polygons.Add(new TerrainPolygon
            {
                displayName = "위니펙 18/36",
                siteGroup = "위니펙",
                kind = TerrainKind.Runway,
                isLandingSite = true,
                preferredHeadingDeg = Ywg18HeadingDeg,
                pointsXZ = PolygonBuilder.Rect(Ywg18CenterXZ, Ywg18HeadingDeg, Ywg18LengthM, YwgWidthM),
                renderY = 0.31f
            });

            // 캐나다 조사위원회 보고서 Part III D.3. 전개 명령의 시각·위치와 공중의 전방 다리 각도는 미확인이라 시간표를 두지 않는다.
            d.landingGear = new LandingGearData
            {
                extended = new LandingGearState
                {
                    nose = GearLegState.DownUnlocked,
                    leftMain = GearLegState.DownLocked,
                    rightMain = GearLegState.DownLocked,
                },
                normalExtension = GearActuation.Failed,
                alternateExtension = GearActuation.Available,
                evidence = "Board of Inquiry Part III D.3: 정상 GEAR DOWN 무반응, 최종 접근 말미 중력 전개, " +
                           "주기어 잠금, 전방기어 미잠금 경고, 접지 때 전방 다리 붕괴",
            };

            d.weather = new WeatherData { windUnavailableReason = "35,000 ft 역사 풍장 미확인" };
            // Board of Inquiry, Part III C.2 pp. 99–100: 주 전원 상실. 예비 전원의 경고 계통 확인 불가.
            d.alertConditions = new FlightAlertConditions { power = FlightAlertPower.Standby };

            d.palette.gridSpacingM = GridSpacingM;
            d.palette.gridMajorEvery = GridMajorEvery;
            d.palette.cameraFarClipM = CameraFarClipM;
            return d;
        }
    }
}
