using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// B767-200급 근사 기체 (Air Canada 143 "김리 글라이더", C-GAUN, 767-233).
    ///
    /// ############################################################################
    /// # 이 파일의 모든 수치는 근사값이며 검증이 필요하다.
    /// # 출처가 있는 값은 줄 끝에 출처를 적었다. 출처가 없는 값은 A320 spec 과 같은
    /// # 방법으로 잡은 추정값이다 (어떤 근거로 잡았는지 각 줄에 적었다).
    /// # 위상은 A320 과 같다 : 저익, 날개 아래 엔진 2, 재래식 미익. 치수와 이산화만 다르다.
    /// # CD0 · e 는 A320 명세와 같은 값을 그대로 둔다. 활공비를 실측(약 12)에 맞추려고
    /// # 계수를 조정하지 않는다 — 풍차 항력 등의 모델링은 이 spec 의 범위 밖이다.
    /// ############################################################################
    ///
    /// 출처 약어
    ///   [Boeing]  Boeing 767 Airplane Characteristics for Airport Planning (D6-58328) 및
    ///             767-200 공개 제원 (전장 48.51 m, 익폭 47.57 m, 날개 283.3 m^2, 동체 외경 5.03 m,
    ///             OEW 약 80,130 kg, MTOW 142,880 kg). 수치는 기억에 의존한 근사값 — 검증 필요.
    ///   [Board]   Final Report of the Board of Inquiry (Lockwood, 1985) — 승객 61, 승무원 8,
    ///             양 엔진 정지 시 35,000 ft, 위니펙 65 마일 · 김리 45 마일, 플랩·슬랫 사용 불가,
    ///             활공 속도 220 kt, 양 탱크 건조.
    ///
    /// 이 클래스는 A320Spec 과 같은 패턴으로 spec 팩토리와 그 spec 으로 실측한 기준값을 함께 둔다.
    /// 기준값은 '이 기체의 측정 결과' 이므로 spec 과 물리적으로 붙어 있어야 한다.
    /// </summary>
    public static class B767Spec
    {
        public static AircraftSpec Create()
        {
            return new AircraftSpec
            {
                displayName = "B767-200급 근사 (박스 프리미티브)",
                hasStickShaker = true,
                notes = "Air Canada 143 (C-GAUN, 767-233) 근사. 모든 값은 근사값이며 검증 필요. " +
                        "질량 88 t (연료 0), 익폭 47.6 m, 전장 48.5 m, 날개 283.3 m^2, AR 8.0. " +
                        "CD0 · e 는 A320 명세값 그대로 (조정 금지).",

                // ---------------------------------------------------------- 질량·공력
                // 근사값, 검증 필요. OEW 80,130 kg [Boeing] + 승객 61 · 승무원 8 [Board]
                // x 약 100 kg/인 (수하물 포함) = 6.9 t + 화물·기내식 약 1 t. 연료 0 (양 탱크 건조 [Board]).
                massKg = 88000f,
                wingAreaTotal = 283.3f,     // 근사값, 검증 필요. 3,050 ft^2 [Boeing]
                aspectRatio = 8.0f,         // 근사값, 검증 필요. 47.57^2 / 283.3 = 7.99 [Boeing]
                oswald = 0.8f,              // A320 명세와 같은 값. 근사값, 검증 필요
                cd0 = 0.02f,                // A320 명세와 같은 값. 근사값, 검증 필요. 조정 금지 (활공비 재현은 모델링 과제)

                // ---------------------------------------------------------- 동체 박스
                fuselageLength = 48.5f,     // 근사값, 검증 필요. 전장 48.51 m [Boeing]
                fuselageWidth = 5.0f,       // 근사값, 검증 필요. 동체 외경 5.03 m [Boeing]
                fuselageHeight = 5.4f,      // 근사값, 검증 필요. 동체 외부 높이 약 5.41 m [Boeing]

                // ---------------------------------------------------------- 날개 박스
                // 박스 시위 6.6 m : 2 x 21.3 x 6.6 = 281 m^2 로 기준면적 283.3 에 맞춘 값.
                // (기하 평균시위 283.3/47.57 = 5.96 m 와 MAC 약 6.8 m 의 중간.) 근사값, 검증 필요.
                wingPanelSpan = 21.3f,      // 반익폭 23.8 - 동체 반폭 2.5
                wingChord = 6.6f,
                wingThickness = 0.8f,       // t/c 약 12 % x 6.6. 근사값, 검증 필요
                wingRootX = 2.5f,           // 동체 반폭
                wingTipX = 23.8f,           // 익폭 47.57 / 2 [Boeing]
                wingY = -1.5f,              // 저익. 동체 바닥 -2.7 위 1.2 m (A320 은 바닥 -2 위 1 m). 근사값, 검증 필요
                wingZ = -1.5f,              // 날개 박스 중심을 동체 중앙보다 1.5 m 뒤에 (A320 -1). 근사값, 검증 필요

                // ---------------------------------------------------------- 수직미익 박스
                // 면적 46.1 m^2 (496 ft^2) [Boeing, 근사]. 높이 8.0 m = 전고 15.85 - 지상고 약 2.5 - 동체 5.4.
                // 시위 = 46.1 / 8.0 = 5.8 m. 근사값, 검증 필요.
                vTailChord = 5.8f,
                vTailHeight = 8.0f,
                vTailThickness = 0.6f,
                vTailY = 6.7f,              // 동체 윗면 2.7 + 8.0/2
                vTailZ = -21f,              // 동체 후단 -24.25 에서 3.25 m 앞 (A320 은 2.5 m 앞). 근사값, 검증 필요

                // ---------------------------------------------------------- 수평미익 박스
                // 스팬 18.62 m (61 ft 1 in), 면적 77.7 m^2 (836 ft^2) [Boeing, 근사]. 시위 = 77.7 / 18.6 = 4.2 m.
                hTailSpan = 18.6f,
                hTailThickness = 0.5f,
                hTailChord = 4.2f,
                hTailY = 2.0f,              // 동체 반높이 2.7 의 0.75 (A320 : 1.5 / 2.0). 근사값, 검증 필요
                hTailZ = -21.5f,            // 동체 후단 -24.25 에서 2.75 m 앞 (A320 은 2 m 앞). 근사값, 검증 필요

                // ---------------------------------------------------------- 이산화
                // 패널 8 : 반익폭 21.3 / 8 = 2.66 m 로 A320 의 패널 스팬 2.5 m 와 비슷하게 유지.
                // 에일러론 결선(반익폭 75 % 바깥) 은 바깥 2 조각 = 25 % (A320 은 6 중 2 = 33 %).
                panelsPerWing = 8,
                // 동체 샘플 15 : 앞뒤 1.75 m 를 남긴 45 m 를 14 등분하면 dz = 3.21 m 로 A320 의 3.09 m 와 비슷.
                fuselageSamplePoints = 15,
                fuselageSampleZFront = 22.5f,
                fuselageSampleZRear = -22.5f,
                // 날개 샘플 6 : 루트+2 m 에서 익단까지 3.86 m 간격 (A320 4 m 간격 4 점). 마지막 = wingTipX.
                wingSampleX = new[] { 4.5f, 8.4f, 12.2f, 16.1f, 19.9f, 23.8f },
                // 나셀 : 엔진 중심선 약 9.5 m (반익폭의 40 %, A320 6.5 m = 38 %), 나셀 바닥을 동체 바닥 -2.7 보다
                // 0.2 m 아래 (A320 과 같은 여유), 날개 박스 중심보다 4 m 앞. 전부 근사값, 검증 필요.
                // 나셀 면적 10 m^2 = 지름 2.9 x 길이 5.5 의 투영 (JT9D-7R4 팬 지름 2.37 m, 나셀 약 2.9 m). 높이 2.9.
                nacelleLocalPos = new Vector3(9.5f, -2.9f, 2.5f),
                nacelleArea = 10f,
                nacelleHeight = 2.9f,
                // 체적 배분 : 동체 원통 pi x 2.5^2 x 48.5 = 952 (테이퍼 0.9 배 -> 857), 날개 박스 2 x 21.3 x 0.8 x 6.6 = 225,
                // 나셀 2 x pi x 1.45^2 x 5.5 = 73. 합 1,155 -> 1,200 m^3, 배분 0.75 / 0.19 / 0.06. 근사값, 검증 필요.
                volumeShareFuselage = 0.75f,
                volumeShareWing = 0.19f,
                volumeShareNacelle = 0.06f,
                // 구간 경계 : A320 의 전장 비율을 그대로 (기수 20 %, 전방 경계 +16 %, 중앙 경계 -27 % of 반장).
                // 전장 48.5 -> 기수 >= 14.5, 전방 >= 4.0, 중앙 >= -6.5. 근사값, 검증 필요.
                sectionZNose = 14.5f,
                sectionZForward = 4.0f,
                sectionZCenter = -6.5f,

                // ---------------------------------------------------------- 조종
                // 조종면 최대 편향 · tau · 작동기 속도 · 자세 유지 게인 : 수송기급 공통 근사로 A320 값 그대로.
                // (AircraftSpec 필드 기본값 = A320 값.) 767 고유값은 없다. 근사값, 검증 필요.

                // ---------------------------------------------------------- 착수
                hullDisplacementVolume = 1200f,   // 위 체적 배분 주석 참조. 근사값, 검증 필요
                waterDragCoefficient = 0.006f,    // A320 과 같은 임시값 (BL-001). 근사값
                slammingCoefficient = 1.0f,       // A320 과 같은 값
                areaScale = 1f,
                // 접수 속도 규칙 : V_td = k x Vs, k = A320 실측 80.0 / A320 Vs 69.2 = 1.156 ([10-a]+BL-004 극선),
                // 767 모델 실속속도 Vs = sqrt(2 x 88000 x 9.81 / (1.225 x 283.3 x 1.645)) = 55.0 m/s -> 63.6 m/s.
                // 실측이 아니라 규칙값이다 (767 착수 시나리오 없음). 옛 기준값 재현 때는 RegressionInputs 가 옛 값(62)을 넣는다. 근사값, 검증 필요.
                touchdownSpeedMps = RegressionInputs.B767TouchdownMps ?? 63.6f,

                // ---------------------------------------------------------- 활주로 플레어
                // 개시 높이는 필드 기본값 30 m (출처 미확인. Boeing 자료의 767 값을 찾지 못했다).
                // 피치 5.5 deg : UK AAIB Bulletin 7/2007 (G-VKNI) 이 인용한 Boeing 767-300 FCTM 의 VREF 이상 접지 피치.
                // 착륙 플랩·기어 내림·동력 접근 조건이라 이 모델(무플랩·무추력)과 다르다. DITCHING_REPORT §42.
                runwayFlarePitchDeg = 5.5f,
                tailContactPitchDeg = 7.9f,   // 같은 자료, 주기어 압축 상태 (신장 9.6 deg). 767-300 값
                // Bridgestone Aircraft Tire Application Table (2022-12) : 767-200 H46x18.0-20 정격 225 mph.
                // Goodyear Databook 2022 는 225/235 mph 를 함께 싣는다. C-GAUN 장착 타이어는 미확인이라 낮은 225 를 쓴다.
                maxTireGroundSpeedMps = 100.584f,

                // ---------------------------------------------------------- 랜딩기어 항력 (추정)
                // Mair–Birdsall §6.2 식 6.1 : ΔCD = (m g / S) K m^-0.215, 전체 기어 완전 전개의 형식 일반 추정.
                // 계산 방식은 Sun·Hoekstra·Ellerbroek 2018 식 (7)·Table IV, OpenAP §5.6.
                // 입력 : m = 142,880 kg (Boeing D6-58328 Rev K §2.1.1, 767-200 설계 옵션 상한. 이 기체 88 t 와 다르다),
                //        S = 283.3 m^2 (위 wingAreaTotal), g = 9.81,
                //        K = 5.8e-5 (무플랩, 원 표의 지상 활주 분류) / 3.16e-5 (풀 플랩).
                landingGearDrag = new LandingGearDragProfile
                {
                    cleanFlapDeltaCd = 0.02236161f,
                    fullFlapDeltaCd = 0.01218322f,
                    isEstimate = true,
                    source = "Mair-Birdsall 6.2 eq.6.1; Sun et al. 2018 eq.7 Table IV; m_max 142880 kg",
                },

                // ---------------------------------------------------------- 구조
                // A320 명세 한계를 질량비 88/60 = 1.467 배. 한계 하중이 하중배수 x 중량에 비례한다고 본 추정. 근사값, 검증 필요.
                limitNose = 3.7e6f,
                limitForwardFuselage = 5.1e6f,
                limitCenterFuselage = 8.8e6f,
                limitAftFuselageTail = 3.7e6f,
                limitLeftWing = 4.4e6f,
                limitRightWing = 4.4e6f,

                // 등급 임계(G)·정지 속도 : 사람·구조의 G 한계라 질량과 무관. A320 값 그대로.
            };
        }

        /// <summary>
        /// 767 spec 의 내용 해시. 누군가 767 값을 조용히 고치면 T43 에서 잡힌다.
        /// 값은 T43 덤프에서 채웠다 (검증은 먼저 실패시켜라 : 0 인 채로 돌려 실패(0xF57293EF != 0)를 확인한 뒤 채웠다).
        /// </summary>
        public const uint ExpectedContentHash = 0xBB8D095Eu;   // 2026-12-14 활주로 플레어 피치·꼬리 접촉 자세 (그전 0x6C5BAEA9 = 2026-09-15 접수 속도 62 -> 63.6 재유도, 그전 0xF57293EF)

        // -----------------------------------------------------------------------
        // [7] 실측 기준값 '이전' — [10-a] 항력 장부 정리 전(미익에 CD0 를 또 매기던 극선)에서 측정 (2026-09-14).
        // 지우지 않고 보존한다. 회귀 스위치 DitchSimHarness.LegacyPerSurfaceCd0 = true 로 재현된다.
        // -----------------------------------------------------------------------
        public const float LegacyMeasuredBestLD = 14.0222626f;
        public const float LegacyMeasuredGlideRatio = 14.0234184f;
        public const float LegacyMeasuredBestSpeedSeaLevel = 77.74848f;

        // -----------------------------------------------------------------------
        // [7] 실측 기준값 '이후' — [10-a] 장부 정리 후 이 spec 으로 측정한 값. spec 이나 물리 배관이 바뀌면 T44 에서 잡힌다.
        // BL-004 + 재유도 후 값. T44 덤프(Logs/step3_red_report.txt)에서 채웠다. NaN 인 채로 돌려 실패를 먼저 확인했다.
        // -----------------------------------------------------------------------
        /// <summary>교과서 극선 L/D_max = 1/(2 sqrt(CD0 k)), k = 1/(pi AR e). 전기체 CD0 를 한 번 계상한 값 = 사용자가 인용한 15.9. 장부와 무관.</summary>
        public const float WingOnlyLD = 15.8533087f;
        /// <summary>정적 극선의 전기체 최적 L/D (트림·미익 유도항력 포함).</summary>
        public const float MeasuredBestLD = 16.6726418f;
        /// <summary>최적 활공 트림으로 900 m 에서 무동력 활공한 PhysX 실측 활공비 (에너지 고도 기준).</summary>
        public const float MeasuredGlideRatio = 16.6737461f;
        /// <summary>해면 최적 활공속도 [m/s] (질량 88 t).</summary>
        public const float MeasuredBestSpeedSeaLevel = 85.90857f;

        // '장부 정리 후 (BL-004 전)' — 2026-09-15 T44 덤프. 보존. 극선 모드 LedgerOnly 로 재현된다.
        public const float LedgerOnlyMeasuredBestLD = 16.7810116f;
        public const float LedgerOnlyMeasuredGlideRatio = 16.7821922f;
        public const float LedgerOnlyMeasuredBestSpeedSeaLevel = 85.90967f;
    }
}
