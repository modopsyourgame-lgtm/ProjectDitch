using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 무동력 활공 + 착수 물리. 모든 결과는 AddForceAtPosition 으로 누적된 힘에서 창발한다.
    /// 판정표는 어디에도 없다.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public class DitchingAircraft : MonoBehaviour
    {
        // =====================================================================
        // 기체 제원 — 유일한 출처는 AircraftSpec 이다.
        //
        // 아래 프로퍼티들은 spec 으로 '전달' 만 한다. 물리 계산 코드는 예전과 똑같이
        // cd0, wingAreaTotal, tauElevator ... 라는 이름으로 읽지만 값은 spec 에서 온다.
        // 계산 코드 본문은 배관을 바꾸기 전과 같다. 바뀐 것은 값을 어디서 읽는가뿐이다.
        //
        // spec 을 찾는 순서 : 인스펙터에 넣은 것 -> AircraftBuilder 가 GameObject 에 남긴 것 -> A320.
        // =====================================================================
        [Header("기체 제원")]
        [Tooltip("비워 두면 AircraftBuilder 가 남긴 spec 을, 그것도 없으면 A320 을 쓴다.")]
        public AircraftSpec spec;

        public AircraftSpec Spec
        {
            get
            {
                if (spec != null) return spec;
                var holder = GetComponent<AircraftSpecHolder>();
                if (holder != null && holder.spec != null) return spec = holder.spec;
                return spec = A320Spec.Create();
            }
        }

        // ---- 질량·공력 ----
        public float massKg => Spec.massKg;
        public float wingAreaTotal => Spec.wingAreaTotal;
        public float aspectRatio => Spec.aspectRatio;
        public float oswald => Spec.oswald;
        /// <summary>
        /// 전기체 영양력 항력계수 CD0 (날개 기준면적 S 기준). 정의 : 양력이 0 일 때 기체 전체가 내는
        /// 유해항력을 q x S 로 나눈 값으로, 동체·날개·미익·나셀·간섭 항력을 전부 포함한다.
        /// 명세의 CD = 0.02 + CL^2/(pi AR e) 는 이 전기체 극선이며, 그래서 L/D_max = 17.28 이 명세의
        /// 활공비 기대치 17 +- 3 과 맞는다. 표면 하나의 형상 항력계수가 아니다 — 표면별로는 Cd0For() 로 배분한다.
        /// </summary>
        public float cd0 => Spec.cd0;

        [Header("항력 장부 (회귀 비교 전용)")]
        [Tooltip("true 면 [10-a] 이전처럼 전기체 CD0 를 미익에도 각자 면적으로 또 매긴다 (이중 계상). " +
                 "옛 황금값 재현 전용이며 정상 동작은 항상 false 다.")]
        public bool legacyPerSurfaceCd0 = false;

        /// <summary>
        /// 표면 s 가 짊어질 유해항력계수. 전기체 CD0 x 그 표면의 몫(parasiticShare).
        /// 정상 : 날개 패널 1, 미익 0 -> 기체 전체 유해항력 = CD0 x q x S 로 정확히 한 번 계상된다.
        /// legacyPerSurfaceCd0 : 모든 표면에 CD0 (옛 극선 재현).
        /// </summary>
        public float Cd0For(AeroSurface s) => legacyPerSurfaceCd0 ? cd0 : cd0 * s.parasiticShare;

        /// <summary>
        /// BL-004 출고 기본값. false = 미익 유도항력에 날개 AR (명세 원문), true = 미익 자기 기하 AR (스팬^2/면적).
        /// 이 값이 곧 '출고 극선' 의 정의이며, DitchSimHarness.TailOwnAspectRatio 의 초기값이기도 하다.
        /// </summary>
        // BL-004 (2026-09-15) : true. 미익 유도항력 CL^2/(pi AR e) 의 AR 은 그 표면 자기 기하 AR (명세 박스 스팬^2/면적 ;
        // A320 수평미익 2.0, 수직미익 1.2 ; 767 4.43, 1.38). 날개 AR 을 미익에 쓰면 미익이 유해항력 없는 '공짜 양력면' 이 되어
        // 전기체 L/D 가 교과서 극선을 3.7 % 넘었다. 값을 맞추려 정한 것이 아니라 표면 기하에서 나오는 값이다 (e 는 명세 0.8 그대로).
        public const bool DefaultTailOwnAspectRatio = true;

        [Tooltip("BL-004 : true 면 미익의 유도항력에 날개 AR 대신 미익 자기 기하 AR(스팬^2/면적)을 쓴다. " +
                 "기본값은 DefaultTailOwnAspectRatio. 재기준화 비교에서만 하네스가 바꾼다.")]
        public bool tailOwnAspectRatio = DefaultTailOwnAspectRatio;

        /// <summary>
        /// 표면 s 의 유도항력에 쓸 종횡비. legacyPerSurfaceCd0 (옛 극선 재현) 이면 항상 날개 AR.
        /// 그 외 : tailOwnAspectRatio 면 미익은 자기 AR, 아니면 날개 AR.
        /// </summary>
        public float AspectRatioFor(AeroSurface s)
            => !legacyPerSurfaceCd0 && tailOwnAspectRatio && s.ownAspectRatio > 0f && !s.name.StartsWith("Wing")
               ? s.ownAspectRatio : aspectRatio;

        // ---- 조종 ----
        public float elevatorAuthorityDeg => Spec.elevatorAuthorityDeg;
        public float aileronAuthorityDeg => Spec.aileronAuthorityDeg;
        public float rudderAuthorityDeg => Spec.rudderAuthorityDeg;
        [Tooltip("조종간 중립에서 유지되는 엘리베이터 트림 각도(deg). 실행 중 트림 해로 바뀌는 상태값이라 spec 이 아니다.")]
        public float elevatorTrimDeg = 0f;
        public float tauElevator => Spec.tauElevator;
        public float tauAileron => Spec.tauAileron;
        public float tauRudder => Spec.tauRudder;
        public float elevatorRateDegPerSec => Spec.elevatorRateDegPerSec;
        public float aileronRateDegPerSec => Spec.aileronRateDegPerSec;
        public float rudderRateDegPerSec => Spec.rudderRateDegPerSec;
        public float attitudeHoldKp => Spec.attitudeHoldKp;
        public float attitudeHoldKd => Spec.attitudeHoldKd;
        public float aileronSpanStartFraction => Spec.aileronSpanStartFraction;

        // 편향 속도 한계가 걸린 '실제' 조타각 [deg]
        public float ElevatorDeg { get; private set; }
        public float AileronDeg { get; private set; }
        public float RudderDeg { get; private set; }

        [HideInInspector] public float pitchInput;  // W:-1 (기수 하강) / S:+1 (기수 상승)
        [HideInInspector] public float rollInput;   // D:+1 (우 롤) / A:-1
        [HideInInspector] public float yawInput;    // E:+1 (우 요) / Q:-1

        // ---------------- 비대칭 시드 ----------------
        [Header("비대칭 시드 (제작 공차 / 대기 난류)")]
        [Tooltip("제작 공차 씨앗. 같은 씨앗이면 항상 같은 기체 개체가 나온다.")]
        public int manufacturingSeed = 1337;
        [Tooltip("각 표면 취부각의 고정 미세 편차 진폭 [deg]. 0 이면 완전 대칭 = 실속해도 스핀이 안 난다.")]
        public float manufacturingToleranceDeg = 0.05f;
        public TurbulenceField turbulence = new TurbulenceField();

        // ---------------- 착수 물리 ----------------
        [Header("착수 환경 (기체가 아니라 물의 성질)")]
        public float waterLevelY = 0f;
        public float rhoWater = 1000f;
        // 배수 체적·물 저항·슬래밍·면적 배율은 기체 속성이므로 spec 에서 읽는다
        public float hullDisplacementVolume => Spec.hullDisplacementVolume;
        public float waterDragCoefficient => Spec.waterDragCoefficient;
        public float slammingCoefficient => Spec.slammingCoefficient;
        public float areaScale => Spec.areaScale;
        [Tooltip("저항 면적을 포인트 법선과 속도의 내적으로 투영한다. 기본은 끔 = 명세 원문 공식 그대로 A_i 전체를 쓴다. "+
                 "켜면 활주 중 종방향 저항이 0 으로 수렴해 기체가 물수제비처럼 스키핑한다.")]
        public bool projectDragArea = false;

        // ---------------- 구조 ----------------
        // 구조 한계 [N] (구간별 순간 합력) — spec 에서
        public float limitNose => Spec.limitNose;
        public float limitForwardFuselage => Spec.limitForwardFuselage;
        public float limitCenterFuselage => Spec.limitCenterFuselage;
        public float limitAftFuselageTail => Spec.limitAftFuselageTail;
        public float limitLeftWing => Spec.limitLeftWing;
        public float limitRightWing => Spec.limitRightWing;

        // ---------------- 슬래밍 상한 ----------------
        [Header("슬래밍 상한 (물은 에너지를 주입할 수 없다)")]
        [Tooltip("슬래밍이 기체의 수면 법선 방향 속도를 아래->위로 뒤집지 못하게 일괄 스케일한다. " +
                 "물은 접근 운동량을 흡수할 뿐, 들어온 것보다 빠르게 되돌려 줄 수 없다. " +
                 "부력과 저항은 이 상한의 대상이 아니다.")]
        public bool capSlamming = true;

        // ---------------- 물리 스텝 ----------------
        [Header("물리 스텝")]
        public float coarseFixedDelta = 0.02f;    // 50 Hz
        public float fineFixedDelta = 0.002f;     // 500 Hz
        public float fineTriggerAltitude = 100f;  // 최저점이 수면 100m 이내
        [Tooltip("침투량 기반 적응 서브스텝. 스텝당 수면 법선 방향 침투가 " +
                 "maxPenetrationPerStep 을 넘지 않도록 dt 를 줄인다.")]
        public bool adaptiveSubstep = true;
        public float maxPenetrationPerStep = 0.05f;
        [Tooltip("스텝 하한 [s]. 0.0002 = 5000 Hz. 더 필요한 경우 여기서 멈추고 로그를 남긴다.")]
        public float minFixedDelta = 0.0002f;

        // ---------------- 에너지 감시 ----------------
        [Header("에너지 감시 (상시 가드, 디버그 기능 아님)")]
        public bool energyGuard = true;
        [Tooltip("부동소수점 잡음 허용치 [J]. 이보다 크게 증가하면 LogError.")]
        public float energyGuardToleranceJ = 500f;
        [Tooltip("한 런에서 남길 최대 덤프 수. 초과분은 카운트만 한다.")]
        public int energyGuardMaxDumps = 20;

        // 판정 임계 (힘 계산 결과만 사용) — spec 에서
        public float gradeA_MaxG => Spec.gradeA_MaxG;
        public float gradeB_MaxG => Spec.gradeB_MaxG;
        public float gradeC_MaxG => Spec.gradeC_MaxG;
        public float catastrophicG => Spec.catastrophicG;
        public float stopSpeed => Spec.stopSpeed;

        [Header("드라이버")]
        [Tooltip("true 면 FixedUpdate 를 무시하고 외부(테스트 하네스)가 Tick 을 호출한다.")]
        public bool externallyDriven = false;
        public bool verboseStepLog = true;

        // ---------------- 런타임 ----------------
        public Rigidbody Rb { get; private set; }
        public List<AeroSurface> Surfaces { get; private set; } = new List<AeroSurface>();
        public List<WaterSamplePoint> WaterPoints { get; private set; } = new List<WaterSamplePoint>();

        public static readonly string[] SectionNames =
            { "기수", "전방동체", "중앙동체", "후방동체+꼬리", "좌날개", "우날개" };

        readonly Vector3[] sectionForceAccum = new Vector3[6];
        public float[] SectionMaxLoad { get; private set; } = new float[6];
        public bool[] SectionBroken { get; private set; } = new bool[6];

        public bool HasTouched { get; private set; }
        public bool HasStopped { get; private set; }
        public float MaxDecelG { get; private set; }
        public float SimTime { get; private set; }

        // 최초 접수 순간 기록
        public float ImpactPitchDeg, ImpactRollDeg, ImpactSinkRate, ImpactAirspeed, ImpactTime;
        public float ImpactGroundSpeed { get; private set; }

        Vector3 prevVelocity;
        bool fineStepActive;

        // 활공비 3초 이동 평균.
        // 순간 활공비를 평균내면 푸고이드(장주기 진동) 때문에 강하 국면만 표본에 들어와
        // 심하게 과소평가된다. 3초 창의 실제 이동 거리 / 실제 고도 손실로 계산한다.
        readonly Queue<Vector3> glidePositions = new Queue<Vector3>();
        readonly Queue<float> glideSampleTimes = new Queue<float>();
        public float CurrentGlideRatio { get; private set; }
        public float AverageGlideRatio3s { get; private set; }

        public float Altitude => Rb != null ? Rb.worldCenterOfMass.y - waterLevelY : 0f;
        /// <summary>이번 비행에 적용하는 평균풍의 월드 속도 [m/s].</summary>
        public Vector3 AmbientWindWorld { get; set; }
        public bool HasAmbientWind => AmbientWindWorld.x != 0f || AmbientWindWorld.y != 0f || AmbientWindWorld.z != 0f;
        public Vector3 AirVelocityWorld => Rb == null ? Vector3.zero
            : HasAmbientWind ? Rb.linearVelocity - AmbientWindWorld : Rb.linearVelocity;

        // ---------------------------------------------------------------- 랜딩기어
        LandingGearData gearData;

        /// <summary>공중 기어 항력. 기본 끔이며 시나리오 값이 ConfigureGear 로 들어온다.</summary>
        public bool airborneGearDrag { get; private set; }
        /// <summary>조종실의 기어 명령. 실제 상태는 GearState 다.</summary>
        public bool GearCommandDown { get; private set; }
        public LandingGearState GearState { get; private set; }
        /// <summary>직전 스텝에 실제로 가한 기어 항력 [N]. 계측용.</summary>
        public float LastGearDragN { get; private set; }

        public bool GearDownAndLocked => GearState.IsAll(GearLegState.DownLocked);
        float GearDragDeltaCd => Spec.landingGearDrag?.cleanFlapDeltaCd ?? 0f;
        bool GearDragActive => airborneGearDrag && !HasTouched && GearDownAndLocked && GearDragDeltaCd > 0f;
        /// <summary>항력을 켰고 기어가 올라가 있지 않은데, 지금 상태에 쓸 계수가 없다.</summary>
        public bool GearDragDataMissing => airborneGearDrag && !GearState.IsAll(GearLegState.UpLocked) &&
                                           !(GearDownAndLocked && GearDragDeltaCd > 0f);

        /// <summary>플레이와 하네스가 함께 쓰는 유일한 초기 상태 설정 경로.</summary>
        public void ConfigureGear(LandingGearData data)
        {
            gearData = data;
            airborneGearDrag = data != null && data.airborneDrag;
            ResetGear();
        }

        /// <summary>전개·수납 명령. 전개 소요 시간 자료가 없어 상태는 즉시 바뀐다.</summary>
        public void CommandGear(bool down)
        {
            GearCommandDown = down;
            if (gearData != null && gearData.normalExtension == GearActuation.Failed &&
                gearData.alternateExtension == GearActuation.Failed) return;
            GearState = !down ? LandingGearState.All(GearLegState.UpLocked)
                : gearData?.extended ?? LandingGearState.All(GearLegState.DownLocked);
        }

        void ResetGear()
        {
            GearState = gearData?.start ?? default;
            GearCommandDown = !GearState.IsAll(GearLegState.UpLocked);
            LastGearDragN = 0f;
        }
        public float Airspeed => Rb != null
            ? (HasAmbientWind ? (Rb.linearVelocity - AmbientWindWorld).magnitude : Rb.linearVelocity.magnitude)
            : 0f;
        public float GroundSpeed => Rb != null ? new Vector2(Rb.linearVelocity.x, Rb.linearVelocity.z).magnitude : 0f;
        public float SinkRate => Rb != null ? -Rb.linearVelocity.y : 0f;
        float desiredDt = 0.02f;
        public float DesiredFixedDelta => desiredDt;
        public float StepHz => desiredDt > 0f ? 1f / desiredDt : 0f;
        public bool FineStepActive => fineStepActive;

        // 진단
        public float LastSlamScale { get; private set; } = 1f;
        public int SlamCapEvents { get; private set; }
        public int SubstepFloorEvents { get; private set; }
        public float MinStepUsed { get; private set; } = float.MaxValue;
        public int EnergyViolations { get; private set; }
        public float MaxEnergyViolationJ { get; private set; }
        /// <summary>접수 후 기체 '최저점' 이 도달한 최고 고도 [m]. 무게중심이 아니다 —
        /// 롤 90도면 익단이 수면에 닿아도 무게중심은 반익폭만큼 위에 있어 기하학적으로 높게 나온다.
        /// 기체가 실제로 물을 떠났는지는 최저점으로만 판정할 수 있다.</summary>
        public float MaxAltitudeAfterTouch { get; private set; }
        /// <summary>수면을 완전히 벗어나는 순간의 상승 속도 [m/s]. 물이 튕겨 올렸는지의 직접 증거.</summary>
        public float ExitVerticalSpeed { get; private set; }
        public float EnergyAtTouch { get; private set; }
        public float EnergyNow { get; private set; }

        /// <summary>엔진 정지(시뮬 시작)부터 첫 조종 입력까지 걸린 시간 [s]. -1 = 아직 없음.</summary>
        public float FirstControlInputTime { get; private set; } = -1f;

        void Awake()
        {
            Rb = GetComponent<Rigidbody>();
            Rb.mass = massKg;
            BuildSurfaces();
            BuildWaterPoints();
            prevVelocity = Rb.linearVelocity;
        }

        public void EnsureBuilt()
        {
            if (Rb == null) Rb = GetComponent<Rigidbody>();
            if (Surfaces.Count == 0) BuildSurfaces();
            if (WaterPoints.Count == 0) BuildWaterPoints();
            AssignAileronChannels();
        }

        // =====================================================================
        // 표면 정의: 좌우 날개 6조각씩 + 수평미익 2 + 수직미익 1 = 15
        //
        // 항력 장부 ([10-a], BL-002) :
        //   CD0 = 0.02 는 '전기체' 영양력 항력계수(날개 기준면적 S 기준)다 — 동체·날개·미익·나셀·간섭을 전부 포함한다.
        //   따라서 기체 전체에서 정확히 한 번, 즉 CD0 x q x S 만 계상해야 한다. 날개 패널 면적 합이 S 이므로
        //   날개 패널이 parasiticShare = 1 로 전부 짊어지고, 미익은 parasiticShare = 0 (유도항력만) 이다.
        //   그전에는 미익에도 각자 면적으로 CD0 를 또 매겨 A320 +39 % / 767 +44 % 가 이중 계상됐다
        //   (회귀 스위치 legacyPerSurfaceCd0 가 그 상태를 재현한다).
        //   동체 항력은 '없는' 것이 아니라 CD0 안에 들어 있다. 다만 그 힘이 동체 축이 아니라 날개 1/4 시위점(wingY)에
        //   걸리므로 피칭 모멘트에 상한 약 0.15 deg 트림 오차가 있다 — 옛 모델에도 똑같이 있던 오차이고 무시할 크기다.
        //   출고 기본값은 미익 자체 AR 을 쓴다. 이전 극선 재현의 선택은 AspectRatioFor 참조.
        // =====================================================================
        void BuildSurfaces()
        {
            Surfaces.Clear();

            var sp = Spec;
            int panelsPerWing = sp.panelsPerWing;
            float span = sp.wingTipX - sp.wingRootX;                           // A320: 15
            float panelSpan = span / panelsPerWing;                            // A320: 2.5
            float panelArea = wingAreaTotal / (panelsPerWing * 2);             // A320: 122/12
            // 1/4 시위점: 박스 중심 z 에서 시위의 1/4 만큼 앞
            float wingQuarterZ = sp.wingZ + sp.wingChord * 0.25f;

            for (int side = 0; side < 2; side++)
            {
                float sgn = side == 0 ? +1f : -1f;
                Section sec = side == 0 ? Section.RightWing : Section.LeftWing;
                for (int i = 0; i < panelsPerWing; i++)
                {
                    float x = sgn * (sp.wingRootX + panelSpan * (i + 0.5f));
                    Surfaces.Add(new AeroSurface
                    {
                        name = (side == 0 ? "WingR" : "WingL") + i,
                        localPos = new Vector3(x, sp.wingY, wingQuarterZ),
                        chordAxis = Vector3.forward,
                        normalAxis = Vector3.up,
                        area = panelArea,
                        parasiticShare = 1f,             // 전기체 CD0 를 날개 패널이 전부 짊어진다 (패널 면적 합 = S)
                        ownAspectRatio = sp.aspectRatio,
                        section = sec,
                        channel = ControlChannel.None,   // 아래 AssignAileronChannels() 에서 결선
                        controlGain = 1f
                    });
                }
            }

            // 수평미익 2조각 (박스 중심 z = -16.5, 시위 3 -> LE z = -15, 1/4 시위 z = -15.75)
            float hQuarterZ = sp.hTailZ + sp.hTailChord * 0.25f;
            float hArea = sp.hTailSpan * sp.hTailChord * 0.5f; // A320: 9 each
            for (int i = 0; i < 2; i++)
            {
                float x = (i == 0 ? +1f : -1f) * sp.hTailSpan * 0.25f;
                Surfaces.Add(new AeroSurface
                {
                    name = "HTail" + (i == 0 ? "R" : "L"),
                    localPos = new Vector3(x, sp.hTailY, hQuarterZ),
                    chordAxis = Vector3.forward,
                    normalAxis = Vector3.up,
                    area = hArea,
                    parasiticShare = 0f,                 // 유해항력은 전기체 CD0 안에 있다. 미익은 유도항력만.
                    ownAspectRatio = sp.hTailSpan / sp.hTailChord,   // 기하 AR = 스팬^2 / (스팬 x 시위). what-if 전용
                    section = Section.AftFuselageTail,
                    channel = ControlChannel.Elevator,
                    controlGain = 1f
                });
            }

            // 수직미익 1조각 (박스 중심 z = -16, 시위 5 -> LE z = -13.5, 1/4 시위 z = -14.75)
            float vQuarterZ = sp.vTailZ + sp.vTailChord * 0.25f;
            Surfaces.Add(new AeroSurface
            {
                name = "VTail",
                localPos = new Vector3(0f, sp.vTailY, vQuarterZ),
                chordAxis = Vector3.forward,
                normalAxis = Vector3.right,   // 양(+) 양력 = 우측
                area = sp.vTailChord * sp.vTailHeight, // A320: 30
                parasiticShare = 0f,                   // 미익은 유도항력만
                ownAspectRatio = sp.vTailHeight / sp.vTailChord,   // 기하 AR (동체 끝판 효과 미반영). what-if 전용
                section = Section.AftFuselageTail,
                channel = ControlChannel.Rudder,
                controlGain = 1f
            });

            AssignAileronChannels();
            ApplyManufacturingTolerance();
        }

        /// <summary>
        /// 제작 공차. 각 표면의 취부각에 씨앗으로 결정되는 고정 미세 편차를 준다.
        /// 완전 대칭 기체는 좌우 양력차가 정확히 0 이라 실속해도 절대 스핀에 들어가지 않는다.
        /// 실기는 리깅 공차 때문에 반드시 한쪽으로 무너진다. 씨앗을 바꾸면 개체가 바뀐다.
        /// manufacturingToleranceDeg = 0 이면 편차가 정확히 0 이므로 완전 대칭으로 되돌아간다.
        /// </summary>
        /// <summary>
        /// 에일러론 결선. 패널 인덱스를 하드코딩하지 않고 반익폭 비율 임계값에서 유도한다.
        /// 패널 중심이 aileronSpanStartFraction 보다 바깥에 있으면 에일러론.
        /// </summary>
        public void AssignAileronChannels()
        {
            for (int i = 0; i < Surfaces.Count; i++)
            {
                var s = Surfaces[i];
                if (!s.name.StartsWith("Wing")) continue;
                float frac = Mathf.Abs(s.localPos.x) / Spec.wingTipX;
                bool isAileron = frac >= aileronSpanStartFraction;
                s.channel = !isAileron ? ControlChannel.None
                          : s.localPos.x > 0f ? ControlChannel.AileronRight : ControlChannel.AileronLeft;
            }
        }

        public void ApplyManufacturingTolerance()
        {
            for (int i = 0; i < Surfaces.Count; i++)
                Surfaces[i].incidenceDeg = DeterministicNoise.Unit(manufacturingSeed, i) * manufacturingToleranceDeg;
            InvalidateGlidePolar();
        }

        // =====================================================================
        // 샘플 포인트: 동체 12 + 날개 4x2 + 나셀 1x2 = 22
        // =====================================================================
        void BuildWaterPoints()
        {
            WaterPoints.Clear();

            var sp = Spec;
            // --- 동체 중심선 앞 -> 뒤 ---
            int nFus = sp.fuselageSamplePoints;
            float zFront = sp.fuselageSampleZFront, zRear = sp.fuselageSampleZRear;
            float dz = (zFront - zRear) / (nFus - 1);
            float fusBottomY = -sp.fuselageHeight * 0.5f;   // A320: -2
            float fusStationArea = dz * sp.fuselageWidth;   // A320: 3.09 * 4

            for (int i = 0; i < nFus; i++)
            {
                float z = zFront - dz * i;
                WaterPoints.Add(new WaterSamplePoint
                {
                    name = "Fus" + i,
                    localPos = new Vector3(0f, fusBottomY, z),
                    localNormal = Vector3.down,
                    area = fusStationArea,
                    height = sp.fuselageHeight,
                    section = SectionForZ(z),
                    volume = 0f  // 아래에서 배분
                });
            }

            // --- 날개 (끝 포함) ---
            float[] wingXs = sp.wingSampleX;
            float wingBottomY = sp.wingY - sp.wingThickness * 0.5f; // A320: -1.25
            float wingStationArea = sp.wingPanelSpan / wingXs.Length * sp.wingChord; // A320: 15
            for (int side = 0; side < 2; side++)
            {
                float sgn = side == 0 ? +1f : -1f;
                Section sec = side == 0 ? Section.RightWing : Section.LeftWing;
                for (int i = 0; i < wingXs.Length; i++)
                {
                    WaterPoints.Add(new WaterSamplePoint
                    {
                        name = (side == 0 ? "WingR" : "WingL") + i,
                        localPos = new Vector3(sgn * wingXs[i], wingBottomY, sp.wingZ),
                        localNormal = Vector3.down,
                        area = wingStationArea,
                        height = sp.wingThickness * 2f,
                        section = sec,
                        volume = 0f
                    });
                }
            }

            // --- 엔진 나셀 위치 각 1개 ---
            for (int side = 0; side < 2; side++)
            {
                float sgn = side == 0 ? +1f : -1f;
                WaterPoints.Add(new WaterSamplePoint
                {
                    name = side == 0 ? "NacelleR" : "NacelleL",
                    localPos = new Vector3(sgn * sp.nacelleLocalPos.x, sp.nacelleLocalPos.y, sp.nacelleLocalPos.z),
                    localNormal = Vector3.down,
                    area = sp.nacelleArea,
                    height = sp.nacelleHeight,
                    section = side == 0 ? Section.RightWing : Section.LeftWing,
                    volume = 0f
                });
            }

            // --- 체적 배분 (합 = hullDisplacementVolume) ---
            float vFus = hullDisplacementVolume * sp.volumeShareFuselage / nFus;
            float vWing = hullDisplacementVolume * sp.volumeShareWing / (wingXs.Length * 2f);
            float vNac = hullDisplacementVolume * sp.volumeShareNacelle / 2f;
            for (int i = 0; i < WaterPoints.Count; i++)
            {
                var p = WaterPoints[i];
                if (p.name.StartsWith("Fus")) p.volume = vFus;
                else if (p.name.StartsWith("Nacelle")) p.volume = vNac;
                else p.volume = vWing;
            }
        }

        Section SectionForZ(float z)
        {
            var sp = Spec;
            if (z >= sp.sectionZNose) return Section.Nose;
            if (z >= sp.sectionZForward) return Section.ForwardFuselage;
            if (z >= sp.sectionZCenter) return Section.CenterFuselage;
            return Section.AftFuselageTail;
        }

        public float SectionLimit(int i)
        {
            switch ((Section)i)
            {
                case Section.Nose: return limitNose;
                case Section.ForwardFuselage: return limitForwardFuselage;
                case Section.CenterFuselage: return limitCenterFuselage;
                case Section.AftFuselageTail: return limitAftFuselageTail;
                case Section.LeftWing: return limitLeftWing;
                default: return limitRightWing;
            }
        }

        // =====================================================================
        // 물리 스텝
        // =====================================================================
        bool firstStepDone;
        float lastAppliedDt;

        // FixedUpdate 는 물리 적분 '이전'에 호출된다. 따라서 직전 스텝의 결과 집계(PostStep)를
        // 먼저 처리하고, 그 다음 스텝 길이를 정하고, 마지막으로 이번 스텝의 힘을 넣는다.
        void FixedUpdate()
        {
            if (externallyDriven) return;
            if (firstStepDone) PostStep(lastAppliedDt);
            UpdateFixedDeltaTime();
            lastAppliedDt = Time.fixedDeltaTime;
            Tick(lastAppliedDt);
            firstStepDone = true;
        }

        float lastFloorLogTime = -999f;

        /// <summary>
        /// 수면까지 100m 이내면 고정밀 구간으로 들어가고, 정지 후 복귀한다. 전환 여부를 반환한다.
        /// 고정밀 구간 안에서는 침투량 기반으로 dt 를 더 줄인다:
        ///   dt = maxPenetrationPerStep / (샘플 포인트의 최대 수면 법선 방향 접근 속도)
        /// 침투는 수면 법선(연직) 방향이므로, 강하율이 낮은 정상 착수에서는
        /// 필요 dt 가 fineFixedDelta 보다 커서 500 Hz 가 그대로 유지된다.
        /// </summary>
        public bool UpdateFixedDeltaTime()
        {
            bool want = !HasStopped && LowestPointAltitude() <= fineTriggerAltitude;
            bool changed = want != fineStepActive;
            if (changed)
            {
                float from = desiredDt;
                fineStepActive = want;
                if (verboseStepLog)
                {
                    Debug.Log(string.Format(
                        "[PhysStep] t={0:F3}s  fixedDeltaTime {1} -> {2}  ({3})  최저점고도={4:F1}m  속도={5:F1}m/s",
                        SimTime, from, want ? fineFixedDelta : coarseFixedDelta,
                        want ? "고정밀 구간 진입 (500Hz~)" : "50Hz 복귀",
                        LowestPointAltitude(), Airspeed));
                }
            }

            if (!fineStepActive)
            {
                desiredDt = coarseFixedDelta;
            }
            else
            {
                float dt = fineFixedDelta;
                if (adaptiveSubstep)
                {
                    float vn = MaxApproachSpeed();
                    if (vn > 1e-3f)
                    {
                        float need = maxPenetrationPerStep / vn;
                        if (need < dt) dt = need;
                        if (dt < minFixedDelta)
                        {
                            dt = minFixedDelta;
                            SubstepFloorEvents++;
                            if (verboseStepLog && SimTime - lastFloorLogTime > 0.25f)
                            {
                                lastFloorLogTime = SimTime;
                                Debug.LogWarning(string.Format(
                                    "[Substep] t={0:F4}s  침투 한계 초과: 접근속도 {1:F1} m/s 에는 dt={2:E2}s 가 필요하지만 " +
                                    "하한 {3:E2}s ({4:F0} Hz) 에서 멈춘다. 스텝당 침투 {5:F3} m (목표 {6:F3} m)",
                                    SimTime, vn, need, minFixedDelta, 1f / minFixedDelta,
                                    vn * minFixedDelta, maxPenetrationPerStep));
                            }
                        }
                    }
                }
                desiredDt = Mathf.Clamp(dt, minFixedDelta, fineFixedDelta);
            }

            if (desiredDt < MinStepUsed) MinStepUsed = desiredDt;

            if (!externallyDriven && !Mathf.Approximately(Time.fixedDeltaTime, desiredDt))
                Time.fixedDeltaTime = desiredDt;
            return changed;
        }

        /// <summary>샘플 포인트들의 수면 법선(연직) 방향 최대 접근 속도 [m/s].</summary>
        public float MaxApproachSpeed()
        {
            float vMax = 0f;
            var t = transform;
            for (int i = 0; i < WaterPoints.Count; i++)
            {
                Vector3 wp = t.TransformPoint(WaterPoints[i].localPos);
                float down = -Rb.GetPointVelocity(wp).y;
                if (down > vMax) vMax = down;
            }
            return vMax;
        }

        public float LowestPointAltitude()
        {
            float lowest = float.MaxValue;
            var t = transform;
            for (int i = 0; i < WaterPoints.Count; i++)
            {
                float y = t.TransformPoint(WaterPoints[i].localPos).y;
                if (y < lowest) lowest = y;
            }
            return lowest - waterLevelY;
        }

        /// <summary>한 물리 스텝의 모든 힘을 적용한다. Physics.Simulate 직전에 호출된다.</summary>
        public void Tick(float dt)
        {
            for (int i = 0; i < 6; i++) sectionForceAccum[i] = Vector3.zero;

            if (FirstControlInputTime < 0f &&
                (Mathf.Abs(pitchInput) > 0.01f || Mathf.Abs(rollInput) > 0.01f || Mathf.Abs(yawInput) > 0.01f))
                FirstControlInputTime = SimTime;

            UpdateActuators(dt);
            ApplyAerodynamics();
            ApplyWaterForces(dt);

            for (int i = 0; i < 6; i++)
            {
                float m = sectionForceAccum[i].magnitude;
                if (m > SectionMaxLoad[i]) SectionMaxLoad[i] = m;
                if (!SectionBroken[i] && m > SectionLimit(i))
                {
                    SectionBroken[i] = true;
                    Debug.Log(string.Format("[STRUCT] t={0:F3}s  {1} 파손:  {2:E3} N > 한계 {3:E3} N",
                        SimTime, SectionNames[i], m, SectionLimit(i)));
                }
            }
        }

        /// <summary>Physics.Simulate 직후 호출. 속도 변화 기반 지표를 갱신한다.</summary>
        public void PostStep(float dt)
        {
            if (dt <= 0f) return;
            SimTime += dt;

            // 최초 접수 판정
            if (!HasTouched && LowestPointAltitude() <= 0f)
            {
                HasTouched = true;
                ImpactTime = SimTime;
                ImpactPitchDeg = PitchDeg();
                ImpactRollDeg = RollDeg();
                ImpactSinkRate = SinkRate;
                ImpactAirspeed = Airspeed;
                ImpactGroundSpeed = GroundSpeed;
                EnergyAtTouch = MechanicalEnergy();
                MaxAltitudeAfterTouch = LowestPointAltitude();
                Debug.Log(string.Format(
                    "[TOUCH] t={0:F3}s  피치={1:F2}deg 롤={2:F2}deg 강하율={3:F2}m/s 대기속도={4:F2}m/s",
                    ImpactTime, ImpactPitchDeg, ImpactRollDeg, ImpactSinkRate, ImpactAirspeed));
            }

            // 감속 G (접수 이후)
            Vector3 v = Rb.linearVelocity;
            if (HasTouched)
            {
                float g = (prevVelocity - v).magnitude / dt / 9.81f;
                if (g > MaxDecelG) MaxDecelG = g;
            }
            prevVelocity = v;

            RunEnergyGuard(dt);

            if (HasTouched)
            {
                float low = LowestPointAltitude();
                if (low > MaxAltitudeAfterTouch) MaxAltitudeAfterTouch = low;
                if (wasSubmergedPrevStep && !AnySubmergedThisStep && v.y > ExitVerticalSpeed)
                    ExitVerticalSpeed = v.y;
                wasSubmergedPrevStep = AnySubmergedThisStep;
            }

            if (HasTouched && !HasStopped && v.magnitude < stopSpeed)
            {
                HasStopped = true;
                Debug.Log(string.Format("[STOP] t={0:F3}s  속도 {1:F2} m/s < {2} m/s.  최대감속 {3:F2} G",
                    SimTime, v.magnitude, stopSpeed, MaxDecelG));
            }

            UpdateGlideRatio();
        }

        // =====================================================================
        // 에너지 감시 — 상시 가드
        // =====================================================================
        float prevEnergy;
        bool prevEnergyValid;
        int energyDumps;

        /// <summary>총 역학에너지 = 병진 운동 + 회전 운동 + 중력 위치 [J].</summary>
        public float MechanicalEnergy()
        {
            Vector3 v = Rb.linearVelocity;
            float ke = 0.5f * Rb.mass * v.sqrMagnitude;

            Quaternion q = transform.rotation * Rb.inertiaTensorRotation;
            Vector3 wl = Quaternion.Inverse(q) * Rb.angularVelocity;
            Vector3 I = Rb.inertiaTensor;
            float kr = 0.5f * (I.x * wl.x * wl.x + I.y * wl.y * wl.y + I.z * wl.z * wl.z);

            float pe = Rb.mass * 9.81f * (Rb.worldCenterOfMass.y - waterLevelY);
            return ke + kr + pe;
        }

        /// <summary>
        /// 수면 접촉 중 매 스텝, 기체 역학에너지가 늘어나면 LogError 로 덤프한다.
        /// 부력은 물의 위치에너지에서 오는 보존력이라 기체 에너지를 정당하게 올릴 수 있으므로
        /// 그 일률만큼은 허용치에 더한다. 즉 이 가드가 잡는 것은
        /// '슬래밍/저항이 에너지를 주입하는' 물리적으로 불가능한 경우다.
        /// </summary>
        void RunEnergyGuard(float dt)
        {
            if (!energyGuard) return;

            float e = MechanicalEnergy();
            EnergyNow = e;

            if (!AnySubmergedThisStep) { prevEnergy = e; prevEnergyValid = true; return; }

            if (prevEnergyValid)
            {
                float dE = e - prevEnergy - buoyancyWorkThisStep;
                if (dE > energyGuardToleranceJ)
                {
                    EnergyViolations++;
                    if (dE > MaxEnergyViolationJ) MaxEnergyViolationJ = dE;
                    if (energyDumps < energyGuardMaxDumps)
                    {
                        energyDumps++;
                        Debug.LogError(EnergyDump(dE, dt));
                        if (energyDumps == energyGuardMaxDumps)
                            Debug.LogWarning($"[EnergyGuard] 덤프 {energyGuardMaxDumps}건 도달. 이후는 카운트만 한다.");
                    }
                }
            }
            prevEnergy = e;
            prevEnergyValid = true;
        }

        string EnergyDump(float dE, float dt)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"[EnergyGuard] 물이 에너지를 주입했다. t={SimTime:F4}s  dt={dt:E2}s ({1f / dt:F0} Hz)");
            sb.AppendLine($"  증가량 {dE:E4} J (부력 일 {buoyancyWorkThisStep:E4} J 제외 후), 총 역학에너지 {EnergyNow:E4} J");
            sb.AppendLine($"  속도 {Rb.linearVelocity} |v|={Rb.linearVelocity.magnitude:F2} m/s, 각속도 {Rb.angularVelocity}");
            sb.AppendLine($"  슬래밍 스케일 {LastSlamScale:F4} (상한 개입 누적 {SlamCapEvents}회)");
            sb.AppendLine($"  {"포인트",-10} {"v_n[m/s]",10} {"침수율",8} {"부력[N]",12} {"저항[N]",12} {"슬래밍[N]",12}");
            for (int i = 0; i < WaterPoints.Count; i++)
            {
                var p = WaterPoints[i];
                if (p.lastSubmergedRatio <= 0f) continue;
                sb.AppendLine(string.Format("  {0,-10} {1,10:F2} {2,8:F3} {3,12:E3} {4,12:E3} {5,12:E3}",
                    p.name, -p.lastPointVelocity.y, p.lastSubmergedRatio,
                    p.lastBuoyancy.magnitude, p.lastDrag.magnitude, p.lastSlam.magnitude));
            }
            return sb.ToString();
        }

        void UpdateGlideRatio()
        {
            Vector3 v = Rb.linearVelocity;
            float horiz = new Vector2(v.x, v.z).magnitude;
            float sink = -v.y;
            CurrentGlideRatio = sink > 0.05f ? horiz / sink : 0f;

            if (HasTouched) return;

            glidePositions.Enqueue(Rb.worldCenterOfMass);
            glideSampleTimes.Enqueue(SimTime);
            while (glideSampleTimes.Count > 2 && SimTime - glideSampleTimes.Peek() > 3f)
            { glideSampleTimes.Dequeue(); glidePositions.Dequeue(); }

            if (glidePositions.Count >= 2)
            {
                Vector3 oldest = glidePositions.Peek();
                Vector3 newest = Rb.worldCenterOfMass;
                float drop = oldest.y - newest.y;
                if (drop > 0.05f)
                    AverageGlideRatio3s = new Vector2(newest.x - oldest.x, newest.z - oldest.z).magnitude / drop;
            }
        }

        // =====================================================================
        // 공기역학
        // =====================================================================
        void ApplyAerodynamics()
        {
            float rho = Atmosphere.Density(Rb.worldCenterOfMass.y - waterLevelY);
            var t = transform;

            for (int i = 0; i < Surfaces.Count; i++)
            {
                var s = Surfaces[i];
                Vector3 worldPos = t.TransformPoint(s.localPos);
                Vector3 vWorld = Rb.GetPointVelocity(worldPos);

                // 상대풍 = 기체 속도 - 기류 속도. 난류 강도 0 이면 Sample 이 정확히 0 을 돌려주므로
                // 이 항이 없던 때와 비트 단위로 같다.
                Vector3 gustWorld = turbulence.Sample(s.localPos.x, SimTime);
                if (HasAmbientWind) vWorld -= AmbientWindWorld;
                Vector3 vBody = t.InverseTransformDirection(vWorld - gustWorld);

                float defl = DeflectionRad(s);
                Vector3 fBody = s.ComputeForceBody(vBody, rho, defl, Cd0For(s), AspectRatioFor(s), oswald);
                Vector3 fWorld = t.TransformDirection(fBody);

                Rb.AddForceAtPosition(fWorld, worldPos, ForceMode.Force);
                sectionForceAccum[(int)s.section] += fWorld;
            }

            // 기어 항력. 조건이 하나라도 빠지면 계산과 힘 호출을 모두 건너뛰어 기존 궤적이 비트 단위로 남는다.
            LastGearDragN = 0f;
            if (GearDragActive) ApplyGearDrag(rho);
        }

        /// <summary>
        /// COM 상대풍에 대해 D = 1/2 rho V^2 S dCD 를 한 번 더한다. 모멘트를 산정할 자료가 없어 COM 에 준다.
        /// 접지 뒤의 다리 상태(붕괴 포함)는 미확인이라 최초 접수 전까지만 적용한다.
        /// </summary>
        void ApplyGearDrag(float rho)
        {
            Vector3 air = Rb.linearVelocity - turbulence.Sample(0f, SimTime);
            if (HasAmbientWind) air -= AmbientWindWorld;
            float speed = air.magnitude;
            if (speed <= 0f) return;
            LastGearDragN = 0.5f * rho * speed * speed * Spec.wingAreaTotal * GearDragDeltaCd;
            Rb.AddForce(air * (-LastGearDragN / speed), ForceMode.Force);
        }

        /// <summary>
        /// 조종면 편향 속도 제한. 키 입력은 '목표 조타각' 이고, 실제 조타각은 유압 작동기의
        /// 속도 한계로 초당 일정 각도씩만 움직인다. 키를 떼면 같은 속도로 중립까지 복귀한다.
        /// </summary>
        void UpdateActuators(float dt)
        {
            ElevatorDeg = Mathf.MoveTowards(ElevatorDeg, pitchInput * elevatorAuthorityDeg, elevatorRateDegPerSec * dt);
            AileronDeg  = Mathf.MoveTowards(AileronDeg,  rollInput  * aileronAuthorityDeg,  aileronRateDegPerSec  * dt);
            float rudderTarget = yawInput * rudderAuthorityDeg;
            if (rudderTarget != 0f && Spec.rudderTravelLimitByKcas is { Length: > 0 })
            {
                float rudderLimit = Spec.RudderTravelLimitDeg(CalibratedAirspeedKnots());
                rudderTarget = Mathf.Clamp(rudderTarget, -rudderLimit, rudderLimit);
            }
            RudderDeg = Mathf.MoveTowards(RudderDeg, rudderTarget, rudderRateDegPerSec * dt);
        }

        // 이상적인 아음속 피토관 충격압을 ISA 해면 속도로 환산한다. 공력의 밀도 모델은 별도다.
        float CalibratedAirspeedKnots()
        {
            const double seaLevelTemperatureK = 288.15;
            const double lapseRateKPerM = 0.0065;
            const double tropopauseM = 11000.0;
            const double gravityOverAirGasConstant = 9.80665 / 287.05287;
            const double seaLevelSoundSpeedMps = 340.294;
            const double knotsPerMps = 3600.0 / 1852.0;

            double altitudeM = System.Math.Max(0.0, Altitude);
            double temperatureK = seaLevelTemperatureK - lapseRateKPerM * System.Math.Min(altitudeM, tropopauseM);
            double temperatureRatio = temperatureK / seaLevelTemperatureK;
            double pressureRatio = System.Math.Pow(temperatureRatio, gravityOverAirGasConstant / lapseRateKPerM);
            if (altitudeM > tropopauseM)
                pressureRatio *= System.Math.Exp(-gravityOverAirGasConstant * (altitudeM - tropopauseM) / temperatureK);

            double seaLevelMach = Airspeed / seaLevelSoundSpeedMps;
            double machSquared = seaLevelMach * seaLevelMach / temperatureRatio;
            double impactPressureRatio = pressureRatio * (System.Math.Pow(1.0 + 0.2 * machSquared, 3.5) - 1.0);
            double calibratedMachSquared = 5.0 * (System.Math.Pow(1.0 + impactPressureRatio, 2.0 / 7.0) - 1.0);
            return (float)(seaLevelSoundSpeedMps * System.Math.Sqrt(calibratedMachSquared) * knotsPerMps);
        }

        public float DeflectionRad(AeroSurface s)
        {
            switch (s.channel)
            {
                // 피치 입력은 W(-1) 기수 하강, S(+1) 기수 상승이다 (PilotInput 참조).
                case ControlChannel.Elevator:
                    return -(ElevatorDeg + elevatorTrimDeg) * tauElevator * Mathf.Deg2Rad * s.controlGain;
                // D(+1) = 우 롤 -> 우익 양력 감소 / 좌익 증가
                case ControlChannel.AileronRight:
                    return -AileronDeg * tauAileron * Mathf.Deg2Rad * s.controlGain;
                case ControlChannel.AileronLeft:
                    return +AileronDeg * tauAileron * Mathf.Deg2Rad * s.controlGain;
                // E(+1) = 우 요 -> 수직미익 양력 좌향(-X)
                case ControlChannel.Rudder:
                    return -RudderDeg * tauRudder * Mathf.Deg2Rad * s.controlGain;
                default:
                    return 0f;
            }
        }

        // =====================================================================
        // 착수 물리: 부력 / 저항 / 슬래밍
        // =====================================================================
        public bool AnySubmergedThisStep { get; private set; }
        bool wasSubmergedPrevStep;
        float buoyancyWorkThisStep;

        void ApplyWaterForces(float dt)
        {
            var t = transform;
            float sumBuoyDragY = 0f, sumSlamY = 0f;
            bool anySubmerged = false;

            // ---- 1패스: 계산만 하고 아직 적용하지 않는다 ----
            for (int i = 0; i < WaterPoints.Count; i++)
            {
                var p = WaterPoints[i];
                Vector3 worldPos = t.TransformPoint(p.localPos);
                float depth = waterLevelY - worldPos.y;

                p.lastBuoyancy = Vector3.zero;
                p.lastDrag = Vector3.zero;
                p.lastSlam = Vector3.zero;

                if (depth <= 0f) { p.lastSubmergedRatio = 0f; continue; }

                float ratio = Mathf.Clamp01(depth / Mathf.Max(1e-3f, p.height));
                p.lastSubmergedRatio = ratio;

                Vector3 vLocal = Rb.GetPointVelocity(worldPos);
                float ai = p.area * areaScale;

                // 1) 부력 = rho_w * g * V_i * submergedRatio
                Vector3 fB = Vector3.up * (rhoWater * 9.81f * p.volume * ratio);

                // 2) 저항 = 0.5 * rho_w * Cd_w * A_i * v^2, 방향 -v
                Vector3 fD = Vector3.zero;
                float speed = vLocal.magnitude;
                if (speed > 1e-4f)
                {
                    float aEff = ai;
                    if (projectDragArea)
                    {
                        Vector3 nWorld = t.TransformDirection(p.localNormal);
                        aEff = ai * Mathf.Abs(Vector3.Dot(nWorld, vLocal / speed));
                    }
                    fD = -(vLocal / speed) * (0.5f * rhoWater * waterDragCoefficient * aEff * speed * speed);
                }

                // 3) 슬래밍 = rho_w * Cm * A_i * v_n^2, v_n > 0 일 때만, 방향 +Y
                Vector3 fS = Vector3.zero;
                float vN = -vLocal.y;
                if (vN > 0f)
                    fS = Vector3.up * (rhoWater * slammingCoefficient * ai * vN * vN);

                p.lastBuoyancy = fB; p.lastDrag = fD; p.lastSlam = fS;
                p.lastPointVelocity = vLocal;
                p.lastWorldPos = worldPos;

                sumBuoyDragY += fB.y + fD.y;
                sumSlamY += fS.y;
                anySubmerged = true;
            }

            // ---- 2패스: 슬래밍 상한 ----
            // 슬래밍이 기체의 수면 법선(연직) 속도를 아래->위로 뒤집으려 하면,
            // 정확히 0 에서 멈추도록 슬래밍 항만 일괄 스케일한다.
            // 물은 접근 운동량을 흡수할 수 있을 뿐, 들어온 것보다 빠르게 반발시킬 수 없다.
            // 부력/저항은 상한 대상이 아니다.
            float slamScale = 1f;
            if (capSlamming && sumSlamY > 0f)
            {
                float vy0 = Rb.linearVelocity.y;
                if (vy0 < 0f)   // 내려오는 중일 때만 = '부호를 바꿔 위쪽이 되는' 경우
                {
                    float gY = Physics.gravity.y;
                    float vyAfter = vy0 + ((sumBuoyDragY + sumSlamY) / Rb.mass + gY) * dt;
                    if (vyAfter > 0f)
                    {
                        // vy0 + ((sumBD + s*sumSlam)/m + gY)*dt = 0  ->  s
                        float need = Rb.mass * (-vy0 / dt - gY) - sumBuoyDragY;
                        slamScale = Mathf.Clamp01(need / sumSlamY);
                        SlamCapEvents++;
                    }
                }
            }
            LastSlamScale = slamScale;

            // ---- 3패스: 적용 ----
            buoyancyWorkThisStep = 0f;
            for (int i = 0; i < WaterPoints.Count; i++)
            {
                var p = WaterPoints[i];
                if (p.lastSubmergedRatio <= 0f) continue;

                p.lastSlam *= slamScale;
                Vector3 total = p.lastBuoyancy + p.lastDrag + p.lastSlam;
                Rb.AddForceAtPosition(total, p.lastWorldPos, ForceMode.Force);
                sectionForceAccum[(int)p.section] += total;

                // 부력은 보존력(물의 위치에너지)이라 기체 역학에너지를 정당하게 올릴 수 있다.
                // 에너지 가드가 정상 부유/바운싱에 오탐하지 않도록 그 일률을 따로 적산한다.
                buoyancyWorkThisStep += Vector3.Dot(p.lastBuoyancy, p.lastPointVelocity) * dt;
            }

            AnySubmergedThisStep = anySubmerged;
        }

        // =====================================================================
        // 최적 활공 (도달원 / HUD 용)
        // =====================================================================
        // 최적 받음각과 그 때의 L/D 는 속도·고도와 무관하다. 모든 공기력이 동압 q 에
        // 비례하므로 q 가 비율에서 상쇄되기 때문이다. 따라서 무거운 탐색(이분법 트림 x 53회)은
        // 한 번만 하고, 매 프레임에는 현재 밀도/질량으로 '속도'만 다시 푼다.
        public float BestGlideAlphaDeg { get; private set; }
        public float BestGlideTrimDeg { get; private set; }
        public float BestGlideLD { get; private set; }
        public float BestGlideClEff { get; private set; }
        bool glidePolarValid;

        public void InvalidateGlidePolar() { glidePolarValid = false; }

        public void EnsureGlidePolar()
        {
            if (glidePolarValid) return;
            AeroAnalysis.BestGlidePolar(this, out float a, out float tr, out float ld, out float cl);
            BestGlideAlphaDeg = a; BestGlideTrimDeg = tr; BestGlideLD = ld; BestGlideClEff = cl;
            glidePolarValid = true;
        }

        /// <summary>현재 고도(공기밀도)와 질량에서의 최적 활공속도 [m/s]. 매 프레임 호출해도 싸다.</summary>
        public float BestGlideSpeed()
        {
            EnsureGlidePolar();
            float rho = Atmosphere.Density(Altitude);
            float gamma = -Mathf.Atan2(1f, Mathf.Max(0.01f, BestGlideLD));
            float denom = rho * wingAreaTotal * Mathf.Max(1e-4f, BestGlideClEff);
            return Mathf.Sqrt(2f * Rb.mass * 9.81f * Mathf.Cos(gamma) / denom);
        }

        /// <summary>최적 활공속도로 날았을 때의 수면 도달 반경 [m].</summary>
        public float BestGlideReach()
        {
            EnsureGlidePolar();
            return BestGlideLD * Mathf.Max(0f, Altitude);
        }

        // =====================================================================
        // 자세 / 결과
        // =====================================================================
        public float PitchDeg()
        {
            return Mathf.Asin(Mathf.Clamp(transform.forward.y, -1f, 1f)) * Mathf.Rad2Deg;
        }

        /// <summary>
        /// 피치각 증가율 [deg/s]. 바디 x 각속도는 우수좌표계에서 '기수 하강' 이 양수이므로
        /// 부호를 뒤집어 theta_dot 과 같은 방향으로 맞춘다.
        /// </summary>
        public float PitchRateDegPerSec =>
            -transform.InverseTransformDirection(Rb.angularVelocity).x * Mathf.Rad2Deg;

        /// <summary>목표 피치각을 향한 PD 자세 유지. 반환값을 pitchInput 에 넣는다.</summary>
        public float AttitudeHoldPitchInput(float thetaCmdDeg)
        {
            float e = thetaCmdDeg - PitchDeg();
            return Mathf.Clamp(attitudeHoldKp * e - attitudeHoldKd * PitchRateDegPerSec, -1f, 1f);
        }

        public float RollDeg()
        {
            Vector3 fwd = transform.forward;
            Vector3 horizRight = Vector3.Cross(Vector3.up, fwd);
            if (horizRight.sqrMagnitude < 1e-6f) return 0f;
            horizRight.Normalize();
            Vector3 horizUp = Vector3.Cross(fwd, horizRight).normalized;
            Vector3 up = transform.up;
            return Mathf.Atan2(Vector3.Dot(up, horizRight), Vector3.Dot(up, horizUp)) * Mathf.Rad2Deg;
        }

        public int BrokenCount()
        {
            int n = 0;
            for (int i = 0; i < 6; i++) if (SectionBroken[i]) n++;
            return n;
        }

        public string BrokenList()
        {
            var broken = new List<string>();
            for (int i = 0; i < 6; i++) if (SectionBroken[i]) broken.Add(SectionNames[i]);
            return broken.Count == 0 ? "없음" : string.Join(",", broken);
        }

        /// <summary>등급은 오직 힘 계산 산출물(최대 감속 G, 구간 하중 한계 초과)에서만 도출한다.</summary>
        public string Grade()
        {
            int broken = BrokenCount();
            if (broken >= 2 || MaxDecelG >= catastrophicG) return "F";
            if (broken == 1) return "D";
            if (MaxDecelG < gradeA_MaxG) return "A";
            if (MaxDecelG < gradeB_MaxG) return "B";
            if (MaxDecelG < gradeC_MaxG) return "C";
            return "D";
        }

        public string GradeDescription()
        {
            switch (Grade())
            {
                case "A": return "A  교과서적 착수";
                case "B": return "B  양호";
                case "C": return "C  거친 착수";
                case "D": return "D  구조 손상 / 한계 하중";
                default: return "F  기체 파괴";
            }
        }

        public string ResultReport()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 착수 결과 ===");
            sb.AppendLine(string.Format("최초 접수 t = {0:F2} s", ImpactTime));
            sb.AppendLine(string.Format("  피치      {0,8:F2} deg", ImpactPitchDeg));
            sb.AppendLine(string.Format("  롤        {0,8:F2} deg", ImpactRollDeg));
            sb.AppendLine(string.Format("  강하율    {0,8:F2} m/s ({1:F0} ft/min)", ImpactSinkRate, ImpactSinkRate * 196.85f));
            sb.AppendLine(string.Format("  대기속도  {0,8:F2} m/s ({1:F0} kt)", ImpactAirspeed, ImpactAirspeed * 1.94384f));
            sb.AppendLine(string.Format("최대 감속 {0:F2} G", MaxDecelG));
            sb.AppendLine("구간별 최대 하중:");
            for (int i = 0; i < 6; i++)
                sb.AppendLine(string.Format("  {0,-14} {1,10:E3} N / 한계 {2,9:E3} N {3}",
                    SectionNames[i], SectionMaxLoad[i], SectionLimit(i), SectionBroken[i] ? "  *** 파손 ***" : ""));
            sb.AppendLine("파손 구간: " + BrokenList());
            sb.AppendLine("등급: " + GradeDescription());
            return sb.ToString();
        }

        public void ResetRun()
        {
            for (int i = 0; i < 6; i++) { SectionMaxLoad[i] = 0f; SectionBroken[i] = false; }
            HasTouched = false; HasStopped = false; MaxDecelG = 0f; SimTime = 0f;
            fineStepActive = false; firstStepDone = false; lastAppliedDt = 0f;
            desiredDt = coarseFixedDelta;
            ElevatorDeg = AileronDeg = RudderDeg = 0f;
            FirstControlInputTime = -1f;
            LastSlamScale = 1f; SlamCapEvents = 0; SubstepFloorEvents = 0; MinStepUsed = float.MaxValue;
            EnergyViolations = 0; MaxEnergyViolationJ = 0f; energyDumps = 0;
            prevEnergy = 0f; prevEnergyValid = false; buoyancyWorkThisStep = 0f;
            AnySubmergedThisStep = false; wasSubmergedPrevStep = false;
            MaxAltitudeAfterTouch = 0f; ExitVerticalSpeed = 0f; EnergyAtTouch = 0f;
            lastFloorLogTime = -999f;
            ImpactPitchDeg = ImpactRollDeg = ImpactSinkRate = ImpactAirspeed = ImpactTime = 0f;
            ImpactGroundSpeed = 0f;
            glidePositions.Clear(); glideSampleTimes.Clear();
            AverageGlideRatio3s = 0f; CurrentGlideRatio = 0f;
            prevVelocity = Rb != null ? Rb.linearVelocity : Vector3.zero;
            ResetGear();
        }
    }
}
