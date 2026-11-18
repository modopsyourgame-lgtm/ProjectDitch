using UnityEngine;
using UnityEngine.InputSystem;

namespace Ditching
{
    /// <summary>
    /// 씬에 필요한 것 전부를 코드로 만든다. 수면(y=0) 평면 하나 외에 아무것도 없다.
    /// 수면에는 콜라이더를 붙이지 않는다 — 붙이면 PhysX 강체 충돌이 부력/슬래밍을 덮어쓴다.
    /// </summary>
    public class SceneBootstrap : MonoBehaviour
    {
        [Header("시작 조건")]
        public float startAltitude = 900f;
        public float startAirspeed = 100f;

        [Header("옵션")]
        public bool autoTrimAtStart = true;
        public bool spawnChaseCamera = true;

        public DitchingAircraft Aircraft { get; private set; }
        GameObject water;
        Transform cam;

        void Start()
        {
            Physics.gravity = new Vector3(0f, -9.81f, 0f);
            Time.fixedDeltaTime = 0.02f;

            BuildWater();
            SpawnAircraft();
            if (spawnChaseCamera) BuildCamera();
            BuildLight();
        }

        void BuildWater()
        {
            water = GameObject.CreatePrimitive(PrimitiveType.Quad);
            water.name = "Water";
            Destroy(water.GetComponent<Collider>());   // 콜라이더 금지
            water.transform.position = Vector3.zero;
            water.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
            water.transform.localScale = new Vector3(200000f, 200000f, 1f);
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh != null)
                water.GetComponent<MeshRenderer>().sharedMaterial =
                    new Material(sh) { color = new Color(0.05f, 0.18f, 0.32f) };
        }

        void BuildLight()
        {
            if (FindFirstObjectByType<Light>() != null) return;
            var lgo = new GameObject("Sun");
            var l = lgo.AddComponent<Light>();
            l.type = LightType.Directional;
            l.intensity = 1.1f;
            lgo.transform.rotation = Quaternion.Euler(45f, 35f, 0f);
        }

        public void SpawnAircraft()
        {
            if (Aircraft != null) Destroy(Aircraft.gameObject);

            var go = AircraftBuilder.Build("Aircraft");   // spec 없음 = A320
            Aircraft = go.AddComponent<DitchingAircraft>();
            go.AddComponent<PilotInput>();
            go.AddComponent<DitchingHud>();

            var ringGo = new GameObject("GlideRing");
            ringGo.AddComponent<LineRenderer>();
            var ring = ringGo.AddComponent<GlideRing>();
            ring.aircraft = Aircraft;

            ResetToStart();
        }

        public void ResetToStart()
        {
            var ac = Aircraft;
            ac.EnsureBuilt();
            var rb = ac.Rb;

            ac.transform.SetPositionAndRotation(new Vector3(0f, startAltitude, 0f), Quaternion.identity);
            rb.linearVelocity = new Vector3(0f, 0f, startAirspeed);   // 수평, 무추력
            rb.angularVelocity = Vector3.zero;
            ac.ResetRun();
            Time.fixedDeltaTime = 0.02f;

            if (autoTrimAtStart)
            {
                float alpha = AeroAnalysis.FindBestGlideAlpha(ac, startAirspeed, startAltitude,
                                                              out float trim, out float bestLD);
                ac.elevatorTrimDeg = trim;
                Debug.Log(string.Format(
                    "[Trim] 최적 활공 alpha = {0:F2} deg,  엘리베이터 트림 = {1:F2} deg,  정적 L/D = {2:F2}",
                    alpha, trim, bestLD));
            }

            Debug.Log(string.Format("[Start] 고도 {0} m, 대기속도 {1} m/s, 수평, 무추력. 질량 {2} kg",
                startAltitude, startAirspeed, rb.mass));
            Debug.Log(string.Format("[Inertia] CoM(local) = {0}, 관성텐서 = {1} (박스 조합에서 자동 계산)",
                rb.centerOfMass, rb.inertiaTensor));
        }

        void BuildCamera()
        {
            var camGo = Camera.main != null ? Camera.main.gameObject : new GameObject("MainCamera");
            if (camGo.GetComponent<Camera>() == null) camGo.AddComponent<Camera>();
            camGo.tag = "MainCamera";
            var c = camGo.GetComponent<Camera>();
            c.farClipPlane = 60000f;
            c.nearClipPlane = 0.5f;
            c.backgroundColor = new Color(0.45f, 0.6f, 0.8f);
            cam = camGo.transform;
        }

        void LateUpdate()
        {
            var kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.rKey.wasPressedThisFrame) ResetToStart();
                if (kb.tKey.wasPressedThisFrame)
                {
                    var runner = FindFirstObjectByType<AutoTestRunner>();
                    if (runner == null) runner = new GameObject("AutoTestRunner").AddComponent<AutoTestRunner>();
                    runner.RunAll();
                }
            }

            if (cam != null && Aircraft != null)
            {
                Vector3 target = Aircraft.Rb.worldCenterOfMass;
                Vector3 back = -Aircraft.transform.forward * 90f + Vector3.up * 25f;
                cam.position = Vector3.Lerp(cam.position, target + back, 0.08f);
                cam.rotation = Quaternion.Slerp(cam.rotation,
                    Quaternion.LookRotation(target - cam.position, Vector3.up), 0.12f);
            }
        }
    }
}
