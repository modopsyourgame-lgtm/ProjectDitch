using System.Text;
using UnityEngine;
using Ditching.Scenario;

namespace Ditching
{
    public class RunResult
    {
        public bool touched, stopped, diverged;
        public float impactPitch, impactRoll, impactSink, impactSpeed, impactTime;
        public float impactGroundSpeed;
        public float maxG;
        public float[] sectionMax = new float[6];
        public bool[] sectionBroken = new bool[6];
        public string broken = "없음";
        public string grade = "-";
        public float simTime;
        public int stepSwitches;
        public int steps;
        public float energyAtTouch, energyEnd, maxAltAfterTouch, maxEnergyViolationJ, minStepUsed, exitVy;
        public int energyViolations, slamCapEvents, substepFloorEvents;

        public bool EnergyOk => energyEnd < energyAtTouch;
        public bool NoRebound => maxAltAfterTouch < 5f;
    }

    /// <summary>
    /// Physics.Simulate 로 PhysX 를 직접 구동하는 헤드리스 하네스.
    /// 실시간에 묶이지 않으므로 900 m 활공도 즉시 돌린다. 결정론 확인에도 그대로 쓴다.
    /// </summary>
    public static class DitchSimHarness
    {
        // 하네스가 만드는 모든 기체에 적용되는 섭동 설정. 테스트가 명시적으로 세팅한다.
        // 기본값은 '완전 대칭 / 난류 없음' 이라 이 기능이 없던 때와 비트 단위로 동일하다.
        public static int Seed = 1337;
        public static float ToleranceDeg = 0f;
        public static float Turbulence = 0f;
        public static int TurbulenceSeed = 4242;

        /// <summary>
        /// 생성/재배치 직후 Physics.SyncTransforms() 를 부를지. 정상 동작에는 항상 true 여야 한다.
        /// false 는 '동기화 누락 버그가 있던 시절' 을 그대로 재현하기 위한 회귀 비교 전용 스위치다.
        /// (Physics.autoSyncTransforms 가 기본 false 라, 동기화를 빼면 첫 스텝이 낡은 PhysX pose 로 계산된다.)
        /// </summary>
        public static bool SyncOnCreate = true;

        /// <summary>회귀에서 두 수정의 효과를 분리하기 위한 스위치. 정상 동작은 둘 다 true.</summary>
        public static bool CapSlamming = true;
        public static bool AdaptiveSubstep = true;

        /// <summary>
        /// [10-a] 항력 장부 정리 이전의 극선(전기체 CD0 를 미익에도 또 매김)을 재현하는 회귀 비교 전용 스위치.
        /// 정상 동작은 항상 false. PolarModeScope / GoldenValues.Measure(PolarMode.Legacy) 가 잠시 켜고 되돌린다.
        /// </summary>
        public static bool LegacyPerSurfaceCd0 = false;

        /// <summary>
        /// BL-004 : 미익 유도항력에 미익 자기 기하 AR 을 쓸지. 출고 기본값은 DitchingAircraft.tailOwnAspectRatio 의 기본값과 같다.
        /// (해당 기본값이 곧 '출고 극선' 의 정의다. 재기준화 비교 전용으로 하네스에서 바꾼다.)
        /// </summary>
        public static bool TailOwnAspectRatio = DitchingAircraft.DefaultTailOwnAspectRatio;

        /// <summary>
        /// 극선 모드. 재기준화 비교에서 세 극선을 같은 코드로 재현하기 위한 것.
        ///   Legacy     : [10-a] 이전 — 전기체 CD0 를 미익에도 이중 계상, 미익 유도항력은 날개 AR.
        ///   LedgerOnly : [10-a] 장부 정리 후, BL-004 전 — CD0 1회 계상, 미익 유도항력은 날개 AR.
        ///   Shipped    : 출고 — 두 스위치가 DitchingAircraft 기본값과 같은 상태.
        /// </summary>
        public enum PolarMode { Shipped, LedgerOnly, Legacy }

        public static PolarMode CurrentPolarMode =>
            LegacyPerSurfaceCd0 ? PolarMode.Legacy
            : TailOwnAspectRatio == DitchingAircraft.DefaultTailOwnAspectRatio ? PolarMode.Shipped
            : PolarMode.LedgerOnly;

        public static void SetPolarMode(PolarMode m)
        {
            LegacyPerSurfaceCd0 = m == PolarMode.Legacy;
            TailOwnAspectRatio = m == PolarMode.Shipped ? DitchingAircraft.DefaultTailOwnAspectRatio
                               : m == PolarMode.LedgerOnly ? false : false;
        }

        public static string PolarModeLabel(PolarMode m)
            => m == PolarMode.Legacy ? "이전 (미익 CD0 이중 계상)"
             : m == PolarMode.LedgerOnly ? "장부 정리 후 (미익 유도항력 날개 AR)"
             : "출고";

        /// <summary>극선 모드를 잠시 바꾸고 원래대로 되돌리는 스코프.</summary>
        public struct PolarModeScope : System.IDisposable
        {
            bool prevLegacy, prevOwn;
            public static PolarModeScope Begin(PolarMode m)
            {
                var s = new PolarModeScope { prevLegacy = LegacyPerSurfaceCd0, prevOwn = TailOwnAspectRatio };
                SetPolarMode(m);
                return s;
            }
            public void Dispose() { LegacyPerSurfaceCd0 = prevLegacy; TailOwnAspectRatio = prevOwn; }
        }

        /// <summary>
        /// 극한 진입 시나리오. 대기속도(전체 속도)와 강하율(연직 성분)을 따로 지정한다.
        /// 강하율 > 대기속도 인 조합은 물리적으로 불가능하므로 null 을 돌려준다.
        /// 조종 입력·트림 모두 0 — 이 표는 착수 물리만 본다.
        /// </summary>
        public static DitchingAircraft CreateExtremeApproach(float pitchDeg, float rollDeg,
                                                             float airspeed, float sinkRate,
                                                             float clearance)
        {
            if (sinkRate > airspeed) return null;
            float horiz = Mathf.Sqrt(Mathf.Max(0f, airspeed * airspeed - sinkRate * sinkRate));
            Quaternion rot = Quaternion.Euler(-pitchDeg, 0f, -rollDeg);
            var ac = Create(new Vector3(0f, 400f, 0f), rot, new Vector3(0f, -sinkRate, horiz));

            float low = ac.LowestPointAltitude();
            ac.transform.position += Vector3.up * (clearance - low);
            if (SyncOnCreate) Physics.SyncTransforms();

            ac.elevatorTrimDeg = 0f;
            ac.pitchInput = ac.rollInput = ac.yawInput = 0f;
            ac.ResetRun();
            return ac;
        }

        public static void SetPerturbation(int seed, float toleranceDeg, float turbulence, int turbSeed = 4242)
        {
            Seed = seed; ToleranceDeg = toleranceDeg; Turbulence = turbulence; TurbulenceSeed = turbSeed;
        }

        /// <summary>spec 을 주지 않으면 A320 이다. 기존 호출부는 전부 이 경로라 결과가 바뀌지 않는다.</summary>
        public static DitchingAircraft Create(Vector3 pos, Quaternion rot, Vector3 velocity, bool verbose = false)
            => Create(pos, rot, velocity, null, verbose);

        /// <summary>
        /// 지정한 기체 제원으로 만든다. spec == null 이면 A320.
        /// AircraftBuilder.Build(name) 이 곧 Build(name, A320Spec.Create()) 이므로
        /// null 을 넘기는 경로는 spec 인자가 없던 때와 같은 객체를 만든다.
        /// </summary>
        public static DitchingAircraft Create(Vector3 pos, Quaternion rot, Vector3 velocity,
                                              AircraftSpec spec, bool verbose = false)
        {
            var go = AircraftBuilder.Build("HarnessAircraft", spec);   // spec 없음 = A320
            go.transform.SetPositionAndRotation(pos, rot);
            var ac = go.AddComponent<DitchingAircraft>();
            ac.externallyDriven = true;
            ac.verboseStepLog = verbose;
            ac.manufacturingSeed = Seed;
            ac.manufacturingToleranceDeg = ToleranceDeg;
            ac.turbulence.intensity = Turbulence;
            ac.turbulence.seed = TurbulenceSeed;
            ac.capSlamming = CapSlamming;
            ac.adaptiveSubstep = AdaptiveSubstep;
            ac.legacyPerSurfaceCd0 = LegacyPerSurfaceCd0;
            ac.tailOwnAspectRatio = TailOwnAspectRatio;
            ac.EnsureBuilt();
            ac.ApplyManufacturingTolerance();   // Awake 이후에 씨앗을 넣었으므로 다시 적용
            ac.Rb.linearVelocity = velocity;
            ac.Rb.angularVelocity = Vector3.zero;
            // Physics.autoSyncTransforms 는 기본 false 다. transform 을 코드로 옮겨도
            // 다음 Simulate() 전까지 Rigidbody 의 PhysX pose 가 갱신되지 않아
            // worldCenterOfMass(= Altitude) 가 0 을 돌려준다. 첫 스텝 전에 상태를 읽으려면 필수.
            if (SyncOnCreate) Physics.SyncTransforms();
            ac.ResetRun();
            return ac;
        }

        public static DitchingAircraft CreateScenario(ScenarioDefinition scenario)
        {
            var aircraft = Create(scenario.StartPositionWorld, scenario.StartRotation, scenario.StartVelocityWorld,
                scenario.AircraftOrDefault);
            aircraft.AmbientWindWorld = scenario.ActiveWindWorld;
            aircraft.turbulence.intensity = scenario.weather.turbulenceMps;
            aircraft.ConfigureGear(scenario.landingGear);
            return aircraft;
        }

        public static void Destroy(DitchingAircraft ac)
        {
            if (ac != null) Object.DestroyImmediate(ac.gameObject);
        }

        /// <summary>한 스텝. Tick(힘) -> Physics.Simulate -> PostStep(집계).</summary>
        public static bool Step(DitchingAircraft ac, RunResult r)
        {
            if (ac.UpdateFixedDeltaTime()) r.stepSwitches++;
            float dt = ac.DesiredFixedDelta;
            ac.Tick(dt);
            Physics.Simulate(dt);
            ac.PostStep(dt);
            r.steps++;

            Vector3 v = ac.Rb.linearVelocity;
            if (float.IsNaN(v.x) || v.magnitude > 2000f) { r.diverged = true; return false; }
            return true;
        }

        /// <summary>
        /// 정지 후에도 extraAfterStop 만큼 더 돌린다. 그래야 500Hz -> 50Hz 복귀 전환이 실제로 일어난다.
        /// </summary>
        public static RunResult Run(DitchingAircraft ac, float maxSimTime, float extraAfterStop = 1f)
        {
            var r = new RunResult();
            float stopTime = -1f;
            while (ac.SimTime < maxSimTime)
            {
                if (!Step(ac, r)) break;
                if (ac.HasStopped)
                {
                    if (stopTime < 0f) stopTime = ac.SimTime;
                    if (ac.SimTime - stopTime >= extraAfterStop) break;
                }
            }
            Collect(ac, r);
            return r;
        }

        public static void Collect(DitchingAircraft ac, RunResult r)
        {
            r.touched = ac.HasTouched;
            r.stopped = ac.HasStopped;
            r.impactPitch = ac.ImpactPitchDeg;
            r.impactRoll = ac.ImpactRollDeg;
            r.impactSink = ac.ImpactSinkRate;
            r.impactSpeed = ac.ImpactAirspeed;
            r.impactGroundSpeed = ac.ImpactGroundSpeed;
            r.impactTime = ac.ImpactTime;
            r.maxG = ac.MaxDecelG;
            for (int i = 0; i < 6; i++) { r.sectionMax[i] = ac.SectionMaxLoad[i]; r.sectionBroken[i] = ac.SectionBroken[i]; }
            r.broken = ac.BrokenList();
            r.grade = ac.Grade();
            r.simTime = ac.SimTime;
            r.energyAtTouch = ac.EnergyAtTouch;
            r.energyEnd = ac.MechanicalEnergy();
            r.maxAltAfterTouch = ac.MaxAltitudeAfterTouch;
            r.exitVy = ac.ExitVerticalSpeed;
            r.energyViolations = ac.EnergyViolations;
            r.maxEnergyViolationJ = ac.MaxEnergyViolationJ;
            r.slamCapEvents = ac.SlamCapEvents;
            r.substepFloorEvents = ac.SubstepFloorEvents;
            r.minStepUsed = ac.MinStepUsed;
        }

        // ================= 물리 모드 스코프 =================
        public struct ScriptedPhysicsScope : System.IDisposable
        {
            SimulationMode prev;
            float prevFixedDelta;
            public static ScriptedPhysicsScope Begin()
            {
                var s = new ScriptedPhysicsScope
                {
                    prev = Physics.simulationMode,
                    prevFixedDelta = Time.fixedDeltaTime
                };
                Physics.simulationMode = SimulationMode.Script;
                Physics.gravity = new Vector3(0f, -9.81f, 0f);
                return s;
            }
            public void Dispose()
            {
                Physics.simulationMode = prev;
                Time.fixedDeltaTime = prevFixedDelta;
            }
        }

        // ================= 시나리오 =================

        /// <summary>초기 조건: 고도 900 m, 대기속도 100 m/s, 수평, 무추력. 최적 활공 트림 적용.</summary>
        public static DitchingAircraft CreateGlider(float altitude, float airspeed, bool applyTrim,
                                                    out float trimDeg, out float bestAlphaDeg, out float staticLD,
                                                    bool verbose = false)
        {
            var ac = Create(new Vector3(0f, altitude, 0f), Quaternion.identity,
                            new Vector3(0f, 0f, airspeed), verbose);
            bestAlphaDeg = AeroAnalysis.FindBestGlideAlpha(ac, airspeed, altitude, out trimDeg, out staticLD);
            if (applyTrim) ac.elevatorTrimDeg = trimDeg;
            else { trimDeg = 0f; ac.elevatorTrimDeg = 0f; }
            return ac;
        }

        /// <summary>
        /// 힘/모멘트 평형을 실제로 풀어 정상 활공 상태로 스폰한다.
        ///   모멘트 평형 -> 엘리베이터 트림,  L = W cos(gamma),  D = W sin|gamma|,  tan|gamma| = 1/(L/D)
        /// 스펙의 시작 조건(수평 100 m/s)은 평형이 아니어서 큰 푸고이드를 유발하므로,
        /// 활공비 '실측' 에는 이 평형 진입을 쓴다.
        /// </summary>
        public static DitchingAircraft CreateEquilibriumGlider(float altitude,
            out float alphaDeg, out float trimDeg, out float staticLD,
            out float speed, out float gammaDeg, bool verbose = false)
            => CreateEquilibriumGlider(altitude, null, out alphaDeg, out trimDeg, out staticLD,
                                       out speed, out gammaDeg, verbose);

        /// <summary>지정한 기체 제원으로 평형 활공 진입. spec == null 이면 A320 (기존 경로와 동일).</summary>
        public static DitchingAircraft CreateEquilibriumGlider(float altitude, AircraftSpec spec,
            out float alphaDeg, out float trimDeg, out float staticLD,
            out float speed, out float gammaDeg, bool verbose = false)
        {
            var probe = Create(new Vector3(0f, altitude, 0f), Quaternion.identity, Vector3.zero, spec);
            const float vRef = 100f;
            alphaDeg = AeroAnalysis.FindBestGlideAlpha(probe, vRef, altitude, out trimDeg, out staticLD);
            AeroAnalysis.LiftDragAtAlpha(probe, alphaDeg, vRef, altitude, trimDeg,
                                         out float liftRef, out _, out _);
            float mass = probe.Rb.mass;
            Destroy(probe);

            float g = -Mathf.Atan2(1f, staticLD);
            gammaDeg = g * Mathf.Rad2Deg;
            float needed = mass * 9.81f * Mathf.Cos(g);
            speed = vRef * Mathf.Sqrt(Mathf.Max(0.01f, needed / Mathf.Max(1f, liftRef)));

            float pitchDeg = alphaDeg + gammaDeg;
            var ac = Create(new Vector3(0f, altitude, 0f), Quaternion.Euler(-pitchDeg, 0f, 0f),
                            new Vector3(0f, Mathf.Sin(g), Mathf.Cos(g)) * speed, spec, verbose);
            ac.elevatorTrimDeg = trimDeg;
            return ac;
        }

        /// <summary>
        /// 착수 시나리오: 지정 피치/롤 자세, 지정 비행경로각으로 낙하시켜 수면에 부딪히게 한다.
        /// 엘리베이터는 해당 받음각에서 피칭 모멘트가 0 이 되는 값으로 '유지'만 하고
        /// 그 외 동적 조종 입력은 전혀 없다.
        /// </summary>
        /// <param name="clearance">
        /// 스폰 시 기체 최저점과 수면 사이 거리[m]. 자유낙하 시간을 짧게 유지해
        /// '지시한 자세 = 실제 접수 자세' 가 되도록 한다. 진입 강하율도 조합 간 동일하게 유지되어
        /// 피치/롤만이 독립 변수가 된다.
        /// </param>
        public static DitchingAircraft CreateDitchApproach(float pitchDeg, float rollDeg,
                                                           float clearance, float airspeed, float gammaDeg,
                                                           bool verbose = false)
        {
            Quaternion rot = Quaternion.Euler(-pitchDeg, 0f, -rollDeg); // Unity X 오일러: 양수 = 기수 하강
            float g = gammaDeg * Mathf.Deg2Rad;
            Vector3 vel = new Vector3(0f, Mathf.Sin(g), Mathf.Cos(g)) * airspeed;

            var ac = Create(new Vector3(0f, 200f, 0f), rot, vel, verbose);

            // 자세를 잡은 뒤, 기체 최저점이 정확히 clearance 만큼 뜨도록 수직 이동
            float low = ac.LowestPointAltitude();
            ac.transform.position += Vector3.up * (clearance - low);
            if (SyncOnCreate) Physics.SyncTransforms();

            float alphaDeg = pitchDeg - gammaDeg;
            ac.elevatorTrimDeg = AeroAnalysis.SolveTrimElevator(ac, alphaDeg, airspeed, clearance);
            ac.pitchInput = ac.rollInput = ac.yawInput = 0f;   // 조종 입력 없음
            ac.ResetRun();
            return ac;
        }

        public static string FormatResultRow(string label, RunResult r)
        {
            return string.Format(
                "{0,-12} {1,7:F2} {2,7:F2} {3,7:F2} {4,7:F1} {5,8:F2} {6,9:E2} {7,9:E2} {8,9:E2} {9,9:E2} {10,9:E2} {11,9:E2}  {12,-3} {13}",
                label, r.impactPitch, r.impactRoll, r.impactSink, r.impactSpeed, r.maxG,
                r.sectionMax[0], r.sectionMax[1], r.sectionMax[2], r.sectionMax[3], r.sectionMax[4], r.sectionMax[5],
                r.grade, r.broken);
        }

        public static string ResultTableHeader()
        {
            var sb = new StringBuilder();
            sb.AppendLine(string.Format(
                "{0,-12} {1,7} {2,7} {3,7} {4,7} {5,8} {6,9} {7,9} {8,9} {9,9} {10,9} {11,9}  {12,-3} {13}",
                "조합", "피치", "롤", "강하율", "속도", "최대G",
                "기수", "전방동체", "중앙동체", "후방+꼬리", "좌날개", "우날개", "등급", "파손구간"));
            sb.AppendLine(new string('-', 150));
            return sb.ToString();
        }
    }
}
