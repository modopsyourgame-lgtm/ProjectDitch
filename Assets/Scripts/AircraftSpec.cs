using System;
using Ditching.Scenario;
using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 기체 제원. 기체 하나를 완전히 정의하는 유일한 데이터다.
    ///
    /// ############################################################################
    /// # 규칙
    /// #  - 이 객체는 불변으로 다룬다. 런타임에 값을 바꾸지 않는다. 바꿔야 하면 새 spec.
    /// #  - 익형(AirfoilModel)과 대기(Atmosphere)는 여기 없다. 명세가 준 범용 모델이고
    /// #    모든 기체가 같은 것을 쓴다.
    /// #  - 제작 공차·난류·물리 스텝·에너지 가드는 기체가 아니라 실행 조건이므로 여기 없다.
    /// #  - 물리 계산 코드는 이 값을 DitchingAircraft 의 전달 프로퍼티로 읽는다.
    /// #    (예: ac.cd0 => Spec.cd0) 계산 코드 본문은 배관을 바꾸기 전과 같다.
    /// ############################################################################
    ///
    /// 왜 시나리오 안이 아니라 별도인가 :
    ///   기체 하나가 여러 시나리오에 쓰이고, 물리 검증(활공비·실속·조합표)은 시나리오 없이
    ///   기체만으로 돌아간다. 검증 단위와 변경 빈도가 다르므로 분리한다.
    ///   시나리오는 이 객체를 참조만 한다 (ScenarioDefinition.aircraft).
    /// </summary>
    [Serializable]
    public class AircraftSpec
    {
        [Header("식별")]
        public string displayName = "이름 없는 기체";
        [TextArea(2, 6)] public string notes;
        [Tooltip("실속 경고에 조종간 셰이커 음향을 쓰는 기체")]
        public bool hasStickShaker;
        public FlightAlertEquipment alertEquipment = new FlightAlertEquipment();

        // ---------------------------------------------------------------- 질량·공력
        [Header("질량·공력")]
        public float massKg = 60000f;
        [Tooltip("날개 기준 면적 [m^2]. 패널 수로 나누어 각 조각에 배분된다.")]
        public float wingAreaTotal = 122f;
        public float aspectRatio = 9.5f;
        public float oswald = 0.8f;
        [Tooltip("전기체 영양력 항력계수 CD0 (날개 기준면적 wingAreaTotal 기준). 정의 : 양력 0 일 때 기체 전체(동체·날개·미익·나셀·간섭)의 " +
                 "유해항력 / (q x S). 명세의 CD = 0.02 + CL^2/(pi AR e) 는 이 전기체 극선이고 그래서 L/D_max 17.28 이 명세의 활공비 기대치 " +
                 "17 +- 3 과 맞는다. 표면 하나의 형상 항력계수가 아니다 — 기체 전체에서 정확히 한 번(날개 패널 면적 합 = S)만 계상한다. " +
                 "[10-a] 항력 장부 정리 : 그전에는 미익에도 각자 면적으로 또 매겨 이중 계상됐다 (A320 +39 %, 767 +44 %).")]
        public float cd0 = 0.02f;

        // ---------------------------------------------------------------- 형상 (박스)
        // 로컬 축 : +Z 전방, +Y 상방, +X 우측 (Unity 규약)
        [Header("동체 박스 [m]")]
        public float fuselageLength = 37f;
        public float fuselageWidth = 4f;
        public float fuselageHeight = 4f;

        [Header("날개 박스 [m]")]
        [Tooltip("한쪽 날개 박스의 스팬 방향 길이.")]
        public float wingPanelSpan = 15f;
        public float wingChord = 4f;
        public float wingThickness = 0.5f;
        [Tooltip("날개 루트의 X (동체 옆면).")]
        public float wingRootX = 2f;
        [Tooltip("날개 팁의 X = 익폭 / 2.")]
        public float wingTipX = 17f;
        public float wingY = -1f;
        public float wingZ = -1f;

        [Header("수직미익 박스 [m]")]
        public float vTailChord = 5f;
        public float vTailHeight = 6f;
        public float vTailThickness = 0.5f;
        public float vTailY = 5f;
        public float vTailZ = -16f;

        [Header("수평미익 박스 [m]")]
        public float hTailSpan = 6f;
        public float hTailThickness = 0.4f;
        public float hTailChord = 3f;
        public float hTailY = 1.5f;
        public float hTailZ = -16.5f;

        // ---------------------------------------------------------------- 이산화
        [Header("이산화 (공력 표면·수면 샘플 포인트)")]
        [Tooltip("한쪽 날개를 몇 조각으로 나눌 것인가. 좌우 합쳐 2배.")]
        public int panelsPerWing = 6;
        [Tooltip("동체 중심선 수면 샘플 포인트 수.")]
        public int fuselageSamplePoints = 12;
        [Tooltip("동체 샘플 포인트 Z 범위 [m]. 앞 -> 뒤.")]
        public float fuselageSampleZFront = 17f;
        public float fuselageSampleZRear = -17f;
        [Tooltip("날개 수면 샘플 포인트의 X 좌표들 [m]. 마지막은 보통 wingTipX.")]
        public float[] wingSampleX = { 4.5f, 8.5f, 12.5f, 17f };
        [Tooltip("엔진 나셀 샘플 포인트 (한쪽). 좌우 대칭으로 둘 만든다.")]
        public Vector3 nacelleLocalPos = new Vector3(6.5f, -2.2f, 2.0f);
        public float nacelleArea = 5.0f;
        public float nacelleHeight = 2.0f;
        [Tooltip("배수 체적 배분 : 동체 / 날개 / 나셀. 합 = 1.")]
        public float volumeShareFuselage = 0.80f;
        public float volumeShareWing = 0.16f;
        public float volumeShareNacelle = 0.04f;
        [Tooltip("구조 구간 경계 Z [m] : 이 값 이상이면 Nose / ForwardFuselage / CenterFuselage, 그 아래는 AftFuselageTail.")]
        public float sectionZNose = 11f;
        public float sectionZForward = 3f;
        public float sectionZCenter = -5f;

        // ---------------------------------------------------------------- 조종
        [Header("조종면 최대 편향 [deg]")]
        public float elevatorAuthorityDeg = 20f;
        public float aileronAuthorityDeg = 16f;
        public float rudderAuthorityDeg = 25f;
        [Tooltip("정상 러더 이동 한계. 오름차순 x=KCAS, y=최대 편향 [deg]. 비어 있으면 속도 제한 없음.")]
        public Vector2[] rudderTravelLimitByKcas;

        [Header("조종면 효율 tau (부분시위 플랩)")]
        [Tooltip("유효 받음각 변화 = tau x 편향각. 박판익 이론 tau = 1 - (θf - sinθf)/π, θf = acos(2·cf/c - 1). " +
                 "엘리베이터 cf/c=0.30 -> 0.66, 점성 보정 0.75 배 -> 0.50")]
        public float tauElevator = 0.50f;
        [Tooltip("에일러론 cf/c=0.25 -> 0.61, 점성 보정 0.75 배 -> 0.45")]
        public float tauAileron = 0.45f;
        [Tooltip("러더 cf/c=0.32 -> 0.68, 점성 보정 0.75 배 -> 0.50")]
        public float tauRudder = 0.50f;

        [Header("조종면 편향 속도 한계 [deg/s] (유압 작동기)")]
        [Tooltip("수송기급 유압 작동기의 실효 속도는 대략 30~60 deg/s 대역이며 힌지 모멘트가 큰 면일수록 느리다.")]
        public float elevatorRateDegPerSec = 30f;
        public float aileronRateDegPerSec = 40f;
        public float rudderRateDegPerSec = 45f;

        [Header("에일러론 배치")]
        [Tooltip("반익폭 비율. 패널 중심이 이 비율보다 바깥에 있는 날개 조각만 에일러론이 된다.")]
        public float aileronSpanStartFraction = 0.75f;

        [Header("자세 유지 법칙 (시험용 조종사 모델)")]
        [Tooltip("pitchInput = clamp(Kp*(theta_cmd - theta) - Kd*theta_dot, -1, 1).")]
        public float attitudeHoldKp = 0.22f;
        public float attitudeHoldKd = 0.037f;

        // ---------------------------------------------------------------- 착수
        [Header("착수 물리")]
        [Tooltip("전체 침수 시 배수 체적 [m^3]. 샘플 포인트에 가중 배분된다.")]
        public float hullDisplacementVolume = 465f;
        [Tooltip("Cd_w : 물 저항 계수")]
        public float waterDragCoefficient = 0.006f;
        [Tooltip("Cm : 슬래밍 계수")]
        public float slammingCoefficient = 1.0f;
        [Tooltip("면적 A_i 전역 배율")]
        public float areaScale = 1f;
        [Tooltip("접수 속도 [m/s]. 잉여 고도 소진 예산에 쓴다. 플레어가 만드는 흡인자라 기체 속성이다. " +
                 "규칙 (2026-09-15) : V_td = k x Vs, Vs = sqrt(2 m g / (rho S CL_max)) 는 극선과 무관한 모델 실속속도(A320 69.2 m/s), " +
                 "k 는 A320 시나리오 자동조종 플레어의 실측 접수 속도 / Vs = 80.0 / 69.2 = 1.156 ([10-a]+BL-004 극선, T14 완주 80.0, T31 79.6~80.1). " +
                 "다른 기체는 같은 k 에 그 기체의 Vs 를 곱한다. (2026-09-15 이전 77.4 = 옛 극선 실측, k 1.118.)")]
        public float touchdownSpeedMps = 80.0f;

        // ---------------------------------------------------------------- 활주로 플레어
        // 수면 착수 플레어(검증 코드의 30 m / 10 deg)와 별개다. 근거는 DITCHING_REPORT §42.
        [Header("활주로 플레어")]
        [Tooltip("활주로 접근에서 플레어를 시작하는 기체 최저 샘플점 높이 [m]. 기본값 30 은 출처 미확인 " +
                 "(허드슨 착수 실험에서 옮겨온 값이며 외부 근거가 아니다).")]
        public float runwayFlareHeightM = 30f;
        [Tooltip("활주로 플레어의 피치 목표 [deg]. 기본값 10 은 출처 미확인.")]
        public float runwayFlarePitchDeg = 10f;
        [Tooltip("접지 때 꼬리가 닿는 피치 [deg], 주기어 압축·날개 수평. 0 = 자료 없음(미판정). 활주로 접지 채점에만 쓰고 조종에는 쓰지 않는다.")]
        public float tailContactPitchDeg;
        [Tooltip("장착 타이어의 정격 속도 [m/s, 지상 속도]. 0 = 자료 없음(미판정). 활주로 접지 채점에만 쓴다.")]
        public float maxTireGroundSpeedMps;

        // ---------------------------------------------------------------- 랜딩기어
        [Header("랜딩기어 항력 (자료가 없으면 비워 둔다)")]
        public LandingGearDragProfile landingGearDrag;

        // ---------------------------------------------------------------- 구조
        [Header("구조 한계 [N] (구간별 순간 합력)")]
        public float limitNose = 2.5e6f;
        public float limitForwardFuselage = 3.5e6f;
        public float limitCenterFuselage = 6.0e6f;
        public float limitAftFuselageTail = 2.5e6f;
        public float limitLeftWing = 3.0e6f;
        public float limitRightWing = 3.0e6f;

        // ---------------------------------------------------------------- 등급
        [Header("판정 임계 (힘 계산 결과만 사용)")]
        public float gradeA_MaxG = 4f;
        public float gradeB_MaxG = 8f;
        public float gradeC_MaxG = 14f;
        public float catastrophicG = 20f;
        public float stopSpeed = 5f;

        // ---------------------------------------------------------------- 파생
        /// <summary>익폭 [m] = 2 x wingTipX.</summary>
        public float WingSpan => wingTipX * 2f;

        internal float RudderTravelLimitDeg(float kcas)
        {
            Vector2 previous = rudderTravelLimitByKcas[0];
            if (kcas <= previous.x) return previous.y;

            for (int i = 1; i < rudderTravelLimitByKcas.Length; i++)
            {
                Vector2 next = rudderTravelLimitByKcas[i];
                if (kcas <= next.x)
                    return Mathf.Lerp(previous.y, next.y, Mathf.InverseLerp(previous.x, next.x, kcas));
                previous = next;
            }

            return previous.y;
        }

        /// <summary>
        /// 모든 수치 필드를 결정적으로 해시한다. A320 spec 을 조용히 고치면 검증에서 잡히게 하기 위한 것.
        /// (물리 파일 md5 검사와 같은 발상.)
        /// landingGearDrag 는 넣지 않는다. 기본 꺼짐 기능이 T42/T43 을 그대로 두어야 한다는
        /// DITCHING_REPORT §41-2 의 비트 보존 조건 때문이며, 값은 LandingGearDragTests 가 고정한다.
        /// </summary>
        public uint ContentHash()
        {
            uint h = 2166136261u;
            void F(float v) { uint b = (uint)BitConverter.SingleToInt32Bits(v); h = (h ^ b) * 16777619u; }
            void I(int v) { h = (h ^ (uint)v) * 16777619u; }
            F(massKg); F(wingAreaTotal); F(aspectRatio); F(oswald); F(cd0);
            F(fuselageLength); F(fuselageWidth); F(fuselageHeight);
            F(wingPanelSpan); F(wingChord); F(wingThickness); F(wingRootX); F(wingTipX); F(wingY); F(wingZ);
            F(vTailChord); F(vTailHeight); F(vTailThickness); F(vTailY); F(vTailZ);
            F(hTailSpan); F(hTailThickness); F(hTailChord); F(hTailY); F(hTailZ);
            I(panelsPerWing); I(fuselageSamplePoints); F(fuselageSampleZFront); F(fuselageSampleZRear);
            I(wingSampleX == null ? 0 : wingSampleX.Length);
            if (wingSampleX != null) foreach (var x in wingSampleX) F(x);
            F(nacelleLocalPos.x); F(nacelleLocalPos.y); F(nacelleLocalPos.z); F(nacelleArea); F(nacelleHeight);
            F(volumeShareFuselage); F(volumeShareWing); F(volumeShareNacelle);
            F(sectionZNose); F(sectionZForward); F(sectionZCenter);
            F(elevatorAuthorityDeg); F(aileronAuthorityDeg); F(rudderAuthorityDeg);
            F(tauElevator); F(tauAileron); F(tauRudder);
            F(elevatorRateDegPerSec); F(aileronRateDegPerSec); F(rudderRateDegPerSec);
            F(aileronSpanStartFraction); F(attitudeHoldKp); F(attitudeHoldKd);
            F(hullDisplacementVolume); F(waterDragCoefficient); F(slammingCoefficient); F(areaScale); F(touchdownSpeedMps);
            F(runwayFlareHeightM); F(runwayFlarePitchDeg); F(tailContactPitchDeg);
            if (maxTireGroundSpeedMps > 0f) F(maxTireGroundSpeedMps);
            F(limitNose); F(limitForwardFuselage); F(limitCenterFuselage); F(limitAftFuselageTail); F(limitLeftWing); F(limitRightWing);
            F(gradeA_MaxG); F(gradeB_MaxG); F(gradeC_MaxG); F(catastrophicG); F(stopSpeed);
            if (rudderTravelLimitByKcas != null && rudderTravelLimitByKcas.Length > 0)
            {
                I(rudderTravelLimitByKcas.Length);
                foreach (Vector2 point in rudderTravelLimitByKcas)
                {
                    F(point.x);
                    F(point.y);
                }
            }
            return h;
        }
    }

    /// <summary>랜딩기어 다리 하나의 실제 상태.</summary>
    public enum GearLegState { UpLocked, DownLocked, DownUnlocked, Unknown }

    /// <summary>세 다리의 실제 상태. 기본값은 모두 올림·잠김이다.</summary>
    [Serializable]
    public struct LandingGearState
    {
        public GearLegState nose, leftMain, rightMain;

        public static LandingGearState All(GearLegState leg)
            => new LandingGearState { nose = leg, leftMain = leg, rightMain = leg };

        public bool IsAll(GearLegState leg) => nose == leg && leftMain == leg && rightMain == leg;
    }

    public enum GearActuation { Unknown, Available, Failed }

    /// <summary>시나리오가 주는 기어 상태와 작동 가용성. 전개 시각·소요 시간 자료가 없어 시간표를 두지 않는다.</summary>
    [Serializable]
    public sealed class LandingGearData
    {
        public LandingGearState start;
        [Tooltip("내림 명령의 결과 상태.")]
        public LandingGearState extended = LandingGearState.All(GearLegState.DownLocked);
        [Tooltip("둘 다 Failed 일 때만 명령이 상태를 바꾸지 못한다. Unknown 은 불능으로 확정하지 않는다.")]
        public GearActuation normalExtension, alternateExtension;
        public string evidence = "";
        [Tooltip("공중 기어 항력. 기본 끔. 켜도 계수가 없는 형상에는 힘을 더하지 않는다.")]
        public bool airborneDrag;
    }

    /// <summary>전체 기어 완전 전개의 항력계수 증분. 기준면적은 wingAreaTotal 이다.</summary>
    [Serializable]
    public sealed class LandingGearDragProfile
    {
        [Tooltip("무플랩 형상의 ΔCD. 0 = 자료 없음.")]
        public float cleanFlapDeltaCd;
        [Tooltip("풀 플랩 형상의 ΔCD. 현재 모델에 플랩 공력이 없어 쓰지 않는다.")]
        public float fullFlapDeltaCd;
        public bool isEstimate = true;
        public string source = "";
    }

    /// <summary>인스펙터에서 편집·교체할 수 있게 하는 래퍼. 순수 데이터는 AircraftSpec 이 전부다.</summary>
    [CreateAssetMenu(menuName = "Ditching/Aircraft Spec", fileName = "AircraftSpec")]
    public class AircraftSpecAsset : ScriptableObject
    {
        public AircraftSpec spec = new AircraftSpec();
    }

    /// <summary>
    /// A320급 근사 기체. 기체 제원을 데이터로 빼기 전 코드에 박혀 있던 값을 한 자리도 바꾸지 않고 옮겼다.
    ///
    /// 이 클래스는 spec 팩토리와, 그 spec 으로 실측한 회귀 기준값을 함께 둔다.
    /// 기준값은 '이 기체의 측정 결과' 이므로 spec 과 물리적으로 붙어 있어야 한다.
    /// </summary>
    public static class A320Spec
    {
        public static AircraftSpec CreateA320214()
        {
            AircraftSpec spec = Create();
            // SR Technics, ATA 27-20-2, table 2 (A320). §33 of DITCHING_REPORT.md records applicability.
            spec.rudderTravelLimitByKcas = new[]
            {
                new Vector2(160f, 25f),
                new Vector2(200f, 14.5f),
                new Vector2(240f, 8.8f),
                new Vector2(320f, 4.8f),
                new Vector2(380f, 3.4f),
            };
            return spec;
        }

        public static AircraftSpec Create()
        {
            return new AircraftSpec
            {
                displayName = "A320급 근사 (박스 프리미티브)",
                notes = "명세 원문의 기체. 질량 60 t, 익폭 34 m, 전장 37 m, 날개 122 m^2, AR 9.5.",
                // NTSB AAR-10/03 §1.6.3: 정상 조종법칙에는 받음각 보호가 유지된다.
                alertEquipment = new FlightAlertEquipment { inhibitedInNormalLaw = FlightAlert.Stall },
                // 접수 속도만 재유도 규칙(k x Vs)의 현재 값이며, 옛 황금값 재현 때는 RegressionInputs 가 옛 값(77.4)을 넣는다.
                // 아래 두 값 외에는 전부 AircraftSpec 의 필드 기본값 = 옮기기 전 코드의 값이다.
                touchdownSpeedMps = RegressionInputs.A320TouchdownMps ?? 80.0f,
                // Airbus Safety First 2020-09 "A Focus on the Landing Flare": 안정 접근의 A318/A319/A320 은 약 30 ft RA.
                // 원문은 전파고도이고 모델 기준점은 최저 샘플점이다. 피치 목표는 기본값 10 deg (출처 미확인).
                runwayFlareHeightM = 9.144f,
                // Airbus FCOM Bulletin 22/3 (2001-05), UK AAIB Bulletin 11/2004 (C-GTDK) 인용 : 주기어 완전 압축 11.7 deg (신장 13.5).
                tailContactPitchDeg = 11.7f,
                // Bridgestone Aircraft Tire Application Table (2022-12) : A320 주기어 46x17R20 정격 225 mph. DITCHING_REPORT §45.
                maxTireGroundSpeedMps = 100.584f,
            };
        }

        /// <summary>
        /// A320 spec 의 내용 해시. 누군가 A320 값을 조용히 고치면 T42 에서 잡힌다.
        /// 값은 T40 덤프에서 채운다.
        /// </summary>
        public const uint ExpectedContentHash = 0xAF6ABCD0u;   // 2026-12-14 활주로 플레어 필드 추가 (그전 0xCAD80081 = 2026-09-15 접수 속도 77.4 -> 80.0 재유도 후, 그전 0x230864DC)

        /// <summary>
        /// 검증 8 (섭동 기능 도입 전)에 측정해 보고서에 실었던 조합표 최대 G.
        /// 당시 Physics.SyncTransforms() 누락 버그가 있어 SyncOnCreate=false 로 재현했을 때만 의미가 있다.
        /// 또한 [10-a] 항력 장부 정리 이전의 극선(미익에 CD0 이중 계상) 값이므로
        /// DitchSimHarness.LegacyPerSurfaceCd0=true 를 함께 켜야 재현된다. 아래 BaselineShippedMaxG 도 같다.
        /// </summary>
        public static readonly float[] BaselinePreSyncFixMaxG =
            { 13.12f, 9.55f, 6.66f, 7.36f, 5.28f, 4.65f, 5.35f, 7.82f };

        /// <summary>검증 8-B 직전에 측정된 조합표 최대 G (공차 0.05 켠 출고 기본 설정).</summary>
        public static readonly float[] BaselineShippedMaxG =
            { 13.26f, 9.73f, 6.54f, 7.29f, 5.43f, 4.42f, 5.61f, 7.88f };

        public static readonly string[] BaselineLabels =
            { "P0/R0", "P0/R10", "P6/R0", "P6/R10", "P10/R0", "P10/R10", "P20/R0", "P20/R10" };
    }
}
