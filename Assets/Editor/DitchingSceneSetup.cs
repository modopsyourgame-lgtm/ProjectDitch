using System.Collections.Generic;
using Ditching;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Ditching.EditorTools
{
    public static class DitchingSceneSetup
    {
        const string ScenePath = "Assets/Scenes/Ditching.unity";

        [MenuItem("Ditching/씬 만들기 (Ditching.unity)")]
        public static void Setup()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.farClipPlane = 60000f;
            cam.nearClipPlane = 0.5f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.45f, 0.6f, 0.8f);
            camGo.transform.position = new Vector3(0f, 920f, -90f);

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sunGo.transform.rotation = Quaternion.Euler(45f, 35f, 0f);

            var boot = new GameObject("DitchingBootstrap");
            boot.AddComponent<SceneBootstrap>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenePath);

            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenePath))
                list.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();

            Debug.Log("[Setup] " + ScenePath + " 생성 완료. 물리 fixedDeltaTime = " + Time.fixedDeltaTime);
        }

        const string ScenarioScenePath = "Assets/Scenes/Hudson1549.unity";

        [MenuItem("Ditching/시나리오 씬 만들기 (Hudson1549.unity)")]
        public static void SetupScenarioScene()
        {
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            var camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            var cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.45f, 0.6f, 0.8f);
            cam.farClipPlane = 80000f;
            camGo.AddComponent<Ditching.Scenario.ChaseCamera>();

            var sunGo = new GameObject("Sun");
            var sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 1.1f;
            sunGo.transform.rotation = Quaternion.Euler(50f, 30f, 0f);

            var runnerGo = new GameObject("ScenarioRunner");
            runnerGo.AddComponent<Ditching.Scenario.ScenarioRunner>();

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, ScenarioScenePath);

            var list = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            if (!list.Exists(s => s.path == ScenarioScenePath))
                list.Insert(0, new EditorBuildSettingsScene(ScenarioScenePath, true));
            EditorBuildSettings.scenes = list.ToArray();

            Debug.Log("[Setup] " + ScenarioScenePath + " 생성 완료.");
        }

        /// <summary>batchmode 컴파일 확인용.</summary>
        public static void CompileCheck()
        {
            Debug.Log("[CompileCheck] Ditching 어셈블리 로드 성공. 표면/포인트 정의 확인:");
            var go = AircraftBuilder.Build("CompileCheckAircraft");
            var ac = go.AddComponent<DitchingAircraft>();
            ac.EnsureBuilt();
            Debug.Log($"[CompileCheck] surfaces={ac.Surfaces.Count} waterPoints={ac.WaterPoints.Count} " +
                      $"com={ac.Rb.centerOfMass} inertia={ac.Rb.inertiaTensor}");
            Object.DestroyImmediate(go);
        }
    }
}
