using UnityEngine;
using UnityEngine.InputSystem;

namespace Ditching.Scenario
{
    /// <summary>
    /// 시나리오 데이터를 읽어 씬을 구성한다. 시나리오별 분기는 없다.
    /// scenarioAsset 이 비어 있으면 기본으로 1549 데이터를 쓴다.
    /// </summary>
    [DefaultExecutionOrder(-10)] // Write automatic control inputs before the aircraft physics step.
    public class ScenarioRunner : MonoBehaviour
    {
        [Tooltip("비워 두면 HudsonScenario.Create() 를 쓴다.")]
        public ScenarioAsset scenarioAsset;

        [Header("카메라")]
        public float cameraDistance = 84f;
        public float cameraHeight = 33f;
        public float cameraLookAhead = 12f;

        [Header("표시 에셋")]
        public GameObject aircraftVisual;
        public Material aircraftVisualMaterial;
        public TextAsset coastlineMesh;
        public Texture2D overviewMap;

        public ScenarioDefinition Definition { get; private set; }
        public DitchingAircraft Aircraft { get; private set; }
        public TerrainField Terrain { get; private set; }
        public LandingJudge Judge { get; private set; }
        public ChaseCamera Chase { get; private set; }
        public DubinsMarginTracker Margins { get; private set; }
        public AttitudeIndicator Attitude { get; private set; }
        public ScenarioFlightAlerts FlightAlerts { get; private set; }
        internal string AutomaticApproachMessage { get; private set; }
        internal RunwayEnergyStatus AutomaticApproachStatus => runwayGuidance?.Status ?? RunwayEnergyStatus.NotRequested;

        PilotInput pilotInput;
        GlideAutopilot automaticPilot;
        RunwayEnergyGuidance runwayGuidance;
        float automaticRunwayHeading;

        [Header("Dubins 여유 표시 (표시 전용, 판정 무관)")]
        [Tooltip("전체 재계산 주기 [s]. 근거는 검증 T30 의 실측 비용에 있다.")]
        public float dubinsUpdateIntervalSec = 0.5f;
        [Tooltip("수면 후보의 목표점 격자 간격 [m]. 검증은 250 m 를 쓰고 실행 중에는 더 성기게 쓴다.")]
        public float dubinsWaterGridStepM = 500f;

        void Start()
        {
            Physics.gravity = new Vector3(0f, -9.81f, 0f);
            Time.fixedDeltaTime = 0.02f;

            Definition = scenarioAsset != null ? scenarioAsset.definition.CopyForFlight() : HudsonScenario.Create();

            BuildTerrain();
            SpawnAircraft();
            BuildCamera();
            BuildLight();
            LogGeometry();
        }

        void BuildTerrain()
        {
            var go = new GameObject("Terrain");
            go.transform.SetParent(transform, false);
            Terrain = go.AddComponent<TerrainField>();
            Terrain.Build(Definition, coastlineAsset: coastlineMesh);
        }

        void BuildLight()
        {
            if (FindFirstObjectByType<Light>() != null) return;
            var lgo = new GameObject("Sun");
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.1f;
            lgo.transform.rotation = Quaternion.Euler(50f, 30f, 0f);
        }

        public void SpawnAircraft()
        {
            CancelAutomaticApproach();
            if (Aircraft != null) Destroy(Aircraft.gameObject);

            var go = AircraftBuilder.Build("Aircraft", Definition.AircraftOrDefault);
            InstallAircraftVisual(go.transform);
            Aircraft = go.AddComponent<DitchingAircraft>();
            pilotInput = go.AddComponent<PilotInput>();
            // 하단 조작키 안내는 ScenarioHud 가 이 씬의 실제 바인딩으로 그린다.
            // DitchingHud 의 것은 T(자동테스트)를 포함하는데 이 씬에는 T 가 없다.
            go.AddComponent<DitchingHud>().showKeyHints = false;

            Judge = go.AddComponent<LandingJudge>();
            Judge.terrain = Terrain;
            FlightAlerts = go.AddComponent<ScenarioFlightAlerts>();
            FlightAlerts.terrain = Terrain;

            var ringGo = new GameObject("GlideRing");
            ringGo.AddComponent<LineRenderer>();
            ringGo.AddComponent<GlideRing>().aircraft = Aircraft;

            var markGo = new GameObject("GroundMarker");
            var gm = markGo.AddComponent<GroundMarker>();
            gm.aircraft = Aircraft; gm.terrain = Terrain;

            var trackGo = new GameObject("DubinsMarginTracker");
            Margins = trackGo.AddComponent<DubinsMarginTracker>();
            Margins.aircraft = Aircraft; Margins.terrain = Terrain;
            Margins.updateIntervalSec = dubinsUpdateIntervalSec;
            Margins.waterGridStepM = dubinsWaterGridStepM;

            var aiGo = new GameObject("AttitudeIndicator");
            Attitude = aiGo.AddComponent<AttitudeIndicator>();
            Attitude.aircraft = Aircraft;

            var hudGo = new GameObject("ScenarioHud");
            var shud = hudGo.AddComponent<ScenarioHud>();
            shud.aircraft = Aircraft; shud.terrain = Terrain; shud.judge = Judge;
            shud.margins = Margins;
            shud.flightAlerts = FlightAlerts;
            shud.overviewMap = overviewMap;
            shud.runner = this;

            ResetToStart();
        }

        void InstallAircraftVisual(Transform aircraftRoot)
        {
            if (aircraftVisual == null || aircraftVisual.GetComponentInChildren<MeshRenderer>() == null ||
                aircraftVisual.GetComponentInChildren<Collider>(true) != null ||
                aircraftVisual.GetComponentInChildren<Rigidbody>(true) != null)
                return;

            foreach (var renderer in aircraftRoot.GetComponentsInChildren<MeshRenderer>())
                renderer.enabled = false;

            var visual = Instantiate(aircraftVisual, aircraftRoot, false);
            visual.name = "AircraftVisual";
            if (aircraftVisualMaterial != null)
                foreach (var renderer in visual.GetComponentsInChildren<MeshRenderer>())
                    renderer.sharedMaterial = aircraftVisualMaterial;
        }

        public void ResetToStart()
        {
            CancelAutomaticApproach();
            AutomaticApproachMessage = null;
            var ac = Aircraft;
            ac.EnsureBuilt();
            ac.enabled = true;
            ac.Rb.isKinematic = false;

            ac.transform.SetPositionAndRotation(Definition.StartPositionWorld, Definition.StartRotation);
            ac.AmbientWindWorld = Definition.ActiveWindWorld;
            ac.Rb.linearVelocity = Definition.StartVelocityWorld;
            ac.Rb.angularVelocity = Vector3.zero;
            ac.turbulence.intensity = Definition.weather.turbulenceMps;
            Physics.SyncTransforms();
            ac.ResetRun();
            ac.ConfigureGear(Definition.landingGear);
            Judge?.ResetJudge();
            FlightAlerts?.ResetFlight();
            Time.fixedDeltaTime = 0.02f;

            // 무동력 활공 트림
            ac.EnsureGlidePolar();
            ac.elevatorTrimDeg = ac.BestGlideTrimDeg;

            Chase?.SnapToTarget();

            Debug.Log($"[Scenario] {Definition.displayName}  시작 {Definition.startClockTime}  " +
                      $"고도 {Definition.startAltitudeM} m, 속도 {Definition.startAirspeedMps} m/s, " +
                      $"방위 {Definition.startHeadingDeg} deg");
            foreach (var f in Definition.failures)
                Debug.Log($"[Scenario] 고장 : {f.kind} @ t = {f.timeSeconds:F1} s (무추력 모델이므로 시작부터 적용)");
        }

        public void SelectWindAndRestart(WindMode mode)
        {
            Definition.SelectedWind = Definition.weather.HasWind(mode) ? mode : WindMode.Off;
            ResetToStart();
            Margins?.Invalidate();
        }

        internal bool TryStartAutomaticApproach()
        {
            if (Aircraft == null || Aircraft.HasTouched || runwayGuidance != null) return false;

            float bestSpeed = Aircraft.BestGlideSpeed();
            float bestLD = Aircraft.BestGlideLD;
            float energy = DubinsReachability.EnergyHeight(Aircraft.Altitude, Aircraft.Airspeed, bestSpeed);
            Vector2 position = WindKinematics.Horizontal(Aircraft.Rb.worldCenterOfMass);
            var autopilot = new GlideAutopilot(Aircraft);
            DubinsMargin bestGoal = default;
            TerrainPolygon runway = null;
            foreach (var site in Definition.LandingSites)
            {
                if (!RunwayEnergyGuidance.Supports(site, Aircraft)) continue;
                var goal = DubinsReachability.BestPlanningBank(Definition, site, position, autopilot.AirTrackDeg,
                    energy, bestLD, bestSpeed, out float bank);
                if (!goal.valid || !(goal.marginM > 0f) || (runway != null && goal.marginM <= bestGoal.marginM)) continue;
                runway = site;
                bestGoal = goal;
                autopilot.maxBankDeg = bank;
            }

            runwayGuidance = runway == null ? null : RunwayEnergyGuidance.Create(Definition, Terrain, runway, bestGoal, Aircraft);
            if (runwayGuidance == null)
            {
                AutomaticApproachMessage = Aircraft.HasAmbientWind ? "무풍에서 자동 접근 가능" : "자동 접근 가능한 활주로 없음";
                return false;
            }

            automaticPilot = autopilot;
            automaticRunwayHeading = bestGoal.goalHeadingDeg;
            pilotInput.enabled = false;
            AutomaticApproachMessage = $"자동 접근 · {runway.displayName}";
            return true;
        }

        internal void CancelAutomaticApproach()
        {
            if (runwayGuidance == null) return;
            runwayGuidance = null;
            automaticPilot = null;
            if (pilotInput != null) pilotInput.enabled = true;
            if (Aircraft != null) Aircraft.pitchInput = Aircraft.rollInput = Aircraft.yawInput = 0f;
            AutomaticApproachMessage = null;
        }

        /// <summary>G 키의 동작. 접수 전에만 기어 명령을 뒤집는다.</summary>
        internal void ToggleGearCommand()
        {
            if (Aircraft == null || Aircraft.HasTouched) return;
            Aircraft.CommandGear(!Aircraft.GearCommandDown);
        }

        void OnDisable() => CancelAutomaticApproach();

        void FixedUpdate()
        {
            if (runwayGuidance == null || !Aircraft.enabled) return;
            if (Aircraft.HasTouched)
            {
                CancelAutomaticApproach();
                return;
            }
            if (runwayGuidance.SteerApproach(automaticPilot, Aircraft, automaticRunwayHeading, true, out _)) return;
            CancelAutomaticApproach();
            AutomaticApproachMessage = "자동 접근 종료 · 수동 조종";
        }

        void BuildCamera()
        {
            var camGo = Camera.main != null ? Camera.main.gameObject : new GameObject("MainCamera");
            camGo.tag = "MainCamera";
            if (camGo.GetComponent<Camera>() == null) camGo.AddComponent<Camera>();
            if (FindFirstObjectByType<AudioListener>() == null) camGo.AddComponent<AudioListener>();
            var c = camGo.GetComponent<Camera>();
            c.clearFlags = CameraClearFlags.SolidColor;
            c.backgroundColor = new Color(0.45f, 0.6f, 0.8f);

            Chase = camGo.GetComponent<ChaseCamera>();
            if (Chase == null) Chase = camGo.AddComponent<ChaseCamera>();
            Chase.target = Aircraft.transform;
            Chase.aircraft = Aircraft;
            Chase.distance = cameraDistance;
            Chase.height = cameraHeight;
            Chase.lookAheadM = cameraLookAhead;
            // farClip 은 시나리오 규모에 따라 다르므로 시나리오 데이터가 정한다 (허드슨 80 km, 김리 250 km).
            Chase.farClip = Definition.palette.cameraFarClipM;
            Chase.SnapToTarget();
        }

        /// <summary>시작 지점에서 각 후보지까지의 직선거리와 필요 활공비를 로그로 남긴다.</summary>
        void LogGeometry()
        {
            Aircraft.EnsureGlidePolar();
            float bestLD = Aircraft.BestGlideLD;
            Vector3 start = Definition.StartPositionWorld;
            float alt = Definition.startAltitudeM;

            Debug.Log($"[Scenario] 최적 L/D {bestLD:F2}, 도달 가능 거리 {bestLD * alt / 1000f:F2} km");
            foreach (var site in Definition.LandingSites)
            {
                float d = TerrainField.DistanceToSite(start, site);
                float need = d / alt;
                Debug.Log($"[Scenario]   {site.displayName,-16} 거리 {d / 1000f,6:F2} km, " +
                          $"필요 L/D {need,6:F2}  -> {(need <= bestLD ? "도달 가능" : "도달 불가")}");
            }
        }

        void LateUpdate()
        {
            // R 은 비행 중에도 결과 화면에서도 동작한다. 결과가 뜬 뒤에도 이 LateUpdate 는
            // 계속 돌기 때문이다(시간을 멈추지 않는다 — 아래 판단 참조).
            //
            // 왜 결과 화면에서 화면을 멈추지 않는가 :
            //   접수 순간에는 등급이 확정되지 않는다. 기체가 물 위에서 감속하는 동안
            //   구간 하중이 계속 갱신되고, DitchingAircraft 는 5 m/s 미만이 되어야
            //   HasStopped 를 세운다. Time.timeScale = 0 으로 멈추면 FixedUpdate 가 서서
            //   기체가 영원히 감속을 끝내지 못하고 등급이 잠정 상태로 굳는다.
            //   그래서 결과 패널을 띄운 채로 물리를 계속 돌리고,
            //   패널이 '감속 중 / 정지 완료' 를 스스로 갱신하게 했다.
            var kb = Keyboard.current;
            if (kb == null) return;
            if (kb.bKey.wasPressedThisFrame && Definition.weather.HasWind(WindMode.Primary))
            {
                WindMode next = Definition.SelectedWind switch
                {
                    WindMode.Off => WindMode.Primary,
                    WindMode.Primary when Definition.weather.HasWind(WindMode.Secondary) => WindMode.Secondary,
                    _ => WindMode.Off
                };
                SelectWindAndRestart(next);
                return;
            }
            if (kb.rKey.wasPressedThisFrame)
            {
                ResetToStart();
                return;
            }
            if (runwayGuidance != null && (kb.pKey.wasPressedThisFrame || kb.wKey.isPressed || kb.sKey.isPressed ||
                kb.aKey.isPressed || kb.dKey.isPressed || kb.qKey.isPressed || kb.eKey.isPressed))
                CancelAutomaticApproach();
            else if (kb.pKey.wasPressedThisFrame)
                TryStartAutomaticApproach();
            if (FlightAlerts == null || Aircraft.HasTouched) return;
            if (kb.gKey.wasPressedThisFrame) ToggleGearCommand();
            if (kb.fKey.wasPressedThisFrame) FlightAlerts.LandingFlaps = !FlightAlerts.LandingFlaps;
        }
    }
}
