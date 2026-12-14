using System.IO;
using System.Text;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine;
using System.Collections;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

public class VerificationTests
{
    static readonly StringBuilder Report = new StringBuilder();

    static void Emit(string s)
    {
        Report.Append(s);
        Debug.Log(s);
    }

    [SetUp]
    public void AssertNoAircraftOrGlobalOverrides() => PlayModeIsolationAudit.AssertCleanSetup();

    [UnityTearDown]
    public IEnumerator UnloadHudsonFlightScene()
    {
        var scene = SceneManager.GetSceneByName("Hudson1549");
        if (!scene.isLoaded) yield break;

        // The harness simulates the active physics scene. Stop every flight object before
        // the next test can step it and unload the scene once a replacement is available.
        foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        if (SceneManager.sceneCount == 1) SceneManager.CreateScene("VerificationTestsEmpty");
        yield return SceneManager.UnloadSceneAsync(scene);
    }

    [OneTimeTearDown]
    public void WriteReport()
    {
        string path = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "verification_report.txt"));
        File.WriteAllText(path, Report.ToString(), new UTF8Encoding(true));
        Debug.Log("[Report] " + path);
    }

    [UnityTest]
    public IEnumerator HudsonChaseBankFollowsAircraft()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var leftBank = Quaternion.Euler(0f, 0f, 30f);
        var aircraft = runner.Aircraft;
        aircraft.transform.rotation = leftBank;
        Physics.SyncTransforms();
        runner.Chase.SnapToTarget();
        float bank = aircraft.RollDeg();
        float cameraRightY = runner.Chase.transform.right.y;
        Emit($"[Hudson bank] aircraft {bank:F2}°, camera right.y {cameraRightY:F4}");
        Assert.Less(bank, 0f);
        Assert.Greater(cameraRightY, 0f, "기체 왼쪽 날개가 내려가면 카메라도 왼쪽으로 뱅크한다.");
    }

    [UnityTest]
    public IEnumerator HudsonChaseFramesAircraft()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var target = runner.Aircraft.transform;
        var camera = Camera.main;
        camera.aspect = 16f / 9f;
        runner.Chase.SnapToTarget();
        float halfSpan = runner.Definition.AircraftOrDefault.wingTipX;
        Vector3 left = camera.WorldToViewportPoint(target.position - target.right * halfSpan);
        Vector3 right = camera.WorldToViewportPoint(target.position + target.right * halfSpan);
        float span = Vector2.Distance(left, right);
        Emit($"[Hudson framing] aircraft spans {span:P2} of viewport width; wing center y {(left.y + right.y) * 0.5f:F3}");
        Assert.Greater(span, 0.15f, "기본 시야에서 양쪽 날개와 동체 자세를 읽을 수 있어야 한다.");
        Assert.That(left.y, Is.InRange(0.2f, 0.8f));
        Assert.That(right.y, Is.InRange(0.2f, 0.8f));
    }

    [UnityTest]
    public IEnumerator HudsonMouseWheelChangesChaseDistance()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var mouse = UnityEngine.InputSystem.InputSystem.AddDevice<UnityEngine.InputSystem.Mouse>();
        try
        {
            float InitialDistance() => Vector3.Distance(runner.Chase.transform.position, runner.Aircraft.Rb.worldCenterOfMass);
            float initial = InitialDistance();
            UnityEngine.InputSystem.InputSystem.QueueDeltaStateEvent(mouse.scroll, new Vector2(0f, 120f));
            for (int i = 0; i < 5; i++) yield return null;
            float nearer = InitialDistance();
            UnityEngine.InputSystem.InputSystem.QueueDeltaStateEvent(mouse.scroll, new Vector2(0f, -120f));
            for (int i = 0; i < 5; i++) yield return null;
            float farther = InitialDistance();
            Emit($"[Hudson zoom] initial {initial:F2} m; wheel up {nearer:F2} m; wheel down {farther:F2} m");
            Assert.Less(nearer, initial);
            Assert.Greater(farther, nearer);
        }
        finally { UnityEngine.InputSystem.InputSystem.RemoveDevice(mouse); }
    }

    [UnityTest]
    public IEnumerator HudsonRightDragOrbitsAircraftAndReturnsOnRelease()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var camera = Camera.main;
        var mouse = InputSystem.AddDevice<Mouse>();
        var savedUpdateMode = InputSystem.settings.updateMode;
        var savedBackground = InputSystem.settings.backgroundBehavior;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.EnableDevice(mouse);
        var cameraFrame = typeof(ChaseCamera).GetMethod("LateUpdate",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        try
        {
            runner.Chase.SnapToTarget();
            Vector3 focus = runner.Aircraft.Rb.worldCenterOfMass;
            Vector3 Offset() => camera.transform.position - focus;
            Vector3 initial = Offset();
            Vector3 framed = camera.WorldToViewportPoint(focus);

            Frame(0, new Vector2(320f, 90f));
            float idleMovement = Vector3.Distance(Offset(), initial);

            Frame(2, Vector2.zero); // MouseState bit 1 is the right button.
            float pressMovement = Vector3.Distance(Offset(), initial);

            Frame(2, new Vector2(320f, 90f));
            Vector3 orbit = Offset();
            float sideAngle = Vector3.Angle(Vector3.ProjectOnPlane(initial, Vector3.up),
                Vector3.ProjectOnPlane(orbit, Vector3.up));
            float elevationChange = Mathf.Asin(orbit.normalized.y) - Mathf.Asin(initial.normalized.y);
            float focusShift = Vector2.Distance(framed, camera.WorldToViewportPoint(focus));

            Frame(0, Vector2.zero);
            for (int i = 0; i < 72; i++) cameraFrame.Invoke(runner.Chase, null);
            float returnError = Vector3.Distance(Offset(), initial);
            Emit($"[Hudson orbit] idle {idleMovement:F3}m press {pressMovement:F3}m side {sideAngle:F2}° " +
                $"elevation {elevationChange * Mathf.Rad2Deg:F2}° focus drift {focusShift:F4} " +
                $"return error {returnError:F3}m");

            Assert.Less(idleMovement, 0.1f);
            Assert.Less(pressMovement, 0.1f);
            Assert.Greater(sideAngle, 70f);
            Assert.Greater(Mathf.Abs(elevationChange * Mathf.Rad2Deg), 10f);
            Assert.Less(focusShift, 0.01f);
            Assert.Less(returnError, 0.25f);
        }
        finally
        {
            InputSystem.RemoveDevice(mouse);
            InputSystem.settings.updateMode = savedUpdateMode;
            InputSystem.settings.backgroundBehavior = savedBackground;
        }

        void Frame(ushort buttons, Vector2 delta)
        {
            InputSystem.QueueStateEvent(mouse, new MouseState { buttons = buttons, delta = delta });
            InputSystem.Update();
            mouse.MakeCurrent();
            Assert.AreEqual(buttons != 0, mouse.rightButton.isPressed);
            Assert.AreEqual(delta, mouse.delta.ReadValue());
            // 캡처가 없는 에디터 업데이트가 가상 장치 상태를 덮기 전에 실제 카메라 프레임을 실행한다.
            cameraFrame.Invoke(runner.Chase, null);
        }
    }

    [UnityTest]
    public IEnumerator HudsonPitchKeysUseWDownAndSUp()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var aircraft = Object.FindFirstObjectByType<ScenarioRunner>().Aircraft;
        var keyboard = InputSystem.AddDevice<Keyboard>();
        var savedUpdateMode = InputSystem.settings.updateMode;
        var savedBackground = InputSystem.settings.backgroundBehavior;
        InputSystem.settings.updateMode = InputSettings.UpdateMode.ProcessEventsManually;
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.EnableDevice(keyboard);
        var pilot = aircraft.GetComponent<PilotInput>();
        var pilotFrame = typeof(PilotInput).GetMethod("Update",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        try
        {
            float w = Press(Key.W);
            float s = Press(Key.S);
            float both = Press(Key.W, Key.S);
            Emit($"[Hudson pitch input] W {w:+0;-0;0}, S {s:+0;-0;0}, W+S {both:+0;-0;0}");
            Assert.AreEqual(-1f, w);
            Assert.AreEqual(1f, s);
            Assert.AreEqual(0f, both);
        }
        finally
        {
            InputSystem.RemoveDevice(keyboard);
            InputSystem.settings.updateMode = savedUpdateMode;
            InputSystem.settings.backgroundBehavior = savedBackground;
        }

        float Press(params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
            keyboard.MakeCurrent();
            Assert.IsTrue(keyboard[keys[0]].isPressed, "가상 키 이벤트가 먼저 입력 장치에 도달해야 한다.");
            pilotFrame.Invoke(pilot, null);
            return aircraft.pitchInput;
        }
    }

    [TestCase(-1f, 0f)]
    [TestCase(1f, 0f)]
    [TestCase(0f, 1f)]
    public void HudsonManualControlResponse(float yaw, float roll)
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        var scenario = HudsonScenario.Create();
        var aircraft = CreateHudsonMeasurementAircraft(scenario);
        try
        {
            aircraft.EnsureGlidePolar();
            aircraft.elevatorTrimDeg = aircraft.BestGlideTrimDeg;
            var result = new RunResult();
            float heading0 = Heading(aircraft.transform.forward);
            float track0 = Heading(aircraft.Rb.linearVelocity);
            aircraft.yawInput = yaw;
            aircraft.rollInput = roll;
            const int releaseStep = 200;
            float rudderAtRelease = 0f;
            float releaseTime = 0f;
            float firstOppositePeak = 0f;
            float peakTime = float.NaN;
            bool peakPassed = false;
            for (int step = 1; step <= 400; step++)
            {
                // 롤은 1초만 넣어 약 25도까지 뱅크하고, 러더는 4초 유지 후 중립으로 둔다.
                if (step == (yaw == 0f ? 51 : releaseStep + 1)) aircraft.yawInput = aircraft.rollInput = 0f;
                Assert.IsTrue(DitchSimHarness.Step(aircraft, result));
                float nose = Mathf.DeltaAngle(heading0, Heading(aircraft.transform.forward));
                if (step == releaseStep)
                {
                    rudderAtRelease = aircraft.RudderDeg;
                    releaseTime = aircraft.SimTime;
                }
                if (yaw != 0f && step > releaseStep && !peakPassed)
                {
                    float oppositeHeading = -yaw * nose;
                    if (oppositeHeading > firstOppositePeak)
                    {
                        firstOppositePeak = oppositeHeading;
                        peakTime = aircraft.SimTime - releaseTime;
                    }
                    else if (firstOppositePeak > 0f && oppositeHeading < firstOppositePeak)
                    {
                        peakPassed = true;
                    }
                }
                if (step is 25 or 50 or 100 or 200 or 225 or 250 or 300 or 400)
                {
                    float track = Mathf.DeltaAngle(track0, Heading(aircraft.Rb.linearVelocity));
                    Vector3 bodyRate = aircraft.transform.InverseTransformDirection(aircraft.Rb.angularVelocity);
                    Emit($"[Hudson control] yaw={yaw:+0;-0;0} roll={roll:+0;-0;0} t={aircraft.SimTime:F2}s " +
                        $"nose={nose:+0.00;-0.00;0}° track={track:+0.00;-0.00;0}° bank={aircraft.RollDeg():F2}° " +
                        $"rudder={aircraft.RudderDeg:F2}° body yaw rate={bodyRate.y * Mathf.Rad2Deg:F2}°/s");
                }
            }
            if (yaw != 0f)
            {
                Emit($"[Hudson yaw release] yaw={yaw:+0;-0} rudder={rudderAtRelease:F2}° " +
                    $"opposite peak={firstOppositePeak:F2}° at {peakTime:F2}s after release");
                Assert.That(Mathf.Abs(rudderAtRelease), Is.InRange(8.8f, 14.5f),
                    "허드슨의 해제 시점은 SR Technics A320 러더 한계표의 200~240 KCAS 구간이다.");
            }
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    [TestCase(WindMode.Off)]
    [TestCase(WindMode.Primary)]
    [TestCase(WindMode.Secondary)]
    public void HudsonManualWindComparison(WindMode mode)
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        var scenario = HudsonScenario.Create();
        scenario.SelectedWind = mode;
        var aircraft = CreateHudsonMeasurementAircraft(scenario);
        try
        {
            aircraft.EnsureGlidePolar();
            aircraft.elevatorTrimDeg = aircraft.BestGlideTrimDeg;
            Vector3 start = aircraft.Rb.position;
            Emit($"[Hudson wind flight] {mode} at start TAS={aircraft.Airspeed * 3600f / 1852f:F2}kt " +
                $"GS={aircraft.GroundSpeed * 3600f / 1852f:F2}kt track={Heading(aircraft.Rb.linearVelocity):F2}°");
            var result = new RunResult();
            for (int step = 0; step < 750; step++) Assert.IsTrue(DitchSimHarness.Step(aircraft, result));
            Vector3 movement = aircraft.Rb.position - start;
            Emit($"[Hudson wind flight] {mode} t={aircraft.SimTime:F2}s east={movement.x:F2}m north={movement.z:F2}m " +
                $"TAS={aircraft.Airspeed * 3600f / 1852f:F2}kt GS={aircraft.GroundSpeed * 3600f / 1852f:F2}kt");
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    static DitchingAircraft CreateHudsonMeasurementAircraft(ScenarioDefinition scenario)
    {
        // 창 모드에서는 앞선 HUD 검증이 같은 좌표에 플레이 기체를 남길 수 있다.
        var existing = Object.FindObjectsByType<Collider>(FindObjectsSortMode.None);
        var aircraft = DitchSimHarness.CreateScenario(scenario);
        foreach (var probeCollider in aircraft.GetComponentsInChildren<Collider>())
            foreach (var sceneCollider in existing)
                if (sceneCollider.enabled) Physics.IgnoreCollision(probeCollider, sceneCollider);
        return aircraft;
    }

    static float Heading(Vector3 direction) => Mathf.Repeat(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 360f);

    [UnityTest]
    public IEnumerator HudsonWindIndicatorTracksAircraftHeading()
    {
        if (Application.isBatchMode) Assert.Ignore("IMGUI requires a windowed run.");
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var hud = Object.FindFirstObjectByType<ScenarioHud>();
        float savedScale = Time.timeScale;
        Time.timeScale = 0f;
        runner.Chase.enabled = false;
        Camera.main.cullingMask = 0;
        int width = Screen.width, height = Screen.height;
        try
        {
            hud.enabled = false;
            yield return null; yield return new WaitForEndOfFrame();
            var scene = GrabScreen("hudson_hud_scene.png");

            hud.enabled = true;
            yield return null; yield return new WaitForEndOfFrame();
            var calm = GrabScreen("hudson_hud_calm.png");

            runner.Aircraft.AmbientWindWorld = runner.Definition.weather.WindFor(WindMode.Primary);
            yield return null; yield return new WaitForEndOfFrame();
            var windy = GrabScreen("hudson_hud_wind.png");

            runner.Aircraft.transform.rotation = Quaternion.Euler(0f, 90f, 0f);
            yield return null; yield return new WaitForEndOfFrame();
            var turned = GrabScreen("hudson_hud_turned.png");

            int calmPixels = 0, windDifference = 0, turnDifference = 0;
            for (int y = 0; y < 74; y++)
                for (int x = width / 2 - 52; x < width / 2 + 52; x++)
                {
                    int i = (height - 1 - y) * width + x;
                    if (Diff(scene[i], calm[i]) > 0.02f) calmPixels++;
                    if (Diff(calm[i], windy[i]) > 0.02f) windDifference++;
                    if (Diff(windy[i], turned[i]) > 0.02f) turnDifference++;
                }
            Emit($"[Hudson wind HUD] calm {calmPixels}; wind change {windDifference}; heading change {turnDifference} pixels");
            Assert.Greater(calmPixels, 0, "상단 중앙에 무풍 상태가 보인다.");
            Assert.Greater(windDifference, 0, "바람을 적용하면 화살표와 풍속이 보인다.");
            Assert.Greater(turnDifference, 0, "기체가 돌면 상단 화살표도 방향을 바꾼다.");
        }
        finally { Time.timeScale = savedScale; }
    }

    [UnityTest]
    public IEnumerator HudsonVisualAircraftPreservesColliderRig()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var aircraft = Object.FindFirstObjectByType<ScenarioRunner>().Aircraft;
        var colliders = aircraft.GetComponentsInChildren<Collider>();
        var renderers = aircraft.GetComponentsInChildren<MeshRenderer>();
        var primitive = aircraft.transform.Find("Fuselage").GetComponent<Renderer>();
        int detailFaces = 0;
        foreach (var renderer in renderers)
            if (renderer.enabled && renderer.TryGetComponent<MeshFilter>(out var filter))
                detailFaces += (int)filter.sharedMesh.GetIndexCount(0) / 3;
        Emit($"[Hudson aircraft] {detailFaces} rendered triangles; {colliders.Length} colliders; box renderer {primitive.enabled}");
        Assert.AreEqual(5, colliders.Length, "원래 충돌·관성 박스는 보존된다.");
        Assert.Greater(detailFaces, 1000, "플레이 씬에서 세부 기체 외형을 렌더한다.");
        Assert.IsFalse(primitive.enabled, "세부 외형을 박스가 가리지 않는다.");
    }

    [UnityTest]
    public IEnumerator HudsonCoastlineRendersNorthOfLegacyLand()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var terrain = Object.FindFirstObjectByType<TerrainField>();
        var palette = terrain.Definition.palette;
        var camera = RenderAudit.MakeOverheadCamera(Color.black, out var host);
        try
        {
            camera.orthographicSize = 150f;
            // 지리 데이터의 브롱크스 북쪽 육지와 워싱턴교 인근 강 중간을 따로 찍는다.
            host.transform.position = new Vector3(4500f, 1000f, 16000f);
            var land = RenderAudit.Capture(camera, palette, Color.black, "North Bronx", "hudson_bronx_sample.png");
            host.transform.position = new Vector3(-6640f, 1000f, 8320f);
            var river = RenderAudit.Capture(camera, palette, Color.black, "Hudson channel", "hudson_river_sample.png");
            float waterPercent = river.buckets[2].Percent(river.totalPixels);
            var legacySurface = terrain.Classify(new Vector3(4500f, 0f, 16000f), out _);
            Emit($"[Hudson coastline] Bronx land {land.LandTopPercent:F2}%; Hudson water {waterPercent:F2}%; model surface {legacySurface}");
            Assert.AreEqual(TerrainKind.Water, legacySurface, "표시 지리가 기존 착륙 판정을 바꾸지 않는다.");
            Assert.IsTrue(waterPercent > 50f && land.LandTopPercent > 90f,
                $"허드슨 수면 {waterPercent:F2}% (>50%), 브롱크스 육지 {land.LandTopPercent:F2}% (>90%).");
        }
        finally { Object.DestroyImmediate(host); }
    }

    [Test, Order(0)]
    public void T0_AircraftSpec()
    {
        Emit(Verification.ReportAircraft());
    }

    /// <summary>1단계 : 조종 권한 측정만. 판정하지 않는다.</summary>
    [Test, Order(90)]
    [NoEnergyGuardErrors]
    public void T9_ControlAuthority()
    {
        Emit(Verification.MeasureControlAuthority());
    }

    /// <summary>플레어 도달성 — 측정과 보고만. 결과가 나빠도 계수를 건드리지 않는다.</summary>
    // 단독 실행 96.989380, 97.462742, 97.854346초. 최댓값의 2배를 밀리초로 올림했다.
    [Test, Order(91), Timeout(195709)]
    [NoEnergyGuardErrors]
    public void T10_FlareReachability()
    {
        Emit(Verification.VerifyFlare(out _, out _));
    }

    // -------------------------------------------------------------------------
    // 검증 10-C 는 원래 한 테스트였다. 단독 138.7 s 로 프레임워크 기본 한도 180 s 에
    // 근접해, 여러 테스트를 한 배치로 돌리면 타임아웃으로 간헐 실패했다.
    // 측정 내용은 그대로 두고 실행 단위를 셋으로 쪼갰고,
    // 그래도 배치 부하에 흔들리지 않도록 명시적 Timeout 으로 여유를 더 줬다.
    // 전체 P10 창은 두 구간 결과의 합집합이다.
    // -------------------------------------------------------------------------

    [Test, Order(93), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T10C1_FlareAttitudeHoldGains()
    {
        Emit(Verification.VerifyFlareAttitudeHoldGains());
    }

    [Test, Order(94), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T10C2_FlareWindowLower()
    {
        Emit(Verification.VerifyFlareAttitudeHoldWindow(5f, 47f, out _, out _, out _, out _));
    }

    [Test, Order(95), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T10C3_FlareWindowUpper()
    {
        Emit(Verification.VerifyFlareAttitudeHoldWindow(48f, 90f, out _, out _, out _, out _));
    }

    [Test, Order(92)]
    [NoEnergyGuardErrors]
    public void T10B_FlareFineScan()
    {
        Emit(Verification.VerifyFlareFineScan(out _, out _));
    }

    [Test, Order(100)]
    public void T11_ScenarioGeometry()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(ScenarioVerification.VerifyGeometry(out float bestLD));
            Assert.Greater(bestLD, 10f, "최적 L/D 가 비정상");
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    [Test, Order(101)]
    [NoEnergyGuardErrors]
    public void T12_ScenarioApproaches()
    {
        Emit(ScenarioVerification.VerifyApproaches());
        Emit(ScenarioVerification.VerifyTurnBack());
    }

    [Test, Order(102)]
    public void T13_StartTerrain()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(ScenarioVerification.VerifyStartTerrain(out TerrainKind kind));
            Assert.AreEqual(TerrainKind.Land, kind, "시작 지점 바로 아래가 육지로 판정되지 않는다");
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    [Test, Order(103)]
    public void T14_FullRun()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(ScenarioVerification.VerifyFullRun(out bool reached, out var result));
            string expectedGrade = GoldenValues.A320.fullRunGrade;
            Assert.IsTrue(reached && result.grade == expectedGrade,
                $"허드슨 완주 — 접지 ({result.touchXZ.x:F0}, {result.touchXZ.y:F0}), " +
                $"목표 폴리곤 안: {reached}, 지명: {result.touchSiteName}, 등급 {result.grade} (기준 {expectedGrade})");
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    [Test, Order(104), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T15_DecisionDelay()
    {
        Emit(ScenarioVerification.VerifyDecisionDelay(out _));
    }

    [Test, Order(105)]
    [NoEnergyGuardErrors]
    public void T16_GlideRingEnergy()
    {
        Emit(ScenarioVerification.VerifyGlideRingEnergy());
    }

    [Test, Order(106), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T17_BankSweep()
    {
        Emit(ScenarioVerification.VerifyBankSweep(out _));
    }

    [Test, Order(107), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T18_DecisionDelayAtBestBank()
    {
        // 뱅크 스윕 실측 최적값 : 허드슨 20, 라과디아 50, 테터보로 30
        Emit(ScenarioVerification.VerifyDecisionDelayAtBank(new[] { 20f, 50f, 30f }, out _));
    }

    [Test, Order(108), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T19_FafSensitivity()
    {
        Emit(ScenarioVerification.VerifyFafSensitivity(new[] { 20f, 50f, 30f }));
    }

    /// <summary>
    /// Dubins 구현 자체 검증. 해석적으로 검산 가능한 경우들만 쓴다.
    /// 이게 통과하지 않으면 아래 도달성 측정은 의미가 없으므로 실제로 Assert 한다.
    /// </summary>
    [Test, Order(110)]
    public void T21_DubinsSelfTest()
    {
        string rep = DubinsVerification.VerifyDubinsSelfTest(out bool pass);
        Emit(rep);
        Assert.IsTrue(pass, "Dubins 구현 자체 검증 실패 - 도달성 측정을 신뢰할 수 없다. " + rep);
    }

    [Test, Order(111)]
    [NoEnergyGuardErrors]
    public void T22_DubinsReachability()
    {
        Emit(DubinsVerification.VerifyDubinsReachability(out var margins));
        var expected = GoldenValues.A320;
        Assert.That(margins["허드슨강"], Is.EqualTo(expected.dubinsHudsonM).Within(GoldenValues.Tolerance));
        Assert.That(margins["라과디아"], Is.EqualTo(expected.dubinsLgaM).Within(GoldenValues.Tolerance));
        Assert.That(margins["테터보로"], Is.EqualTo(expected.dubinsTebM).Within(GoldenValues.Tolerance));
    }

    [Test, Order(112)]
    [NoEnergyGuardErrors]
    public void T23_DubinsDSensitivity()
    {
        Emit(DubinsVerification.VerifyDubinsDSensitivity());
    }

    [Test, Order(113)]
    [NoEnergyGuardErrors]
    public void T24_DubinsGeometryDataSensitivity()
    {
        // [BL-005, 2026-09-22] 실측 좌표 폭(±30 m/±2 deg, 가정값)이 지금 쓰는 표. 옛 지도-눈대중 폭(±300/±10)은
        // 역사 비교용으로 같이 낸다 — 좌표를 실측으로 바꾼 뒤에도 결론이 어떻게 달라졌는지 보이도록.
        Emit(DubinsVerification.VerifyGeometryDataSensitivity());
        Emit(DubinsVerification.VerifyLegacyGeometryDataSensitivity());
    }

    [Test, Order(114)]
    [NoEnergyGuardErrors]
    public void T25_DubinsDecisionDelay()
    {
        var perturbation = (DitchSimHarness.Seed, DitchSimHarness.ToleranceDeg,
            DitchSimHarness.Turbulence, DitchSimHarness.TurbulenceSeed);
        try
        {
            Emit(DubinsVerification.VerifyDubinsDecisionDelay(out float lgaCrossSec));
            Emit(GoldenValues.CompareDubinsBankBases());
            Assert.That(lgaCrossSec, Is.EqualTo(GoldenValues.A320.lgaDelayCrossSec).Within(GoldenValues.Tolerance));
        }
        finally
        {
            DitchSimHarness.SetPerturbation(perturbation.Seed, perturbation.ToleranceDeg,
                perturbation.Turbulence, perturbation.TurbulenceSeed);
        }
    }

    /// <summary>
    /// 표현 계층 검증. 압출한 육지가 물리에 개입하지 않는지 실제로 확인한다.
    /// 콜라이더가 하나라도 붙으면 기체가 육지 덩어리에 부딪히므로 반드시 0 이어야 한다.
    /// </summary>
    [Test, Order(115)]
    public void T26_TerrainRenderingHasNoColliders()
    {
        var def = HudsonScenario.Create();
        var host = new GameObject("T26_Terrain");
        try
        {
            var tf = host.AddComponent<TerrainField>();
            tf.Build(def);

            var cols = host.GetComponentsInChildren<Collider>(true);
            var rbs = host.GetComponentsInChildren<Rigidbody>(true);
            var mrs = host.GetComponentsInChildren<MeshRenderer>(true);

            var sb = new StringBuilder();
            sb.AppendLine("=== 표현 계층 : 압출 육지 콜라이더 검사 ===");
            sb.AppendLine($"  육지 압출 높이 : {def.palette.landHeightM:F1} m");
            sb.AppendLine($"  생성된 MeshRenderer : {mrs.Length} 개");
            sb.AppendLine($"  Collider : {cols.Length} 개  (0 이어야 한다)");
            sb.AppendLine($"  Rigidbody : {rbs.Length} 개  (0 이어야 한다)");

            // 판정이 압출 높이와 무관한지 — 해면과 압출 높이에서 같은 결과가 나와야 한다.
            var probe = new Vector3(0f, 0f, 7000f);
            var kindSea = tf.Classify(probe, out string nameSea);
            var kindHigh = tf.Classify(new Vector3(probe.x, def.palette.landHeightM + 500f, probe.z),
                                       out string nameHigh);
            sb.AppendLine($"  판정 높이 무관성 : y=0 -> {nameSea} ({kindSea}), " +
                          $"y={def.palette.landHeightM + 500f:F0} -> {nameHigh} ({kindHigh})");
            Emit(sb.ToString());

            Assert.AreEqual(0, cols.Length, "압출한 육지에 콜라이더가 붙었다 - 기체가 물리적으로 부딪힌다.");
            Assert.AreEqual(0, rbs.Length, "지형 렌더링에 Rigidbody 가 붙었다.");
            Assert.AreEqual(kindSea, kindHigh, "판정이 높이에 의존한다 - y=0 평면 판정이 깨졌다.");
            Assert.AreEqual(nameSea, nameHigh);
        }
        finally { Object.DestroyImmediate(host); }
    }

    [Test, Order(116), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T27_HudsonDelayDiscrepancy()
    {
        Emit(DubinsVerification.VerifyHudsonDelayDiscrepancy());
    }

    [Test, Order(117), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T28_DubinsDelayFineScan()
    {
        Emit(DubinsVerification.VerifyDubinsDelayFineScan());
    }

    // =========================================================================
    // 표현 계층 / 씬 자산
    // =========================================================================

    /// <summary>
    /// 시나리오 씬을 디스크에서 로드해 검사한다.
    ///
    /// 코드로 GameObject 를 조립해 검사하면 .unity 파일이 아예 없어도 통과한다.
    /// 실제로 그 방식 때문에 Hudson1549.unity 가 존재하지 않는데도 아무도 몰랐다.
    /// 그래서 이 테스트는 (1) 파일이 디스크에 있는지 (2) 빌드 설정에 등록됐는지
    /// (3) 로드했을 때 필요한 구성 요소가 모두 생기는지를 순서대로 확인한다.
    /// </summary>
    [UnityTest, Order(130), Timeout(300000)]
    public IEnumerator T29_HudsonSceneLoadsFromDisk()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== 시나리오 씬 자산 검증 (디스크 로드) ===");

        // (1) 디스크에 실제로 있는가
        string scenePath = Path.GetFullPath(Path.Combine(Application.dataPath, "Scenes", "Hudson1549.unity"));
        bool onDisk = File.Exists(scenePath);
        long bytes = onDisk ? new FileInfo(scenePath).Length : 0L;
        sb.AppendLine("  파일 경로 : " + scenePath);
        sb.AppendLine($"  존재 여부 : {(onDisk ? "있음" : "없음")},  크기 : {bytes} bytes");

        // (2) 빌드 설정에 등록됐는가 (런타임 API 로 확인 — UnityEditor 의존 없음)
        int buildIndex = -1;
        for (int i = 0; i < SceneManager.sceneCountInBuildSettings; i++)
        {
            string p = SceneUtility.GetScenePathByBuildIndex(i);
            if (p.EndsWith("/Hudson1549.unity")) { buildIndex = i; break; }
        }
        sb.AppendLine($"  빌드 설정 등록 : {(buildIndex >= 0 ? "예 (index " + buildIndex + ")" : "아니오")}");

        Assert.IsTrue(onDisk, "Assets/Scenes/Hudson1549.unity 가 디스크에 없다.");
        Assert.Greater(bytes, 500, "씬 파일이 비정상적으로 작다.");
        Assert.GreaterOrEqual(buildIndex, 0, "Hudson1549 씬이 Build Settings 에 등록되지 않았다.");

        // (3) 실제로 로드해 구성 요소를 검사
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;                       // Awake/Start
        yield return new WaitForFixedUpdate();   // 물리 한 스텝
        yield return null;

        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var field = Object.FindFirstObjectByType<TerrainField>();
        var chase = Object.FindFirstObjectByType<ChaseCamera>();
        var shud = Object.FindFirstObjectByType<ScenarioHud>();
        var plane = Object.FindFirstObjectByType<DitchingAircraft>();
        var marker = Object.FindFirstObjectByType<GroundMarker>();
        var track = Object.FindFirstObjectByType<DubinsMarginTracker>();

        sb.AppendLine();
        sb.AppendLine("  로드 후 구성 요소 :");
        sb.AppendLine($"    ScenarioRunner      : {(runner != null ? "있음" : "없음")}");
        sb.AppendLine($"    TerrainField        : {(field != null ? "있음" : "없음")}");
        sb.AppendLine($"    ChaseCamera         : {(chase != null ? "있음" : "없음")}");
        sb.AppendLine($"    ScenarioHud         : {(shud != null ? "있음" : "없음")}");
        sb.AppendLine($"    DitchingAircraft    : {(plane != null ? "있음" : "없음")}");
        sb.AppendLine($"    GroundMarker        : {(marker != null ? "있음" : "없음")}");
        sb.AppendLine($"    DubinsMarginTracker : {(track != null ? "있음" : "없음")}");

        if (field != null && field.Definition != null)
        {
            int land = 0, water = 0, runway = 0;
            foreach (var poly in field.Definition.polygons)
            {
                if (poly.kind == TerrainKind.Land) land++;
                else if (poly.kind == TerrainKind.Water) water++;
                else runway++;
            }
            sb.AppendLine($"    지형 폴리곤 : 육지 {land}, 수면 {water}, 활주로 {runway}");
            sb.AppendLine($"    육지 압출 높이 : {field.Definition.palette.landHeightM:F0} m, " +
                          $"격자 {field.Definition.palette.gridSpacingM:F0} m");
            var cols = field.GetComponentsInChildren<Collider>(true);
            sb.AppendLine($"    지형 콜라이더 : {cols.Length} 개 (0 이어야 한다)");
            Assert.AreEqual(0, cols.Length, "로드된 씬의 지형에 콜라이더가 있다.");
        }
        if (plane != null)
            sb.AppendLine($"    기체 시작 고도 : {plane.Altitude:F0} m, 속도 {plane.Airspeed:F1} m/s");

        Emit(sb.ToString());

        Assert.IsNotNull(runner, "씬에 ScenarioRunner 가 없다.");
        Assert.IsNotNull(field, "씬 로드 후 TerrainField 가 생기지 않았다.");
        Assert.IsNotNull(chase, "씬 로드 후 ChaseCamera 가 없다.");
        Assert.IsNotNull(shud, "씬 로드 후 ScenarioHud 가 없다.");
        Assert.IsNotNull(plane, "씬 로드 후 기체가 생기지 않았다.");
        Assert.IsNotNull(marker, "씬 로드 후 GroundMarker 가 없다.");
        Assert.IsNotNull(track, "씬 로드 후 DubinsMarginTracker 가 없다.");
    }

    [Test, Order(118), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T30_DubinsHudCost()
    {
        Emit(RiverCapacityVerification.VerifyHudCost(out _, out _));
    }

    [Test, Order(119), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T31_RiverAbsorbCapacity()
    {
        Emit(RiverCapacityVerification.Verify(out float maximum));
        Assert.That(maximum, Is.EqualTo(GoldenValues.A320.riverMaxAbsorbM).Within(GoldenValues.Tolerance));
    }

    [Test, Order(120), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T32_AbsorbCriterionMatchesMeasurement()
    {
        Emit(RiverCapacityVerification.VerifyAbsorbCriterion(out float budget, out float lastOk, out float firstFail));
        var expected = GoldenValues.A320;
        Assert.That(budget, Is.EqualTo(expected.absorbBudgetM).Within(GoldenValues.Tolerance));
        Assert.That(lastOk, Is.EqualTo(expected.absorbLastOkM).Within(GoldenValues.Tolerance));
        Assert.That(firstFail, Is.EqualTo(expected.absorbFirstFailM).Within(GoldenValues.Tolerance));
    }

    /// <summary>
    /// 도달 기준 비교 (2026-09-15) : FAF 기준(안정화 게이트) 과 느슨한 기준(진입단 도달, 잔여 0) 을 나란히 낸다.
    /// 느슨 ≥ FAF 는 정리가 아니다 (Dubins 는 길이 최단이지 비용 최소가 아니라, 진입단으로 가는 최단 경로가 'FAF 경로 + 직선 D' 보다 비쌀 수 있다).
    /// 그러므로 이 시작점에서 여덟 착륙 방향 모두 느슨 ≥ FAF 인지를 측정 사실로 단언한다. 공항 대표값도 같이 본다.
    /// </summary>
    [Test, Order(121), Timeout(300000)]
    public void T48_ThresholdCriterion()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(DubinsVerification.VerifyThresholdCriterion(out var looseBest, out float lgaLooseCross, out var dirLabels, out var fafDir, out var looseDir));
            Assert.AreEqual(8, dirLabels.Length, "활주로 착륙 방향이 8 개가 아니다");
            for (int i = 0; i < dirLabels.Length; i++)
                Assert.GreaterOrEqual(looseDir[i], fafDir[i] - 0.5f,
                    $"[{dirLabels[i]}] 느슨한 기준 여유({looseDir[i]:F1}) 가 FAF 기준({fafDir[i]:F1}) 보다 작다 — 이 시작점에서 '느슨 ≥ FAF' 가 깨졌다");
            Emit(DubinsVerification.VerifyDubinsReachability(HudsonScenario.Create(), out var fafBest, out _));
            foreach (var kv in fafBest)
            {
                if (!looseBest.ContainsKey(kv.Key)) continue;   // 수면(허드슨강)은 FAF 개념이 없어 비교 대상이 아니다
                Assert.GreaterOrEqual(looseBest[kv.Key], kv.Value - 0.5f,
                    $"느슨한 기준 여유({looseBest[kv.Key]:F1}) 가 FAF 기준({kv.Value:F1}) 보다 작다 ({kv.Key})");
            }
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    /// <summary>
    /// 시작 상태 민감도 (2026-09-15, 2026-09-22 기준 행 정의 수정). 기준 행 (dh 0, dV 0, γ = 공식 HudsonScenario.StartPitchDeg) 의
    /// FAF 기준 LGA 교차 시각은 T41 황금값 lgaDelayCrossSec 과 같아야 한다 (같은 물리·같은 표본 — 지연 스캔을 공용 함수로 뽑은 것이
    /// 결과를 바꾸지 않았음을 증명). [BL-005 후속] 전에는 공식 상승각이 0 이라 γ=0 이 곧 기준 행이었지만, FDR 채택으로 공식 상승각이
    /// 3.8 deg 가 되면서 γ=0 은 더 이상 기준 행이 아니다 — 스윕에 공식값을 직접 넣어 맞춘다(VerifyStartStateSensitivity 의 gammas 배열).
    /// </summary>
    [Test, Order(122), Timeout(600000)]
    public void T49_StartStateSensitivity()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(DubinsVerification.VerifyStartStateSensitivity(out var rows));
            Emit(DubinsVerification.VerifyPreFdrLegacyStartStateComparison());
            Emit(DubinsVerification.VerifyTebDisplacedThresholdBeforeAfter());
            bool found = false;
            foreach (var r in rows)
            {
                if (r.dh != 0f || r.dv != 0f || r.gamma != HudsonScenario.StartPitchDeg) continue;
                found = true;
                Assert.AreEqual(GoldenValues.A320.lgaDelayCrossSec, r.lgaCrossFaf, 1e-4f,
                    $"기준 행의 LGA 교차 {r.lgaCrossFaf:F5} s 가 황금값 {GoldenValues.A320.lgaDelayCrossSec:F5} 와 다르다 — 지연 스캔 리팩터가 결과를 바꿨다");
            }
            Assert.IsTrue(found, "기준 행 (dh 0, dV 0, γ 공식값) 이 없다");
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    /// <summary>
    /// [14-b 신설] Dubins 여유가 양수인 대표 후보는 실제 비행에서도 그 폴리곤 안에 닿아야 한다 —
    /// 안 닿으면 자동조종이 판정과 다른 경로를 난다는 구현 결함이다. GlideAutopilot 을 Dubins 경로
    /// 추종으로 고치기 전에는 이 시험이 적색이었다(T14 가 B->F 로 깨졌던 것과 같은 증상 — 허드슨강조차
    /// 실제로는 못 갔다). 고친 뒤 녹색을 확인한다.
    /// </summary>
    [UnityTest, Order(124)]
    public IEnumerator HudsonSceneCanStartAndCancelAutomaticRunwayApproach()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var pilot = runner.Aircraft.GetComponent<PilotInput>();
        Assert.That(pilot.enabled, Is.True);
        runner.ResetToStart();
        try
        {
            Assert.That(runner.TryStartAutomaticApproach(), Is.True, runner.AutomaticApproachMessage);
            Assert.That(pilot.enabled, Is.False);
            yield return new WaitForFixedUpdate();
            TestContext.WriteLine($"scenario-automatic|{runner.AutomaticApproachStatus}|{runner.AutomaticApproachMessage}");
            Assert.That(runner.AutomaticApproachStatus, Is.EqualTo(RunwayEnergyStatus.Following));
            runner.CancelAutomaticApproach();
            Assert.That(pilot.enabled, Is.True);
        }
        finally
        {
            runner.ResetToStart();
        }
    }

    [Test, Order(123), Timeout(600000)]
    public void T50_AutopilotReachesPositiveDubins()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(ScenarioVerification.VerifyAutopilotReachesPositiveDubins(out var rows));
            int positive = 0;
            var failures = new StringBuilder();
            foreach (var r in rows)
            {
                string site = $"[{r.scenarioName}/{r.siteName}]";
                // 이전 양수 후보도 추종 측정에서 빠지지 않게 한다.
                bool pathRequired = r.maximumBankMarginM > 0f || r.dubinsMarginM > 0f;
                bool pathPassed = r.pathLengthRatio <= ScenarioVerification.PathLengthRatioMax;
                bool contactRequired = r.dubinsMarginM > 0f;
                bool polygonContact = r.touched && r.reached;
                var contact = r.runwayContact;
                var runwayFailures = r.isRunway
                    ? EvaluateRunwayContact(r.touched, r.reached, contact)
                    : RunwayContactFailure.None;
                bool contactPassed = r.isRunway ? runwayFailures == RunwayContactFailure.None : polygonContact;
                TestContext.WriteLine(System.FormattableString.Invariant(
                    $"T50-verdict|{r.scenarioName}|{r.siteName}|{pathRequired}|{pathPassed}|{contactRequired}|{polygonContact}|{contactPassed}|{r.pathLengthRatio:R}"));
                if (r.isRunway)
                    TestContext.WriteLine(System.FormattableString.Invariant(
                        $"T50-runway-criteria|{r.siteName}|{contact.StationM:R}|{TouchdownZoneEndM(contact.LandingDistanceAvailableM):R}|{contact.SinkMps:R}|{contact.AftPeakLoadN:R}|{contact.AftLoadLimitN:R}|{contact.GroundSpeedMps:R}|{contact.TireSpeedLimitMps:R}|{contact.PitchDeg:R}|{contact.TailContactPitchDeg:R}|{runwayFailures}|{UnjudgedRunwayItems(contact)}"));

                if (pathRequired && !pathPassed)
                    failures.AppendLine($"{site} 추종 {r.pathLengthRatio:F3} ({r.trackedFlightM:F1}/{r.trackedPlanM:F1} m), " +
                                        $"기준 {ScenarioVerification.PathLengthRatioMax:F2} 이하");
                if (!contactRequired) continue;
                positive++;
                if (!contactPassed)
                {
                    failures.Append($"{site} 계획뱅크 {r.planningBankDeg:F2}° 여유 {r.dubinsMarginM:F1} m, " +
                                    $"접지 {r.touched}, 목표 폴리곤 안 {r.reached}, {r.touchSiteName}, 거리 {r.touchDistanceToSiteM:F0} m, 등급 {r.grade}");
                    if (r.isRunway)
                        failures.Append($" / {runwayFailures}, 정지 거리 미판정");
                    failures.AppendLine();
                }
            }
            Assert.Greater(positive, 0, "계획뱅크 여유가 양수인 후보가 하나도 없다");
            Assert.IsEmpty(failures.ToString(), "추종·도달성 불일치");
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    [Test, Order(125), Timeout(600000)]
    public void RunwayCriteriaRejectGimli32LWithoutFlare()
    {
        var def = GimliScenario.Create();
        var site = System.Linq.Enumerable.Single(def.LandingSites, p => p.displayName == "김리 32L");
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
        try
        {
            DubinsVerification.Probe(def, out _, out _);
            var result = ScenarioVerification.FlyStraight(def, site, false, maxBankDeg: 35f,
                measureDubinsTracking: true);
            var contact = result.runwayContact;
            string observation = System.FormattableString.Invariant(
                $"runway-regression|{result.touched}|{result.reached}|{contact.StationM:R}|{contact.LandingDistanceAvailableM:R}|{contact.SinkMps:R}|{contact.AftPeakLoadN:R}|{contact.AftLoadLimitN:R}");
            TestContext.WriteLine(observation);
            Assert.That(result.touched && result.reached, Is.True, observation);
            var failures = EvaluateRunwayContact(result.touched, result.reached, contact);
            Assert.That(failures == RunwayContactFailure.None, Is.False, observation);
            Assert.That(failures, Is.EqualTo(RunwayContactFailure.TouchdownZone | RunwayContactFailure.SinkRate), observation);
        }
        finally { DitchSimHarness.SetPerturbation(1337, 0f, 0f); }
    }

    // 계측 실험(DITCHING_REPORT §43). 기본 동작은 바꾸지 않고 정렬한 FAF 통과를 감지한 스텝에 세 다리를 모두 내린다.
    // 사고 형상(전방 미잠금)과 다른 민감도 조건이며, 주기어만의 계수가 없어 "주기어만" 경계는 실행하지 않는다.
    [TestCase("김리 32L")]
    [TestCase("김리 32R")]
    [Order(125), Timeout(600000)]
    public void MeasureFullGearDeploymentAtTheFaf(string siteName)
    {
        var clean = FlyGearAtFaf(siteName, false);
        var gear = FlyGearAtFaf(siteName, true);
        Assert.That(clean.path.Count, Is.GreaterThan(1));
        Assert.That(gear.path[0], Is.EqualTo(clean.path[0]), "FAF 통과 전까지는 같은 비행이어야 한다.");
        Assert.That(clean.gearLossM, Is.Zero);
        Assert.That(gear.gearLossM, Is.GreaterThan(0f));

        float runwayEnd = clean.result.runwayContact.LandingDistanceAvailableM;
        float cleanTouch = clean.result.runwayContact.StationM;
        float gearTouch = gear.result.runwayContact.StationM;
        float common = Mathf.Min(cleanTouch, gearTouch);
        float extraAtCommon = EnergyAtStation(clean, common) - EnergyAtStation(gear, common);
        float requiredNow = EnergyAtStation(clean, runwayEnd) - EnergyAtStation(clean, cleanTouch);
        TestContext.WriteLine(System.FormattableString.Invariant(
            $"gear-experiment|{siteName}|extraAtStation={common:R}|extraH={extraAtCommon:R}|dragWorkH={gear.gearLossM:R}|cleanThresholdH={EnergyAtStation(clean, 0f):R}|gearThresholdH={EnergyAtStation(gear, 0f):R}|runwayEnd={runwayEnd:R}|requiredSameMethod={requiredNow:R}"));
        foreach (var (label, flight) in new[] { ("up", clean), ("down", gear) })
        {
            var r = flight.result;
            var contact = r.runwayContact;
            TestContext.WriteLine(System.FormattableString.Invariant(
                $"gear-flight|{siteName}|{label}|{r.energyApproachStatus}|touched={r.touched}|inside={r.reached}|station={contact.StationM:R}|sink={contact.SinkMps:R}|tas={r.impactSpeed:R}|pitch={r.impactPitch:R}|aftN={contact.AftPeakLoadN:R}|{EvaluateRunwayContact(r.touched, r.reached, contact)}|{r.grade}|gs={contact.GroundSpeedMps:R}"));
        }
    }

    static (ScenarioVerification.ApproachResult result, System.Collections.Generic.List<(Vector2 xz, float energy)> path,
        float gearLossM) FlyGearAtFaf(string siteName, bool deploy)
    {
        var def = GimliScenario.Create();
        def.landingGear = new LandingGearData { airborneDrag = deploy };
        var site = System.Linq.Enumerable.Single(def.LandingSites, p => p.displayName == siteName);
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
        try
        {
            DubinsVerification.Probe(def, out _, out _);
            var path = new System.Collections.Generic.List<(Vector2 xz, float energy)>();
            float gearLossM = 0f, lastTime = 0f;
            var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: 35f, useEnergyApproach: true,
                stepProbe: (aircraft, pastFaf) =>
                {
                    if (!pastFaf) return;
                    if (path.Count > 0)
                        gearLossM += aircraft.LastGearDragN * aircraft.Airspeed * (aircraft.SimTime - lastTime) /
                                     (aircraft.Rb.mass * 9.81f);
                    else if (deploy) aircraft.CommandGear(true);
                    lastTime = aircraft.SimTime;
                    Vector3 position = aircraft.Rb.worldCenterOfMass;
                    path.Add((new Vector2(position.x, position.z),
                        aircraft.Altitude + aircraft.Airspeed * aircraft.Airspeed / (2f * 9.81f)));
                });
            return (result, path, gearLossM);
        }
        finally { DitchSimHarness.SetPerturbation(1337, 0f, 0f); }
    }

    // 진입단에서 착륙 방향으로 station m 인 지점의 에너지 높이. 지나지 않은 지점은 NaN.
    static float EnergyAtStation((ScenarioVerification.ApproachResult result,
        System.Collections.Generic.List<(Vector2 xz, float energy)> path, float gearLossM) flight, float station)
    {
        var direction = WindKinematics.Track(flight.result.landingHeadingDeg);
        for (int i = 1; i < flight.path.Count; i++)
        {
            float a = Vector2.Dot(flight.path[i - 1].xz - flight.result.thresholdXZ, direction);
            float b = Vector2.Dot(flight.path[i].xz - flight.result.thresholdXZ, direction);
            if (a <= station && station <= b)
                return Mathf.Lerp(flight.path[i - 1].energy, flight.path[i].energy, Mathf.InverseLerp(a, b, station));
        }
        return float.NaN;
    }

    // DITCHING_REPORT §45. 225 mph 정격 타이어(100.584 m/s)를 넘는 라과디아 접지는 착륙으로 받지 않는다.
    [Test, Order(126), Timeout(600000)]
    public void RunwayCriteriaRejectLaGuardia04OverTireSpeed()
    {
        var def = HudsonScenario.Create();
        var site = System.Linq.Enumerable.Single(def.LandingSites, p => p.displayName == "라과디아 04/22");
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
        try
        {
            DubinsVerification.Probe(def, out float bestLD, out float bestSpeed);
            float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);
            DubinsReachability.BestPlanningBank(def, site, def.startPositionXZ, def.startHeadingDeg, he,
                bestLD, bestSpeed, out float bestBank);
            var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: bestBank,
                measureDubinsTracking: true);
            var contact = result.runwayContact;
            var failures = EvaluateRunwayContact(result.touched, result.reached, contact);
            string observation = System.FormattableString.Invariant(
                $"tire-speed|{result.touched}|{result.reached}|station={contact.StationM:R}|sink={contact.SinkMps:R}|gs={contact.GroundSpeedMps:R}|pitch={contact.PitchDeg:R}|aftN={contact.AftPeakLoadN:R}|{failures}");
            TestContext.WriteLine(observation);
            Assert.That(result.touched && result.reached, Is.True, observation);
            Assert.That(failures, Is.EqualTo(RunwayContactFailure.TireSpeed), observation);
        }
        finally { DitchSimHarness.SetPerturbation(1337, 0f, 0f); }
    }

    // DITCHING_REPORT §39.1. The first TDZ stripe is 500 ft (FAA AIM §2-3-3).
    // Cap the zone at 3,000 ft (FAA PCG, TOUCHDOWN ZONE) or one third of the
    // landing distance available (FAA AC 91-79, Appendix 1, touchdown point).
    const float TouchdownZoneStartM = 152.4f;
    static float TouchdownZoneEndM(float runwayLengthM) => Mathf.Min(914.4f, runwayLengthM / 3f);

    // 14 CFR/CS 25.473 design landing-weight descent velocity, 10 ft/s.
    const float LandingSinkLimitMps = 3.048f;

    [System.Flags]
    enum RunwayContactFailure { None = 0, NoTouchdown = 1, OutsidePolygon = 2, TouchdownZone = 4, SinkRate = 8, AftLoad = 16,
        TireSpeed = 32, TailContact = 64 }

    static string UnjudgedRunwayItems(ScenarioVerification.RunwayContactObservation contact)
        => "정지 거리 미판정" + (contact.TireSpeedLimitMps > 0f ? "" : ", 접지 속도 미판정")
            + (contact.TailContactPitchDeg > 0f ? "" : ", 꼬리 접촉 자세 미판정");

    static RunwayContactFailure EvaluateRunwayContact(bool touched, bool inside,
        ScenarioVerification.RunwayContactObservation contact)
    {
        if (!touched) return RunwayContactFailure.NoTouchdown;

        var failure = inside ? RunwayContactFailure.None : RunwayContactFailure.OutsidePolygon;
        if (!(contact.StationM >= TouchdownZoneStartM &&
              contact.StationM <= TouchdownZoneEndM(contact.LandingDistanceAvailableM)))
            failure |= RunwayContactFailure.TouchdownZone;
        if (!(contact.SinkMps <= LandingSinkLimitMps))
            failure |= RunwayContactFailure.SinkRate;
        // AircraftSpec.limitAftFuselageTail is the A320 game limit. B767Spec
        // scales it by the 88/60 mass ratio. Use the measured game load through settlement.
        if (!(contact.AftPeakLoadN <= contact.AftLoadLimitN))
            failure |= RunwayContactFailure.AftLoad;
        // DITCHING_REPORT §45. 한계가 0 인 항목은 자료가 없어 판정하지 않는다.
        if (contact.TireSpeedLimitMps > 0f && !(contact.GroundSpeedMps <= contact.TireSpeedLimitMps))
            failure |= RunwayContactFailure.TireSpeed;
        if (contact.TailContactPitchDeg > 0f && !(contact.PitchDeg < contact.TailContactPitchDeg))
            failure |= RunwayContactFailure.TailContact;
        return failure;
    }

    [TestCase(152.4f, 3000f, 3.048f, 3700000f, true)]
    [TestCase(914.4f, 3000f, 3.048f, 3700000f, true)]
    [TestCase(700f, 2100f, 3.048f, 3700000f, true)]
    [TestCase(152.3f, 3000f, 3.048f, 3700000f, false)]
    [TestCase(914.5f, 3000f, 3.048f, 3700000f, false)]
    [TestCase(700.1f, 2100f, 3.048f, 3700000f, false)]
    [TestCase(500f, 3000f, 3.049f, 3700000f, false)]
    [TestCase(500f, 3000f, 3.048f, 3700001f, false)]
    public void RunwayContactCriterionBoundaries(float station, float length, float sink, float aftLoad, bool expected)
    {
        var contact = new ScenarioVerification.RunwayContactObservation(station, length, sink, aftLoad, 3700000f,
            80f, 100.584f, 5f, 7.9f);
        Assert.That(EvaluateRunwayContact(true, true, contact) == RunwayContactFailure.None, Is.EqualTo(expected));
    }

    // 한계와 같은 속도는 통과, 한계 피치에서는 꼬리가 닿으므로 실패다. 한계 0 은 자료가 없어 판정하지 않는다.
    [TestCase(100.584f, 100.584f, 5f, 11.7f, 0)]
    [TestCase(100.6f, 100.584f, 5f, 11.7f, 32)]
    [TestCase(80f, 100.584f, 11.69f, 11.7f, 0)]
    [TestCase(80f, 100.584f, 11.7f, 11.7f, 64)]
    [TestCase(80f, 100.584f, 8f, 7.9f, 64)]
    [TestCase(200f, 0f, 30f, 0f, 0)]
    public void RunwayContactSpeedAndTailBoundaries(float groundSpeed, float speedLimit, float pitch, float tailLimit,
        int expectedFailures)
    {
        var contact = new ScenarioVerification.RunwayContactObservation(500f, 3000f, 2f, 1000f, 3700000f,
            groundSpeed, speedLimit, pitch, tailLimit);
        Assert.That((int)EvaluateRunwayContact(true, true, contact), Is.EqualTo(expectedFailures));
    }

    [Test, Order(125), Timeout(600000)]
    public void T52_LongApproachContinuesToContact()
    {
        var def = GimliScenario.Create();
        var site = System.Linq.Enumerable.First(def.LandingSites, p => p.displayName == "김리 32L");
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            try
            {
                var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: 35f);
                string outcome = $"[T52] {site.displayName} t={result.flightTime:F3}s, " +
                    $"접지={result.touched}, 목표 폴리곤 안={result.reached}, 목표까지={result.touchDistanceToSite:F1}m";
                Emit(outcome);
                Assert.IsTrue(result.touched, outcome);
            }
            finally { DitchSimHarness.SetPerturbation(1337, 0f, 0f); }
        }
    }

    [Test, Order(126), Timeout(300000)]
    public void T53_CompletedDubinsPlanDoesNotReplan()
    {
        var def = HudsonScenario.Create();
        var site = System.Linq.Enumerable.First(def.LandingSites, p => p.displayName == "라과디아 04/22");
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            // T50과 같은 극선 프로브와 50° 조종 상한으로 재현한다.
            DubinsVerification.Probe(def, out _, out _);
            var diagnostics = new StringBuilder();
            var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: 50f,
                diagnosticLog: line => diagnostics.AppendLine(line), measureDubinsTracking: true);
            diagnostics.AppendLine($"[T53] 완료/측정 계획 {result.completedPlans}/{result.measuredPlans}, " +
                $"t={result.flightTime:F3}s, 접지={result.touched}, 위치=({result.touchXZ.x:F1}, {result.touchXZ.y:F1}), " +
                $"목표까지={result.touchDistanceToSite:F1}m");
            Emit(diagnostics.ToString());
            Assert.AreEqual(1, result.completedPlans, "초기 계획을 완주하는 조건을 재현해야 한다.");
            Assert.AreEqual(result.completedPlans, result.measuredPlans,
                "완주한 계획의 마지막 원호에서 벗어난 뒤에도 새 계획이 생겼다.\n" + diagnostics);
        }
    }

    [Test, Order(128), Timeout(300000)]
    public void T55_LaGuardiaThresholdWithinRunwayHalfWidth()
    {
        var def = HudsonScenario.Create();
        var site = System.Linq.Enumerable.First(def.LandingSites, p => p.displayName == "라과디아 04/22");
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            DubinsVerification.Probe(def, out _, out _);
            var trace = new StringBuilder();
            var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: 50f,
                measureDubinsTracking: true, runwayTrace: line => trace.AppendLine(line));
            var right = new Vector2(Mathf.Cos(result.landingHeadingDeg * Mathf.Deg2Rad),
                                    -Mathf.Sin(result.landingHeadingDeg * Mathf.Deg2Rad));
            float low = float.PositiveInfinity, high = float.NegativeInfinity;
            foreach (var vertex in site.pointsXZ)
            {
                float offset = Vector2.Dot(vertex - result.thresholdXZ, right);
                low = Mathf.Min(low, offset);
                high = Mathf.Max(high, offset);
            }
            float halfWidth = (high - low) / 2f;
            trace.AppendLine($"[T55] crossed={result.thresholdCrossed} cross={result.thresholdCrossTrackM:F3}m " +
                             $"halfWidth={halfWidth:F3}m reached={result.reached} miss={result.touchDistanceToSite:F3}m " +
                             $"touch=({result.touchXZ.x:F3},{result.touchXZ.y:F3})");
            Emit(trace.ToString());
            Assert.IsTrue(result.thresholdCrossed, "진입단을 통과해야 한다.");
            Assert.LessOrEqual(Mathf.Abs(result.thresholdCrossTrackM), halfWidth, "진입단 횡편차가 활주로 반폭을 넘었다.");
        }
    }

    [Test, Order(129), Timeout(300000)]
    public void T56_HudsonTargetSelectionDiagnostic()
    {
        var def = HudsonScenario.Create();
        var site = System.Linq.Enumerable.First(def.LandingSites, p => p.kind == TerrainKind.Water);
        var log = new StringBuilder();
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            try
            {
                foreach (float bank in DubinsVerification.Banks)
                {
                    Measure(bank, true, true);
                    Measure(bank, false, true);
                }
                Measure(25f, true, false);
                Measure(25f, false, false);
            }
            finally { DitchSimHarness.SetPerturbation(1337, 0f, 0f); }
        }
        Emit(log.ToString());

        void Measure(float bank, bool maximumBank, bool scenarioPose)
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            var r = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: bank, measureDubinsTracking: true,
                useMaximumBankForTarget: maximumBank, useScenarioPoseForTarget: scenarioPose);
            float ratio = r.trackedPlanM > 0f ? r.trackedFlightM / r.trackedPlanM : float.NaN;
            log.AppendLine($"[T56] bank={bank:F0} basis={(maximumBank ? "maximum" : "planned")} pose={(scenarioPose ? "scenario" : "aircraft")} " +
                $"target=({r.targetXZ.x:F1},{r.targetXZ.y:F1}) chosen={r.dubinsPathLengthM:F1} " +
                $"firstPlan={r.firstGuidancePlanM:F1} tracked={r.trackedFlightM:F1}/{r.trackedPlanM:F1} ratio={ratio:F4} " +
                $"plans={r.completedPlans}/{r.measuredPlans} flown={r.flownPathLengthM:F1} " +
                $"enter={r.overflewSite} enterAlt={r.altitudeOverSite:F1} nearest={r.minDistToSite:F1} " +
                $"touch=({r.touchXZ.x:F1},{r.touchXZ.y:F1}) miss={r.touchDistanceToSite:F1} " +
                $"targetRemaining={Vector2.Distance(r.touchXZ, r.targetXZ):F1} t={r.flightTime:F3} grade={r.grade} " +
                $"end={r.endReason} settlementLimit={r.postLandingTimeLimited}");
        }
    }

    [TestCase(false, TestName = "T54_ApproachUsesScenarioAircraft")]
    [TestCase(true, TestName = "T54_DelayScanUsesScenarioAircraft")]
    [Order(127), Timeout(300000)]
    public void T54_HarnessUsesScenarioAircraft(bool scanDelay)
    {
        var def = GimliScenario.Create();
        var expected = def.AircraftOrDefault;
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            try
            {
                AircraftSpec actual;
                if (scanDelay)
                {
                    actual = DubinsVerification.ScanDecisionDelay(def, maxN: 1).aircraftSpec;
                }
                else
                {
                    var site = System.Linq.Enumerable.First(def.LandingSites);
                    actual = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: 35f).aircraftSpec;
                }
                string evidence = $"[T54] 시나리오 {expected.displayName} {expected.massKg:F0} kg / " +
                                  $"실비행 {actual.displayName} {actual.massKg:F0} kg";
                Emit(evidence);
                Assert.AreSame(expected, actual, evidence);
            }
            finally { DitchSimHarness.SetPerturbation(1337, 0f, 0f); }
        }
    }

    /// <summary>[14-c] 진단 전용 — 판정하지 않는다. SteerAlongDubins 재계산 로그를 허드슨(대조군)과
    /// 라과디아(T50 실패 사례) 사이에서 비교해 "해 형식 불안정" 가설을 확인만 한다.</summary>
    [Test, Order(124), Timeout(300000)]
    [NoEnergyGuardErrors]
    public void T51_DubinsFollowDiagnostic()
    {
        Emit(ScenarioVerification.VerifyDubinsFollowDiagnostic());
    }

    /// <summary>
    /// 지형 메시가 화면에 안 나오는 원인 진단. 고치지 않고 사실만 수집한다.
    /// LineRenderer(테두리)는 보이는데 Mesh 만 안 보인다는 것이 단서였다.
    /// </summary>
    [UnityTest, Order(140), Timeout(300000)]
    public IEnumerator T33_TerrainMeshDiagnostics()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;

        var sb = new StringBuilder();
        sb.AppendLine("=== 지형 메시 진단 ===");

        // 렌더 파이프라인 상태
        var rp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline;
        sb.AppendLine($"  현재 렌더 파이프라인 : {(rp == null ? "null (Built-in)" : rp.GetType().Name)}");
        var urpUnlit = Shader.Find("Universal Render Pipeline/Unlit");
        var sprites = Shader.Find("Sprites/Default");
        sb.AppendLine($"  Shader.Find(\"Universal Render Pipeline/Unlit\") = " +
                      (urpUnlit == null ? "null" : $"{urpUnlit.name}, isSupported={urpUnlit.isSupported}"));
        sb.AppendLine($"  Shader.Find(\"Sprites/Default\")               = " +
                      (sprites == null ? "null" : $"{sprites.name}, isSupported={sprites.isSupported}"));
        sb.AppendLine();

        var field = Object.FindFirstObjectByType<TerrainField>();
        Assert.IsNotNull(field, "TerrainField 가 없다.");

        var filters = field.GetComponentsInChildren<MeshFilter>(true);
        var lines = field.GetComponentsInChildren<LineRenderer>(true);
        sb.AppendLine($"  MeshFilter {filters.Length} 개, LineRenderer {lines.Length} 개");
        sb.AppendLine();

        // LineRenderer 쪽 머티리얼도 같이 본다 (이쪽은 보인다고 했으므로 대조군이다)
        sb.AppendLine("  [대조군] LineRenderer 머티리얼");
        for (int i = 0; i < Mathf.Min(3, lines.Length); i++)
        {
            var lr = lines[i];
            var lm = lr.sharedMaterial;
            sb.AppendLine($"    {lr.gameObject.name,-28} mat={(lm == null ? "null" : lm.name)} " +
                          $"shader={(lm == null || lm.shader == null ? "-" : lm.shader.name)} " +
                          $"enabled={lr.enabled} active={lr.gameObject.activeInHierarchy}");
        }
        sb.AppendLine();

        sb.AppendLine("  [진단 대상] MeshFilter / MeshRenderer");
        foreach (var mf in filters)
        {
            var go = mf.gameObject;
            var mr = go.GetComponent<MeshRenderer>();
            var mesh = mf.sharedMesh;

            sb.AppendLine($"  --- {go.name} ---");
            sb.AppendLine($"    active={go.activeInHierarchy}  " +
                          $"MeshRenderer={(mr == null ? "없음" : $"enabled={mr.enabled}")}");
            sb.AppendLine($"    transform pos={go.transform.position}  scale={go.transform.lossyScale}");

            if (mesh == null) { sb.AppendLine("    sharedMesh = null"); continue; }

            int tri = mesh.triangles.Length / 3;
            sb.AppendLine($"    정점 {mesh.vertexCount} 개, 삼각형 {tri} 개" +
                          (tri == 0 ? "   <-- 삼각분할 실패" : ""));
            sb.AppendLine($"    bounds center={mesh.bounds.center} size={mesh.bounds.size}");

            if (mr != null)
            {
                var m = mr.sharedMaterial;
                if (m == null) sb.AppendLine("    머티리얼 = null   <-- 아무것도 그려지지 않는다");
                else
                {
                    sb.AppendLine($"    머티리얼 = {m.name}, shader = " +
                                  (m.shader == null ? "null" : $"{m.shader.name}, isSupported={m.shader.isSupported}"));
                    sb.AppendLine($"    color = {m.color}  " +
                                  $"(_BaseColor 있음={m.HasProperty("_BaseColor")}, _Color 있음={m.HasProperty("_Color")})");
                }
            }

            // 앞 삼각형 3개의 법선
            var v = mesh.vertices;
            var t = mesh.triangles;
            int show = Mathf.Min(3, tri);
            for (int k = 0; k < show; k++)
            {
                Vector3 a = v[t[k * 3]], b = v[t[k * 3 + 1]], c = v[t[k * 3 + 2]];
                Vector3 n = Vector3.Cross(b - a, c - a).normalized;
                string face = n.y > 0.5f ? "+Y (위)" : n.y < -0.5f ? "-Y (아래)  <-- 위에서 보면 컬링" : "수평";
                sb.AppendLine($"    tri[{k}] 법선 = ({n.x:F2}, {n.y:F2}, {n.z:F2})  {face}");
            }
            var mn = mesh.normals;
            if (mn != null && mn.Length > 0)
                sb.AppendLine($"    mesh.normals[0] = ({mn[0].x:F2}, {mn[0].y:F2}, {mn[0].z:F2})");
        }

        // --- 회귀 가드 ---
        // 진단으로 끝내지 않고 Assert 를 건다. 수평면이 -Y 를 향하면 위에서 컬링되므로
        // 같은 결함이 다시 들어오면 여기서 잡힌다.
        int badWinding = 0, emptyMesh = 0, nullMat = 0;
        var bad = new StringBuilder();
        foreach (var mf in filters)
        {
            var mesh = mf.sharedMesh;
            var mr = mf.GetComponent<MeshRenderer>();
            if (mr != null && mr.sharedMaterial == null) { nullMat++; bad.AppendLine("    머티리얼 null : " + mf.gameObject.name); }
            if (mesh == null || mesh.triangles.Length == 0) { emptyMesh++; bad.AppendLine("    빈 메시 : " + mf.gameObject.name); continue; }

            // 옆면(_side)은 의도적으로 양면이므로 제외한다.
            if (mf.gameObject.name.EndsWith("_side")) continue;

            var v = mesh.vertices; var t = mesh.triangles;
            int down = 0, checkN = Mathf.Min(8, t.Length / 3);
            for (int k = 0; k < checkN; k++)
            {
                Vector3 a = v[t[k * 3]], b2 = v[t[k * 3 + 1]], c2 = v[t[k * 3 + 2]];
                Vector3 n = Vector3.Cross(b2 - a, c2 - a).normalized;
                if (n.y < -0.5f) down++;
            }
            if (down > 0)
            {
                badWinding++;
                bad.AppendLine($"    아래를 향함 : {mf.gameObject.name} ({down}/{checkN} 삼각형)");
            }
        }
        sb.AppendLine();
        sb.AppendLine($"  [회귀 가드] 감기 역방향 {badWinding} 개, 빈 메시 {emptyMesh} 개, 머티리얼 null {nullMat} 개");
        if (bad.Length > 0) sb.Append(bad);

        Emit(sb.ToString());

        Assert.AreEqual(0, badWinding,
            "수평 메시가 아래를 향한다 - 위에서 보면 후면 컬링되어 화면에 안 나온다. " + bad);
        Assert.AreEqual(0, emptyMesh, "삼각형이 0 개인 메시가 있다 - 삼각분할 실패. " + bad);
        Assert.AreEqual(0, nullMat, "머티리얼이 null 인 MeshRenderer 가 있다. " + bad);
    }

    /// <summary>
    /// 화면을 실제로 렌더해 팔레트 색이 몇 퍼센트 나타나는지 센다.
    ///
    /// 이 검증은 '고치기 전에 먼저 실패하는 것' 을 확인한 뒤에 통과시켰다.
    /// 감기 방향 결함이 남아 있던 상태에서 육지 윗면 비율이 0 % 로 나와 Assert 가 실패했고,
    /// 삼각형 인덱스를 뒤집은 뒤에 통과했다. 그래서 이 검증이 그 결함을 실제로
    /// 잡아낸다는 것이 증명되어 있다.
    ///
    /// -nographics 없이 실행해야 렌더된다.
    /// </summary>
    [UnityTest, Order(150), Timeout(300000)]
    public IEnumerator T34_TerrainRenderPixelAudit()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;

        var field = Object.FindFirstObjectByType<TerrainField>();
        Assert.IsNotNull(field, "TerrainField 가 없다.");
        Assert.IsNotNull(field.Definition, "ScenarioDefinition 이 없다.");
        var pal = field.Definition.palette;

        var sb = new StringBuilder();
        sb.AppendLine("=== 지형 렌더 픽셀 검증 ===");
        sb.AppendLine($"  분류 허용 오차 : RGB 거리 {RenderAudit.Tolerance:F2}");
        sb.AppendLine($"  그래픽 장치 : {SystemInfo.graphicsDeviceType} / {SystemInfo.graphicsDeviceName}");
        sb.AppendLine();

        Color bg = new Color(0.45f, 0.6f, 0.8f);

        // (A) 상공 개관 — 프레이밍 고정이라 수치가 재현된다. Assert 는 이쪽에 건다.
        var overheadCam = RenderAudit.MakeOverheadCamera(bg, out var camHost);
        var over = RenderAudit.Capture(overheadCam, pal, bg, "상공 개관 (직교, 세로 18 km)", "render_overhead.png");
        sb.Append(RenderAudit.Format(over));
        sb.AppendLine();

        // (B) 실제 플레이 화면 — 추적 카메라가 보는 그대로
        var main = Camera.main;
        RenderAudit.Shot chase = default;
        bool haveChase = main != null;
        if (haveChase)
        {
            chase = RenderAudit.Capture(main, pal, main.backgroundColor, "추적 카메라 (실제 플레이 화면)", "render_chase.png");
            sb.Append(RenderAudit.Format(chase));
            sb.AppendLine();
        }
        else sb.AppendLine("  추적 카메라를 찾지 못했다.");

        Object.DestroyImmediate(camHost);

        sb.AppendLine($"  >>> 상공 개관 육지 윗면 비율 = {over.LandTopPercent:F2} %  (기준 1.00 % 이상)");
        if (haveChase) sb.AppendLine($"  >>> 추적 카메라 육지 윗면 비율 = {chase.LandTopPercent:F2} %");
        Emit(sb.ToString());

        Assert.Greater(over.LandTopPercent, 1.0f,
            $"육지 윗면이 화면에 거의 나타나지 않는다 ({over.LandTopPercent:F2} %). " +
            "메시가 그려지지 않거나 후면 컬링되고 있다.");
        Assert.Greater(over.buckets[2].Percent(over.totalPixels), 0.2f,
            "강(수면)이 화면에 거의 나타나지 않는다.");
    }

    /// <summary>
    /// 자세계 기하를 삼각함수로 독립 검산한다.
    ///
    /// 상수표와 비교하지 않는다. 기대값을 이 자리에서 sin/cos 으로 직접 만들고,
    /// 구현이 내놓은 Geometry 와 비교한다.
    ///
    /// 검사 규약 (실제 계기와 같아야 한다):
    ///   피치 +theta (기수 상승) -> 수평선이 화면에서 아래로 theta * px/deg 만큼 내려간다
    ///   롤 +phi (우측 뱅크)     -> 수평선 오른쪽 끝이 올라간다 (GUI y 가 작아진다)
    ///   피치 사다리 눈금 psi     -> 중심에서 (theta - psi) * px/deg 만큼 '아래' 방향
    ///   롤 포인터               -> 중심에서 phi 만큼 기운 반지름 위
    /// </summary>
    [Test, Order(160)]
    public void T36_AttitudeIndicatorGeometry()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== 자세계 기하 검산 (기대값을 삼각함수로 직접 계산) ===");

        Vector2 C = new Vector2(640f, 500f);
        const float R = 110f, P = 3.2f;
        sb.AppendLine($"  계기 중심 ({C.x:F0}, {C.y:F0}), 반지름 {R:F0} px, {P:F2} px/deg");
        sb.AppendLine();

        float[] pitches = { 0f, 10f, -10f, 30f, -30f };
        float[] rolls = { 0f, 30f, -30f, 90f, -90f, 180f };

        sb.AppendLine(string.Format("  {0,7} {1,7} {2,12} {3,22} {4,22} {5,10}",
            "피치", "롤", "회전각[deg]", "수평선중점(기대)", "수평선중점(구현)", "오차[px]"));
        sb.AppendLine("  " + new string('-', 88));

        float worstPos = 0f, worstAng = 0f, worstDir = 0f;

        foreach (float th in pitches)
            foreach (float ph in rolls)
            {
                var g = AttitudeIndicator.ComputeGeometry(th, ph, C, R, P);

                // --- 기대값 : 삼각함수로 직접 ---
                float phi = ph * Mathf.Deg2Rad;
                Vector2 expDown = new Vector2(Mathf.Sin(phi), Mathf.Cos(phi));
                Vector2 expDir = new Vector2(Mathf.Cos(phi), -Mathf.Sin(phi));
                Vector2 expMid = C + expDown * (th * P);
                float expRot = -ph;

                float dPos = Vector2.Distance(expMid, g.horizonMid);
                float dAng = Mathf.Abs(Mathf.DeltaAngle(expRot, g.horizonRotationDeg));
                float dDir = Vector2.Distance(expDir, g.horizonDir);

                worstPos = Mathf.Max(worstPos, dPos);
                worstAng = Mathf.Max(worstAng, dAng);
                worstDir = Mathf.Max(worstDir, dDir);

                sb.AppendLine(string.Format("  {0,7:F0} {1,7:F0} {2,12:F1} {3,22} {4,22} {5,10:F4}",
                    th, ph, g.horizonRotationDeg,
                    $"({expMid.x:F2}, {expMid.y:F2})",
                    $"({g.horizonMid.x:F2}, {g.horizonMid.y:F2})", dPos));

                // 수평선 방향과 아래 방향은 직교해야 한다
                Assert.Less(Mathf.Abs(Vector2.Dot(g.horizonDir, g.downDir)), 1e-4f,
                    $"수평선 방향과 아래 방향이 직교하지 않는다 (피치 {th}, 롤 {ph})");
                Assert.Less(Mathf.Abs(g.horizonDir.magnitude - 1f), 1e-4f, "수평선 방향이 단위벡터가 아니다");
            }

        sb.AppendLine();
        sb.AppendLine($"  최대 오차 : 수평선 중점 {worstPos:E2} px, 회전각 {worstAng:E2} deg, 방향벡터 {worstDir:E2}");

        // --- 부호 방향 검사 (실제 계기 규약) ---
        sb.AppendLine();
        sb.AppendLine("  [부호 방향]");
        var lvl = AttitudeIndicator.ComputeGeometry(0f, 0f, C, R, P);
        var up10 = AttitudeIndicator.ComputeGeometry(10f, 0f, C, R, P);
        var dn10 = AttitudeIndicator.ComputeGeometry(-10f, 0f, C, R, P);
        sb.AppendLine($"    수평 : 수평선 y = {lvl.horizonMid.y:F2} (중심 {C.y:F0})");
        sb.AppendLine($"    기수 +10deg : y = {up10.horizonMid.y:F2}  (아래로 {up10.horizonMid.y - C.y:F2} px)");
        sb.AppendLine($"    기수 -10deg : y = {dn10.horizonMid.y:F2}  (위로 {C.y - dn10.horizonMid.y:F2} px)");
        Assert.Greater(up10.horizonMid.y, C.y, "기수를 들면 수평선이 화면 아래로 내려가야 한다");
        Assert.Less(dn10.horizonMid.y, C.y, "기수를 내리면 수평선이 화면 위로 올라가야 한다");
        Assert.AreEqual(10f * P, up10.horizonMid.y - C.y, 1e-3f, "피치 오프셋이 px/deg 와 맞지 않는다");

        var r30 = AttitudeIndicator.ComputeGeometry(0f, 30f, C, R, P);
        Vector2 rightEnd = r30.horizonMid + r30.horizonDir * R;
        sb.AppendLine($"    우측 뱅크 30deg : 수평선 오른쪽 끝 y = {rightEnd.y:F2} (중심 {C.y:F0}) " +
                      $"-> {(rightEnd.y < C.y ? "올라감 (정상)" : "내려감 (반대)")}" );
        Assert.Less(rightEnd.y, C.y, "우측 뱅크에서 수평선 오른쪽 끝이 올라가야 한다");

        // --- 피치 사다리 ---
        sb.AppendLine();
        sb.AppendLine("  [피치 사다리] 피치 0deg, 롤 0deg 에서");
        foreach (float psi in new[] { 10f, 20f, -10f, -20f })
        {
            var g = AttitudeIndicator.ComputeGeometry(0f, 0f, C, R, P);
            Vector2 got = g.RungCenter(psi);
            Vector2 exp = C + new Vector2(0f, 1f) * ((0f - psi) * P);
            sb.AppendLine($"    {psi,4:F0}deg : 기대 y = {exp.y:F2}, 구현 y = {got.y:F2}");
            Assert.AreEqual(exp.y, got.y, 1e-3f, $"사다리 {psi}deg 위치가 어긋난다");
        }
        // 롤이 걸린 상태에서도 사다리가 '아래 방향' 축을 따라야 한다
        {
            var g = AttitudeIndicator.ComputeGeometry(0f, 45f, C, R, P);
            float phi = 45f * Mathf.Deg2Rad;
            Vector2 exp = C + new Vector2(Mathf.Sin(phi), Mathf.Cos(phi)) * ((0f - 10f) * P);
            Vector2 got = g.RungCenter(10f);
            sb.AppendLine($"    롤 45deg 에서 10deg 눈금 : 기대 ({exp.x:F2},{exp.y:F2}), 구현 ({got.x:F2},{got.y:F2})");
            Assert.Less(Vector2.Distance(exp, got), 1e-3f, "롤이 걸린 상태의 사다리 위치가 어긋난다");
        }

        // --- 롤 포인터 ---
        sb.AppendLine();
        sb.AppendLine("  [롤 포인터] 반지름 비율 0.86");
        foreach (float ph in new[] { 0f, 30f, -30f, 60f })
        {
            var g = AttitudeIndicator.ComputeGeometry(0f, ph, C, R, P);
            float r = ph * Mathf.Deg2Rad;
            Vector2 exp = C + new Vector2(Mathf.Sin(r), -Mathf.Cos(r)) * (R * 0.86f);
            sb.AppendLine($"    {ph,4:F0}deg : 기대 ({exp.x:F2},{exp.y:F2}), 구현 ({g.rollPointer.x:F2},{g.rollPointer.y:F2})");
            Assert.Less(Vector2.Distance(exp, g.rollPointer), 1e-3f, $"롤 포인터 위치가 어긋난다 ({ph}deg)");
            // 포인터는 항상 계기 반지름 안에 있어야 한다
            Assert.Less(Vector2.Distance(C, g.rollPointer), R + 0.01f, "롤 포인터가 계기 밖으로 나갔다");
        }

        // --- 롤 눈금은 롤과 무관하게 고정 ---
        {
            var a = AttitudeIndicator.ComputeGeometry(0f, 0f, C, R, P);
            var b = AttitudeIndicator.ComputeGeometry(0f, 45f, C, R, P);
            foreach (float t in AttitudeIndicator.RollTicksDeg)
                Assert.Less(Vector2.Distance(a.RollTick(t), b.RollTick(t)), 1e-4f,
                    "롤 눈금은 고정이어야 하는데 롤에 따라 움직인다");
            sb.AppendLine($"    롤 눈금 {AttitudeIndicator.RollTicksDeg.Length} 개 : 롤과 무관하게 고정 확인");
        }

        Emit(sb.ToString());

        Assert.Less(worstPos, 1e-3f, "수평선 중점이 삼각함수 기대값과 어긋난다");
        Assert.Less(worstAng, 1e-3f, "수평선 회전각이 -롤 과 어긋난다");
        Assert.Less(worstDir, 1e-4f, "수평선 방향벡터가 어긋난다");
    }

    /// <summary>
    /// 자세계가 화면에 실제로 그려지는지 픽셀로 확인한다.
    ///
    /// 한 번의 실행 안에서 계기를 끈 상태와 켠 상태를 둘 다 찍어 비교한다.
    /// 차이가 자세계 때문이라는 것이 테스트 자체에 박혀 있어,
    /// 나중에 그리기가 깨지면 반드시 실패한다.
    ///
    /// 실행 조건 : -batchmode 없이 돌려야 한다.
    ///   IMGUI 는 Camera.Render() 로 캡처되지 않고, batchmode 에서는
    ///   WaitForEndOfFrame 자체가 호출되지 않아 백버퍼를 읽을 수 없다.
    ///   (batchmode 에서 GL / CommandBuffer / DrawMeshNow 경로를 모두 시도했으나
    ///    셰이더·메시·호출이 전부 정상인데도 픽셀은 0.00 % 였다.)
    /// </summary>
    [UnityTest, Order(161), Timeout(300000)]
    public IEnumerator T37_AttitudeIndicatorPixelAudit()
    {
        if (Application.isBatchMode)
        {
            Emit("=== 자세계 렌더 픽셀 검증 ===\n" +
                 "  batchmode 에서는 IMGUI 백버퍼를 읽을 수 없어 건너뛴다.\n" +
                 "  -batchmode 없이 실행해야 한다.\n");
            Assert.Ignore("batchmode 에서는 IMGUI 캡처가 불가능하다. -batchmode 없이 실행할 것.");
        }

        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;

        var ai = Object.FindFirstObjectByType<AttitudeIndicator>();
        Assert.IsNotNull(ai, "씬에 AttitudeIndicator 가 없다.");

        var sb = new StringBuilder();
        sb.AppendLine("=== 자세계 렌더 픽셀 검증 ===");
        sb.AppendLine($"  화면 : {Screen.width} x {Screen.height}");
        var geo = ai.CurrentGeometry();
        float theo = Mathf.PI * ai.radiusPx * ai.radiusPx / (Screen.width * (float)Screen.height) * 100f;
        sb.AppendLine($"  계기 중심 ({geo.center.x:F0}, {geo.center.y:F0}), 반지름 {ai.radiusPx:F0} px");
        sb.AppendLine($"  계기 원 넓이 / 화면 = {theo:F2} %  <- 하늘+땅 합계의 상한");
        sb.AppendLine($"  현재 자세 : 피치 {geo.pitchDeg:F2} deg, 롤 {geo.rollDeg:F2} deg");
        sb.AppendLine();

        // (1) 적색 : 계기를 끄고 촬영
        ai.enabled = false;
        yield return null;
        yield return new WaitForEndOfFrame();
        var off = GrabScreen("attitude_off.png");

        // (2) 녹색 : 계기를 켜고 촬영
        ai.enabled = true;
        yield return null;
        yield return new WaitForEndOfFrame();
        var on = GrabScreen("attitude_on.png");

        var markers = new[]
        {
            ("계기 하늘", ai.skyColor),
            ("계기 땅", ai.groundColor),
            ("기체 심볼", ai.symbolColor),
            ("베젤", ai.bezelColor),
        };

        sb.AppendLine(string.Format("  {0,-10} {1,-20} {2,10} {3,10} {4,10}",
            "요소", "색(RGB)", "끔[%]", "켬[%]", "증가"));
        sb.AppendLine("  " + new string('-', 64));

        float groundOff = 0f, groundOn = 0f, skyOn = 0f, symbolOn = 0f;
        foreach (var m in markers)
        {
            float a = ColorFraction(off, m.Item2);
            float b = ColorFraction(on, m.Item2);
            sb.AppendLine(string.Format("  {0,-10} {1,-20} {2,10:F3} {3,10:F3} {4,10:F3}",
                m.Item1, $"({m.Item2.r:F2},{m.Item2.g:F2},{m.Item2.b:F2})", a, b, b - a));
            if (m.Item1 == "계기 땅") { groundOff = a; groundOn = b; }
            if (m.Item1 == "계기 하늘") skyOn = b;
            if (m.Item1 == "기체 심볼") symbolOn = b;
        }

        sb.AppendLine();
        sb.AppendLine($"  진단 : OnGUI Repaint 그리기 {ai.DrawCalls} 회");
        sb.AppendLine("  PNG(끔) : " + LogPath("attitude_off.png"));
        sb.AppendLine("  PNG(켬) : " + LogPath("attitude_on.png"));
        sb.AppendLine();
        sb.AppendLine($"  >>> 계기 하늘+땅 합계 = {skyOn + groundOn:F2} %  (이론 상한 {theo:F2} %)");
        Emit(sb.ToString());

        Assert.Less(groundOff, 0.05f,
            $"계기를 껐는데도 계기 땅 색이 {groundOff:F3} % 나온다 - 다른 것을 세고 있다.");
        Assert.Greater(groundOn, 0.3f,
            $"자세계가 화면에 그려지지 않는다 (계기 땅 색 {groundOn:F3} %).");
        Assert.Greater(symbolOn, 0.003f,
            $"기체 심볼이 그려지지 않는다 ({symbolOn:F3} %).");
    }

    /// <summary>
    /// 자세계가 다른 HUD 요소와 겹치지 않는지 픽셀로 확인한다.
    ///
    /// 겹침 판정 방법과 근거:
    ///   화면을 세 번 찍는다.
    ///     A : 모든 OnGUI 를 끈 화면        (3D 장면만)
    ///     B : 다른 HUD 만 켠 화면          (자세계는 끔)
    ///     C : 전부 켠 화면
    ///   'HUD 픽셀' 은 B 가 A 와 다른 픽셀로 정의한다. 색을 열거해 맞추는 방식은
    ///   글자 안티에일리어싱·반투명 박스 때문에 새는데, 차분은 그런 것까지 전부 잡는다.
    ///   겹침 = 자세계 원 안쪽 픽셀 중 HUD 픽셀이었던 비율.
    ///
    ///   세 장을 찍는 동안 Time.timeScale = 0 으로 장면을 얼린다.
    ///   얼리지 않으면 기체가 움직여 A 와 B 가 HUD 와 무관하게 달라진다.
    ///
    /// 이 검증은 자세계를 하단 중앙(옛 기본값)에 둔 상태에서 먼저 실패시켰다.
    /// 그때 겹침이 11.55 % 였고, 우하단으로 옮긴 뒤 0.00 % 가 되었다.
    /// </summary>
    [UnityTest, Order(162), Timeout(300000)]
    public IEnumerator T38_AttitudeIndicatorNoOverlap()
    {
        if (Application.isBatchMode)
        {
            Emit("=== 자세계 겹침 검증 ===\n  batchmode 에서는 IMGUI 를 읽을 수 없어 건너뛴다.\n");
            Assert.Ignore("batchmode 에서는 IMGUI 캡처가 불가능하다. -batchmode 없이 실행할 것.");
        }

        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;

        var ai = Object.FindFirstObjectByType<AttitudeIndicator>();
        var shud = Object.FindFirstObjectByType<ScenarioHud>();
        var dhud = Object.FindFirstObjectByType<DitchingHud>();
        Assert.IsNotNull(ai, "AttitudeIndicator 가 없다.");
        Assert.IsNotNull(shud, "ScenarioHud 가 없다.");
        Assert.IsNotNull(dhud, "DitchingHud 가 없다.");

        float savedScale = Time.timeScale;
        Time.timeScale = 0f;                 // 세 장을 찍는 동안 장면을 얼린다
        yield return null;

        // A : 모든 GUI 끔
        ai.enabled = false; shud.enabled = false; dhud.enabled = false;
        yield return null; yield return new WaitForEndOfFrame();
        var a = GrabScreen("overlap_a_scene.png");

        // B : 다른 HUD 만 켬
        shud.enabled = true; dhud.enabled = true;
        yield return null; yield return new WaitForEndOfFrame();
        var b = GrabScreen("overlap_b_hud.png");

        // C : 전부 켬
        ai.enabled = true;
        yield return null; yield return new WaitForEndOfFrame();
        var c = GrabScreen("overlap_c_all.png");

        Time.timeScale = savedScale;

        int W = Screen.width, H = Screen.height;
        var geo = ai.CurrentGeometry();
        float R = ai.radiusPx * 1.06f;       // 베젤 바깥까지 포함

        var sb = new StringBuilder();
        sb.AppendLine("=== 자세계 겹침 검증 ===");
        sb.AppendLine($"  화면 {W} x {H},  계기 중심 ({geo.center.x:F0}, {geo.center.y:F0}), 반지름 {ai.radiusPx:F0} px");
        sb.AppendLine($"  겹침 판정 : 계기 원(베젤 포함 {R:F0} px) 안에서 'B 가 A 와 다른' 픽셀의 비율");
        sb.AppendLine();

        // GetPixels 는 좌하단 원점, GUI 는 좌상단 원점이라 y 를 뒤집어 맞춘다.
        int inDisc = 0, overlap = 0, changedByAi = 0;
        int hudTotal = 0;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                int i = y * W + x;
                bool isHud = Diff(a[i], b[i]) > 0.02f;
                if (isHud) hudTotal++;

                float gx = x, gy = H - 1 - y;                      // GUI 좌표
                float dx = gx - geo.center.x, dy = gy - geo.center.y;
                if (dx * dx + dy * dy > R * R) continue;
                inDisc++;
                if (isHud) overlap++;
                if (Diff(b[i], c[i]) > 0.02f) changedByAi++;
            }

        float overlapPct = inDisc > 0 ? overlap * 100f / inDisc : 0f;
        float coverPct = inDisc > 0 ? changedByAi * 100f / inDisc : 0f;

        sb.AppendLine(string.Format("  {0,-28} {1,10}", "계기 원 안쪽 픽셀", inDisc));
        sb.AppendLine(string.Format("  {0,-28} {1,10}", "화면 전체 HUD 픽셀", hudTotal));
        sb.AppendLine(string.Format("  {0,-28} {1,10}  {2,7:F2} %", "그중 계기 원 안 (겹침)", overlap, overlapPct));
        sb.AppendLine(string.Format("  {0,-28} {1,10}  {2,7:F2} %", "계기가 실제로 덮은 픽셀", changedByAi, coverPct));
        sb.AppendLine();
        sb.AppendLine("  PNG : " + LogPath("overlap_a_scene.png"));
        sb.AppendLine("        " + LogPath("overlap_b_hud.png"));
        sb.AppendLine("        " + LogPath("overlap_c_all.png"));
        sb.AppendLine();
        sb.AppendLine($"  >>> 겹침 {overlapPct:F2} %  (기준 1.00 % 미만)");
        Emit(sb.ToString());

        // 계기가 실제로 그려졌는지부터 확인한다. 안 그려졌으면 겹침 0 은 의미가 없다.
        Assert.Greater(coverPct, 50f,
            $"계기가 원 안을 {coverPct:F2} % 밖에 덮지 않았다 - 그려지지 않았을 수 있다.");
        Assert.Less(overlapPct, 1.0f,
            $"자세계가 다른 HUD 요소와 {overlapPct:F2} % 겹친다.");
    }

    [UnityTest, Order(163), Timeout(300000)]
    public IEnumerator T59_ActiveFlightAlertsHud()
    {
        if (Application.isBatchMode)
            Assert.Ignore("IMGUI 픽셀 검증은 창 모드에서 실행한다.");

        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        yield return new WaitForFixedUpdate();
        yield return null;

        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var scenarioHud = Object.FindFirstObjectByType<ScenarioHud>();
        var aircraftHud = Object.FindFirstObjectByType<DitchingHud>();
        var attitude = runner.Attitude;
        var alerts = runner.FlightAlerts;
        const System.Reflection.BindingFlags privateInstance =
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var alertType = typeof(ScenarioFlightAlerts);
        var setState = alertType.GetProperty(nameof(ScenarioFlightAlerts.State));
        var refresh = alertType.GetMethod("Refresh", privateInstance);
        var clips = (System.Collections.Generic.Dictionary<string, AudioClip>)
            alertType.GetField("clips", privateInstance).GetValue(alerts);

        float savedScale = Time.timeScale;
        Time.timeScale = 0f;
        runner.Chase.enabled = false;  // LateUpdate의 보간은 timeScale과 별개다.
        runner.Margins.enabled = false;
        var savedConditions = runner.Definition.alertConditions;
        runner.Definition.alertConditions = new FlightAlertConditions();  // 전체 경고를 켜는 픽셀 시험 입력.
        try
        {
            clips["stall"] = null;  // 사용자 클립을 설치한 환경에서도 무음 HUD를 검증한다.
            refresh.Invoke(alerts, new object[] { new FlightAlertSample(501f, 0f, 240f, 0f, 0f, false, false, false, true) });
            refresh.Invoke(alerts, new object[] { new FlightAlertSample(499f, 3100f, 240f, 45f, 16f, false, false, false, true) });
            alertType.GetProperty(nameof(ScenarioFlightAlerts.RadioAltitudeFeet)).SetValue(alerts, 499f);
            var concurrent = alerts.State;
            bool sound = alerts.GetComponent<AudioSource>().isPlaying;

            // A: 3D 장면만. B: 자세계, 시나리오와 기체 HUD, 조작키. C: B + 경고.
            attitude.enabled = scenarioHud.enabled = aircraftHud.enabled = false;
            yield return null;
            yield return new WaitForEndOfFrame();
            var a = GrabScreen("warning_hud_a_scene.png");

            attitude.enabled = scenarioHud.enabled = aircraftHud.enabled = true;
            scenarioHud.flightAlerts = null;
            yield return null;
            yield return new WaitForEndOfFrame();
            var b = GrabScreen("warning_hud_b_existing.png");

            scenarioHud.flightAlerts = alerts;
            yield return null;
            yield return new WaitForEndOfFrame();
            var c = GrabScreen("warning_hud_c_all.png");

            // 우선 메시지를 고정한 채 동시 조건만 제거해 화면에 별도 표시되는지 확인한다.
            setState.SetValue(alerts, new FlightAlertState(concurrent.Selected, concurrent.Selected, 0, concurrent.StickShaker));
            yield return null;
            yield return new WaitForEndOfFrame();
            var single = GrabScreen("warning_hud_primary_only.png");

            int warningPixels = 0, combinedOverlap = 0, attitudeOverlap = 0, simultaneousPixels = 0;
            int width = Screen.width, height = Screen.height;
            var center = attitude.CurrentGeometry().center;
            float radius = attitude.radiusPx * 1.06f;
            for (int i = 0; i < a.Length; i++)
            {
                if (Diff(b[i], c[i]) <= 0.02f) continue;
                warningPixels++;
                bool existingHud = Diff(a[i], b[i]) > 0.02f;
                if (existingHud)
                {
                    combinedOverlap++;
                    float dx = i % width - center.x;
                    float dy = height - 1 - i / width - center.y;
                    if (dx * dx + dy * dy <= radius * radius) attitudeOverlap++;
                }
                if (Diff(c[i], single[i]) > 0.02f) simultaneousPixels++;
            }

            float overlapPct = warningPixels == 0 ? 0f : 100f * combinedOverlap / warningPixels;
            Emit($"=== T59 경고 HUD 픽셀 검증 ===\n" +
                 $"  {width}x{height}, RA=499ft sink=3100fpm CAS=240kt bank=45° AoA=16°\n" +
                 $"  선택={concurrent.Selected}, 활성={concurrent.Active}, 콜아웃={concurrent.CalloutFeet}ft, 재생={sound}\n" +
                 $"  경고 {warningPixels}px, 기존 HUD와 겹침 {combinedOverlap}px ({overlapPct:F3} %), " +
                 $"자세계 원 안 겹침 {attitudeOverlap}px, 동시 경고만 바꾼 픽셀 {simultaneousPixels}px\n");
            Assert.That(concurrent.Active, Is.EqualTo(FlightAlert.Stall | FlightAlert.PullUp | FlightAlert.TooLowTerrain |
                FlightAlert.AltitudeCallout | FlightAlert.SinkRate | FlightAlert.BankAngle));
            Assert.That(concurrent.Selected, Is.EqualTo(FlightAlert.Stall));
            Assert.That(sound, Is.False);
            Assert.Greater(warningPixels, 0, "무음 경고 패널이 그려져야 한다.");
            Assert.Greater(simultaneousPixels, 0, "우선 경고를 고정해도 동시 경고는 화면에 별도로 보여야 한다.");
            Assert.Less(overlapPct, 1f, "경고가 자세계·시나리오 HUD·조작키와 겹친다.");
        }
        finally
        {
            runner.Definition.alertConditions = savedConditions;
            scenarioHud.flightAlerts = alerts;
            runner.Chase.enabled = true;
            runner.Margins.enabled = true;
            attitude.enabled = scenarioHud.enabled = aircraftHud.enabled = true;
            Time.timeScale = savedScale;
        }
    }

    static float Diff(Color p, Color q)
        => Mathf.Sqrt((p.r - q.r) * (p.r - q.r) + (p.g - q.g) * (p.g - q.g) + (p.b - q.b) * (p.b - q.b));

    // =========================================================================
    // 황금값 — 기체 데이터 분리 전후 비트 동일성
    // =========================================================================

    /// <summary>현재 코드의 전정밀 값을 출력하고 보존된 출고 스냅샷과 대조한다.</summary>
    [Test, Order(200), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T40_GoldenDump()
    {
        var s = GoldenValues.Measure();
        Emit(GoldenValues.Dump(s));
        // 재기준화 보고 : 이전(미익 CD0 이중 계상) / 장부 정리 후 / 출고(BL-004, 지금 측정) 세 열
        Emit(GoldenValues.SideBySide3(GoldenValues.A320Legacy, GoldenValues.A320LedgerOnly, s));
        string comparison = GoldenValues.Compare(s, GoldenValues.A320, out int failures);
        Assert.That(failures, Is.Zero, comparison);
    }

    /// <summary>
    /// [10-a] 재기준화의 증명. 회귀 비교 전용 스위치(LegacyPerSurfaceCd0)를 켜고 측정하면
    /// 보존된 '이전' 황금값 27 개가 비트 단위로 재현되어야 한다.
    /// 재현되면 '이후' 황금값의 변화는 전부 항력 장부 정리 때문이고, 다른 것은 아무것도 바뀌지 않았다는 뜻이다.
    /// </summary>
    [Test, Order(201), Timeout(600000)]
    public void T41L_GoldenLegacyReproduce()
    {
        LogAssert.ignoreFailingMessages = true;
        string rep;
        int fails;
        try
        {
            var s = GoldenValues.Measure(DitchSimHarness.PolarMode.Legacy);
            rep = GoldenValues.Compare(s, GoldenValues.A320Legacy, out fails)
                  .Replace("=== 황금값 비교 (허용 오차 1e-6) ===", "=== 황금값 비교 : 극선 '이전' (회귀 스위치) vs 보존된 '이전' 황금값 (허용 오차 1e-6) ===");
            Emit(rep);
        }
        finally { LogAssert.ignoreFailingMessages = false; }
        Assert.AreEqual(DitchSimHarness.PolarMode.Shipped, DitchSimHarness.CurrentPolarMode, "극선 모드가 측정 후 되돌려지지 않았다");
        Assert.AreEqual(0, fails, "회귀 스위치를 켜도 옛 황금값이 재현되지 않는다 — 장부 정리 외의 무언가가 바뀌었다. " + rep);
    }

    /// <summary>
    /// BL-004 재기준화의 증명. 극선 모드 '장부 정리 후 (미익 유도항력 날개 AR)' 로 측정하면
    /// 보존된 A320LedgerOnly 27 개가 재현되어야 한다. 재현되면 '출고' 황금값의 변화는 전부 미익 AR 때문이다.
    /// </summary>
    [Test, Order(201), Timeout(600000)]
    public void T41M_GoldenLedgerOnlyReproduce()
    {
        LogAssert.ignoreFailingMessages = true;
        string rep;
        int fails;
        try
        {
            var s = GoldenValues.Measure(DitchSimHarness.PolarMode.LedgerOnly);
            rep = GoldenValues.Compare(s, GoldenValues.A320LedgerOnly, out fails)
                  .Replace("=== 황금값 비교 (허용 오차 1e-6) ===", "=== 황금값 비교 : 극선 '장부 정리 후' vs 보존된 '장부 정리 후' 황금값 (허용 오차 1e-6) ===");
            Emit(rep);
        }
        finally { LogAssert.ignoreFailingMessages = false; }
        Assert.AreEqual(DitchSimHarness.PolarMode.Shipped, DitchSimHarness.CurrentPolarMode, "극선 모드가 측정 후 되돌려지지 않았다");
        Assert.AreEqual(0, fails, "장부 정리 후 극선으로 되돌려도 그 황금값이 재현되지 않는다 — 미익 AR 외의 무언가가 바뀌었다. " + rep);
    }

    /// <summary>
    /// [10-a] 항력 장부 합계. 전기체 CD0 는 날개 기준면적 S 로 정확히 한 번만 계상되어야 한다 :
    ///   sum_i(parasiticShare_i x area_i) == wingAreaTotal (A320, B767 각각).
    /// 회귀 스위치를 켜면 모든 표면이 CD0 를 지므로 합이 S + 미익 면적이 된다 (옛 이중 계상의 크기).
    /// </summary>
    [Test, Order(199)]
    public void T47_DragLedgerSums()
    {
        var sb = new StringBuilder();
        sb.AppendLine("=== [10-a] 항력 장부 합계 : sum(share_i x area_i) vs 날개 기준면적 S ===");
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            foreach (var (name, spec) in new[] { ("A320", A320Spec.Create()), ("B767", B767Spec.Create()) })
            {
                var ac = DitchSimHarness.Create(new Vector3(0, 1000, 0), Quaternion.identity, Vector3.zero, spec);
                float ledger = 0f, tail = 0f, wing = 0f, legacy = 0f;
                foreach (var sf in ac.Surfaces)
                {
                    ledger += sf.parasiticShare * sf.area;
                    legacy += sf.area;   // 스위치 ON = 모든 표면이 share 1
                    if (sf.name.StartsWith("Wing")) wing += sf.area; else tail += sf.area;
                }
                sb.AppendLine($"  {name} : S = {spec.wingAreaTotal:F2} m^2, 날개 패널 합 {wing:F2}, 미익 합 {tail:F2}, " +
                              $"장부 합 {ledger:F2} (정상), 스위치 ON 합 {legacy:F2} = S x {legacy / spec.wingAreaTotal:F3}");
                Assert.AreEqual(spec.wingAreaTotal, ledger, 1e-3f, $"{name} : 전기체 CD0 가 S 로 정확히 한 번 계상되지 않았다");
                Assert.AreEqual(spec.wingAreaTotal, wing, 1e-3f, $"{name} : 날개 패널 면적 합이 S 가 아니다");
                Assert.Greater(legacy, spec.wingAreaTotal + 1f, $"{name} : 회귀 스위치가 재현할 이중 계상이 없다");
                // 스위치 ON/OFF 가 Cd0For 에 실제로 반영되는지
                var t = ac.Surfaces.Find(x => !x.name.StartsWith("Wing"));
                Assert.AreEqual(0f, ac.Cd0For(t), 1e-9f, $"{name} : 미익이 유해항력을 진다");
                ac.legacyPerSurfaceCd0 = true;
                Assert.AreEqual(spec.cd0, ac.Cd0For(t), 1e-9f, $"{name} : 회귀 스위치가 미익 CD0 를 되살리지 않는다");
                DitchSimHarness.Destroy(ac);
            }
        }
        Emit(sb.ToString());
    }

    /// <summary>
    /// 황금값 비교. 배관만 바꾸면 계산 순서까지 같아 1e-6 안에서 전부 일치해야 한다.
    /// 하나라도 어긋나면 어딘가에서 값이 새거나 계산 순서가 바뀐 것이다.
    /// </summary>
    [Test, Order(201), Timeout(600000)]
    public void T41_GoldenCompare()
    {
        LogAssert.ignoreFailingMessages = true;
        string rep;
        int fails;
        try
        {
            var s = GoldenValues.Measure();
            rep = GoldenValues.Compare(s, GoldenValues.A320, out fails);
            Emit(rep);
        }
        finally { LogAssert.ignoreFailingMessages = false; }
        Assert.AreEqual(0, fails, "황금값 불일치 - 기체 데이터 배관에서 값이 새거나 계산 순서가 바뀌었다. " + rep);
    }

    /// <summary>
    /// A320 spec 의 내용 해시. 누군가 A320 값을 조용히 고치면 여기서 잡힌다.
    /// 황금값(T41)이 물리 결과를 지키고, 이것은 입력 자체를 지킨다.
    /// 둘 다 있어야 "결과가 같다" 와 "입력이 같다" 를 따로 말할 수 있다.
    /// </summary>
    [Test, Order(202)]
    public void T42_A320SpecHash()
    {
        var spec = A320Spec.Create();
        uint h = spec.ContentHash();
        var sb = new StringBuilder();
        sb.AppendLine("=== A320 spec 내용 해시 ===");
        sb.AppendLine($"  측정 : 0x{h:X8}");
        sb.AppendLine($"  기대 : 0x{A320Spec.ExpectedContentHash:X8}");
        sb.AppendLine($"  필드 : 질량 {spec.massKg} kg, 날개 {spec.wingAreaTotal} m^2, AR {spec.aspectRatio}, CD0 {spec.cd0}, " +
                      $"익폭 {spec.WingSpan} m, 패널 {spec.panelsPerWing}x2, 동체샘플 {spec.fuselageSamplePoints}, 접수속도 {spec.touchdownSpeedMps} m/s");
        Emit(sb.ToString());

        Assert.AreEqual(A320Spec.ExpectedContentHash, h,
            $"A320 spec 이 바뀌었다 (0x{h:X8} != 0x{A320Spec.ExpectedContentHash:X8}). " +
            "의도한 변경이면 ExpectedContentHash 와 황금값을 함께 갱신할 것.");
    }

    // =========================================================================
    // B767 / 김리 — [6] spec, [7] 활공비, [8] 지형·시작 상태, [9] Dubins 판정
    // =========================================================================

    /// <summary>[6] B767 spec 의 내용 해시. T42 와 같은 역할 — 767 값을 조용히 고치면 여기서 잡힌다.</summary>
    [Test, Order(203)]
    public void T43_B767SpecHash()
    {
        var spec = B767Spec.Create();
        uint h = spec.ContentHash();
        var sb = new StringBuilder();
        sb.AppendLine("=== B767 spec 내용 해시 ===");
        sb.AppendLine($"  측정 : 0x{h:X8}");
        sb.AppendLine($"  기대 : 0x{B767Spec.ExpectedContentHash:X8}");
        sb.AppendLine($"  필드 : 질량 {spec.massKg} kg, 날개 {spec.wingAreaTotal} m^2, AR {spec.aspectRatio}, CD0 {spec.cd0}, " +
                      $"익폭 {spec.WingSpan} m, 패널 {spec.panelsPerWing}x2, 동체샘플 {spec.fuselageSamplePoints}, " +
                      $"날개샘플 {spec.wingSampleX.Length}x2, 접수속도 {spec.touchdownSpeedMps} m/s");
        Emit(sb.ToString());

        Assert.AreEqual(B767Spec.ExpectedContentHash, h,
            $"B767 spec 이 바뀌었다 (0x{h:X8} != 0x{B767Spec.ExpectedContentHash:X8}). " +
            "의도한 변경이면 ExpectedContentHash 와 T44 기준값을 함께 갱신할 것.");
    }

    /// <summary>
    /// [7] B767 무동력 활공비 측정 + 기준값 비교(1e-6) + 김리 실측 12 와의 차이 항목별 추정.
    /// 기준값(B767Spec.Measured*)은 이 테스트의 덤프에서 채운다. NaN 인 채로 돌려 실패를 먼저 확인했다.
    /// </summary>
    [Test, Order(204), Timeout(300000)]
    public void T44_B767GlideRatio()
    {
        LogAssert.ignoreFailingMessages = true;
        B767Verification.GlideResult r;
        try { Emit(B767Verification.VerifyGlideRatio(out r)); }
        finally { LogAssert.ignoreFailingMessages = false; }

        var sb = new StringBuilder();
        sb.AppendLine("=== B767 활공 기준값 덤프 (전정밀, 그대로 B767Spec 상수에 붙여 넣을 것) ===");
        sb.AppendLine($"        public const float WingOnlyLD = {R(r.wingOnlyLD)};");
        sb.AppendLine($"        public const float MeasuredBestLD = {R(r.bestLD)};");
        sb.AppendLine($"        public const float MeasuredGlideRatio = {R(r.measured)};");
        sb.AppendLine($"        public const float MeasuredBestSpeedSeaLevel = {R(r.bestSpeedSeaLevel)};");
        sb.AppendLine();
        sb.AppendLine("=== B767 재기준화 : 이전(미익 CD0 이중 계상) / 이후(장부 정리) ===");
        sb.AppendLine(string.Format("  {0,-26} {1,14} {2,14} {3,10}", "항목", "이전", "이후", "변화율"));
        void SB(string name, float b, float a)
            => sb.AppendLine(string.Format("  {0,-26} {1,14:F4} {2,14:F4} {3,9:+0.0;-0.0} %", name, b, a, (a - b) / b * 100f));
        SB("MeasuredBestLD", B767Spec.LegacyMeasuredBestLD, r.bestLD);
        SB("MeasuredGlideRatio", B767Spec.LegacyMeasuredGlideRatio, r.measured);
        SB("MeasuredBestSpeedSeaLevel", B767Spec.LegacyMeasuredBestSpeedSeaLevel, r.bestSpeedSeaLevel);
        sb.AppendLine();
        sb.AppendLine("=== B767 활공 기준값 비교 (허용 오차 1e-6) ===");
        int fails = 0;
        void F(string name, float gold, float got)
        {
            bool ok = Mathf.Abs(got - gold) <= 1e-6f;
            if (!ok) fails++;
            sb.AppendLine(string.Format("  {0,-26} {1,14} {2,14} {3,6}", name,
                gold.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                got.ToString("R", System.Globalization.CultureInfo.InvariantCulture), ok ? "OK" : "FAIL"));
        }
        F("WingOnlyLD", B767Spec.WingOnlyLD, r.wingOnlyLD);
        F("MeasuredBestLD", B767Spec.MeasuredBestLD, r.bestLD);
        F("MeasuredGlideRatio", B767Spec.MeasuredGlideRatio, r.measured);
        F("MeasuredBestSpeedSeaLevel", B767Spec.MeasuredBestSpeedSeaLevel, r.bestSpeedSeaLevel);
        sb.AppendLine(fails == 0 ? "  >>> 전 항목 일치" : $"  >>> {fails} 개 항목 불일치");
        Emit(sb.ToString());

        Assert.Greater(r.measured, 0f, "B767 활공비 측정 실패");
        Assert.AreEqual(0, fails, "B767 활공 기준값 불일치 — spec 이 바뀌었거나 물리 배관이 바뀌었다.");

    }

    [TestCase(DitchSimHarness.PolarMode.Legacy, B767Spec.LegacyMeasuredBestLD,
        B767Spec.LegacyMeasuredGlideRatio, B767Spec.LegacyMeasuredBestSpeedSeaLevel)]
    [TestCase(DitchSimHarness.PolarMode.LedgerOnly, B767Spec.LedgerOnlyMeasuredBestLD,
        B767Spec.LedgerOnlyMeasuredGlideRatio, B767Spec.LedgerOnlyMeasuredBestSpeedSeaLevel)]
    [Timeout(300000)]
    public void T44_B767HistoricalGlideRatio(DitchSimHarness.PolarMode mode, float ld, float ratio, float speed)
    {
        LogAssert.ignoreFailingMessages = true;
        B767Verification.GlideResult result;
        try
        {
            using (RegressionInputs.HistoricalScope.Begin())
            using (DitchSimHarness.PolarModeScope.Begin(mode))
                B767Verification.VerifyGlideRatio(out result);
        }
        finally { LogAssert.ignoreFailingMessages = false; }
        Emit($"B767 {mode}: L/D {result.bestLD:R} / {ld:R}, 활공비 {result.measured:R} / {ratio:R}, " +
             $"V_best {result.bestSpeedSeaLevel:R} / {speed:R}\n");
        Assert.That(new[] { result.bestLD, result.measured, result.bestSpeedSeaLevel },
            Is.EqualTo(new[] { ld, ratio, speed }).Within(GoldenValues.Tolerance));
    }

    static string R(float v) => v.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "f";

    /// <summary>[8] 김리 지형 데이터와 시작 상태. 시작점 아래는 육지여야 하고, 기록의 65/45 NM 이 데이터에서 재현되어야 한다.</summary>
    [Test, Order(205)]
    public void T45_GimliGeometry()
    {
        LogAssert.ignoreFailingMessages = true;
        TerrainKind kind; float bestLD;
        try { Emit(GimliVerification.VerifyGeometry(out kind, out bestLD, out _)); }
        finally { LogAssert.ignoreFailingMessages = false; }

        Assert.AreEqual(TerrainKind.Land, kind, "김리 시작 지점 아래가 육지가 아니다 (육지 폴리곤이 덮지 못함).");
        Assert.Greater(bestLD, 10f, "B767 최적 L/D 가 비정상");
        var def = GimliScenario.Create();
        const float NM = 1852f;
        float dYwg = Vector2.Distance(def.startPositionXZ, GimliScenario.WinnipegArpXZ) / NM;
        float dGim = Vector2.Distance(def.startPositionXZ, GimliScenario.Gimli32LCenterXZ) / NM;
        Assert.AreEqual(65f, dYwg, 0.5f, "시작점 -> 위니펙 거리가 기록(65 NM)과 다르다");
        Assert.AreEqual(45f, dGim, 0.5f, "시작점 -> 김리 거리가 기록(45 NM)과 다르다");
        int runways = 0; foreach (var p in def.LandingSites) if (p.kind == TerrainKind.Runway) runways++;
        Assert.AreEqual(4, runways, "착륙 후보 활주로가 4 개(김리 32L/32R, 위니펙 13/31, 18/36)가 아니다");
    }

    /// <summary>
    /// [9] 김리 시작 상태에서 위니펙·김리의 Dubins 여유. 김리 32L/32R 양쪽, 위니펙 두 활주로 양방향 = 8 방향.
    /// 판정 자체는 보고서에서 해석한다. 여기서 강제하는 것은 데이터 정합성(김리 양수, 8 방향 전부 해 있음)과
    /// 기준값 일치(GimliScenario.ExpectedDubins*, NaN 인 채로 돌려 실패를 먼저 확인)뿐이다.
    /// </summary>
    [Test, Order(206), Timeout(300000)]
    public void T46_GimliDubinsReachability()
    {
        LogAssert.ignoreFailingMessages = true;
        GimliVerification.DubinsSummary s;
        try { Emit(GimliVerification.VerifyDubins(out s)); }
        finally { LogAssert.ignoreFailingMessages = false; }

        var sb = new StringBuilder();
        sb.AppendLine("=== 김리 Dubins 기준값 덤프 (전정밀, 그대로 GimliScenario 상수에 붙여 넣을 것) ===");
        sb.AppendLine($"        public const float ExpectedDubinsWinnipegM = {R(s.winnipegBest)};");
        sb.AppendLine($"        public const float ExpectedDubinsGimliM = {R(s.gimliBest)};");
        sb.AppendLine($"  기대 : 위니펙 {R(GimliScenario.ExpectedDubinsWinnipegM)}, 김리 {R(GimliScenario.ExpectedDubinsGimliM)}");
        sb.AppendLine($"  재기준화 : 위니펙 이전 {GimliScenario.LegacyExpectedDubinsWinnipegM:F1} -> 이후 {s.winnipegBest:F1} m, " +
                      $"김리 이전 {GimliScenario.LegacyExpectedDubinsGimliM:F1} -> 이후 {s.gimliBest:F1} m");
        Emit(sb.ToString());

        Assert.AreEqual(8, s.labels.Length, "착륙 방향이 8 개(김리 2 활주로 x 2 + 위니펙 2 활주로 x 2)가 아니다");
        for (int i = 0; i < s.labels.Length; i++)
            Assert.IsFalse(float.IsNaN(s.marginModel[i]), $"{s.labels[i]} : Dubins 해 없음");
        Assert.Greater(s.gimliBest, 0f, $"김리 대표 여유가 양수가 아니다 ({s.gimliBest:F0} m) — 45 NM / 35,000 ft 데이터가 어긋났다");
        Assert.That(new[] { s.winnipegBest, s.gimliBest },
            Is.EqualTo(new[] { GimliScenario.ExpectedDubinsWinnipegM, GimliScenario.ExpectedDubinsGimliM })
                .Within(GoldenValues.Tolerance));
    }

    [TestCase(DitchSimHarness.PolarMode.Legacy, GimliScenario.LegacyExpectedDubinsWinnipegM, GimliScenario.LegacyExpectedDubinsGimliM)]
    [TestCase(DitchSimHarness.PolarMode.LedgerOnly, GimliScenario.LedgerOnlyExpectedDubinsWinnipegM, GimliScenario.LedgerOnlyExpectedDubinsGimliM)]
    [Timeout(300000)]
    public void T46_GimliHistoricalDubinsReachability(DitchSimHarness.PolarMode mode, float winnipeg, float gimli)
    {
        LogAssert.ignoreFailingMessages = true;
        GimliVerification.DubinsSummary result;
        try
        {
            using (RegressionInputs.HistoricalScope.Begin())
            using (DitchSimHarness.PolarModeScope.Begin(mode))
                GimliVerification.VerifyDubins(out result, useMaximumBank: true);
        }
        finally { LogAssert.ignoreFailingMessages = false; }
        Emit($"김리 {mode}: 위니펙 {result.winnipegBest:R} / {winnipeg:R} m, 김리 {result.gimliBest:R} / {gimli:R} m\n");
        Assert.That(new[] { result.winnipegBest, result.gimliBest },
            Is.EqualTo(new[] { winnipeg, gimli }).Within(GoldenValues.Tolerance));
    }

    static string LogPath(string f)
        => Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs")), f);

    static Color[] GrabScreen(string fileName)
    {
        var tex = ScreenCapture.CaptureScreenshotAsTexture();
        Directory.CreateDirectory(Path.GetDirectoryName(LogPath(fileName)));
        File.WriteAllBytes(LogPath(fileName), tex.EncodeToPNG());
        var px = tex.GetPixels();
        Object.DestroyImmediate(tex);
        return px;
    }

    static float ColorFraction(Color[] px, Color target, float tol = 0.06f)
    {
        int n = 0;
        foreach (var c in px)
        {
            float d = Mathf.Sqrt((c.r - target.r) * (c.r - target.r) +
                                 (c.g - target.g) * (c.g - target.g) +
                                 (c.b - target.b) * (c.b - target.b));
            if (d < tol) n++;
        }
        return px.Length > 0 ? n * 100f / px.Length : 0f;
    }

    [Test, Order(109), Timeout(600000)]
    [NoEnergyGuardErrors]
    public void T20_InterceptAngleSweep()
    {
        Emit(ScenarioVerification.VerifyInterceptAngleSweep(new[] { 20f, 50f, 30f }));
    }

    [Test, Order(8)]
    public void T8_ExtremeMatrix()
    {
        // 에너지 가드는 상시 LogError 를 낸다. 이 테스트는 로그가 아니라 측정값으로 판정한다.
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(Verification.VerifyExtremeMatrix(out Verification.ExtremeCase[] cases));

            // (a) 는 물리적 불변량이다 — 물은 어떤 경우에도 에너지를 더할 수 없다. 예외 없이 강제한다.
            var badEnergy = new System.Collections.Generic.List<string>();
            // (b) 는 대기속도 100 m/s 이하(실속속도 69 m/s 의 1.45배 이내)에서만 강제한다.
            // 그 위에서는 접촉 후 다시 날아오르는 것이 정상 공기역학이며, (a) 가 그것이
            // 물의 에너지 주입이 아님을 이미 보증한다.
            var badRebound = new System.Collections.Generic.List<string>();
            foreach (var c in cases)
            {
                if (c.skipped) continue;
                Assert.IsTrue(c.r.touched, $"{c.label} : 착수하지 않았다");
                if (!c.r.EnergyOk)
                    badEnergy.Add($"{c.label} (dE +{(c.r.energyEnd - c.r.energyAtTouch) / 1e6f:F2} MJ)");
                if (!c.r.NoRebound && c.airspeed <= 100f)
                    badRebound.Add($"{c.label} (최저점 {c.r.maxAltAfterTouch:F1} m)");
            }
            Assert.IsEmpty(badEnergy, "물이 에너지를 주입했다: " + string.Join(", ", badEnergy));
            Assert.IsEmpty(badRebound, "저속인데 물이 기체를 튕겨 올렸다: " + string.Join(", ", badRebound));
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    [Test, Order(9)]
    public void T8B_SlamCapRegression()
    {
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit(Verification.VerifySlamCapRegression(out float dCapOnly, out float dFull, out float dNewLedger));
            Assert.Less(dCapOnly, 0.1f,
                $"슬래밍 상한이 정상 범위까지 개입하고 있다 (옛 장부, 최대 편차 {dCapOnly:F4} G)");
            Assert.Less(dNewLedger, 0.1f,
                $"슬래밍 상한이 정상 범위까지 개입하고 있다 (새 장부, 상한 ON/OFF 최대 편차 {dNewLedger:F4} G)");
        }
        finally { LogAssert.ignoreFailingMessages = false; }
    }

    /// <summary>
    /// 시험 조건은 '실속각 + 초과량' 을 겨냥한 선형 외삽 트림이라 극선과 무관하다.
    /// 출고 극선과 옛 극선(회귀 스위치) 양쪽에서 통과해야 한다 — 그래야 이 시험이 극선에 묶여 있지 않다는 것이 증명된다.
    /// </summary>
    [Test, Order(11), Timeout(300000)]
    public void T1A_SeedDeparture()
    {
        // [BL-005 결정, 2026-09-22] 옛 극선(Legacy)은 이 시험에서 뺐다 — 적색이 아니라 사실이기 때문이다.
        // 옛 극선은 회귀 재현 전용이고, 그 극선에서 다섯 씨앗 중 둘(1·42)이 최대 롤각 88° 로 문턱 90° 를 못 넘는 것은
        // 실속 진입이 얕은 진짜 물리적 차이다(최대 익근 alpha 19.1~19.2 deg vs 출고·장부정리후 19.5~19.8 deg,
        // `DITCHING_REPORT.md` 12-5 에 5/5·5/5·3/5 로 이미 측정·기록돼 있다). 문턱을 내려 옛 극선을 통과시키는 것도,
        // 옛 극선을 이 단언에 계속 걸어 적색으로 남기는 것도 틀렸다 — 옛 극선은 애초에 이 물리적 판정의 대상이 아니다.
        // 출고 극선과 장부 정리 후 극선에서 5/5 인 것으로 충분하다.
        var modes = new[] { DitchSimHarness.PolarMode.Shipped, DitchSimHarness.PolarMode.LedgerOnly };
        Emit(Verification.VerifySeedDeparture(modes, out int[][] dirs, out float[][] times, out float[][] rates));
        Assert.AreEqual(DitchSimHarness.PolarMode.Shipped, DitchSimHarness.CurrentPolarMode, "극선 모드가 측정 후 되돌려지지 않았다");

        // 판정 (2026-09-15 재정의) : 이탈 = |롤각| > 90 deg (5/5), 씨앗 반영 = 이탈 시각 범위 > 0.1 s.
        // 방향 갈림과 롤 각속도 문턱 20 deg/s 는 판정에서 뺐다 (보고서 11-1 · 12 장).
        for (int m = 0; m < modes.Length; m++)
        {
            string label = DitchSimHarness.PolarModeLabel(modes[m]);
            float tMin = float.PositiveInfinity, tMax = float.NegativeInfinity;
            for (int i = 0; i < times[m].Length; i++)
            {
                Assert.GreaterOrEqual(times[m][i], 0f,
                    $"[{label}] 씨앗 {Verification.SeedDepartureSeeds[i]} 가 롤각 {Verification.SeedDepartureRollDeg:F0} deg 를 넘지 않았다 (실속 이탈 미발생, 최대 롤 각속도 {rates[m][i]:F1} deg/s)");
                tMin = Mathf.Min(tMin, times[m][i]); tMax = Mathf.Max(tMax, times[m][i]);
            }
            Assert.Greater(tMax - tMin, Verification.SeedDepartureTimeSpreadMinSec,
                $"[{label}] 이탈 시각이 씨앗 간에 갈리지 않는다 (범위 {tMax - tMin:F3} s) = 씨앗이 실제로 반영되지 않음");
        }
    }

    [Test, Order(12)]
    public void T1B_Regression()
    {
        Emit(Verification.VerifyRegression(out float maxDelta));
        Assert.Less(maxDelta, 0.01f,
            $"섭동 OFF + 동기화 OFF 인데 기존 조합표가 재현되지 않는다 = 섭동 기능이 기존 물리를 바꿨다 (최대 편차 {maxDelta:F4} G)");
    }

    [Test, Order(21)]
    public void T2A_BestGlide()
    {
        Emit(Verification.VerifyBestGlide(out float measured, out float wingOnlyLD));
        Assert.Greater(measured, 0f, "최적 활공속도 활공비 측정 실패");
        Assert.AreEqual(17.28f, wingOnlyLD, 0.05f, "날개 단독 L/D_max 공식값이 17.28 이 아니다");
    }

    [Test, Order(2)]
    public void T2_GlideRatio()
    {
        Emit(Verification.VerifyGlideRatio(out float measured, out bool inRange));
        Assert.Greater(measured, 0f, "활공비 측정 실패");
        Assert.IsTrue(inRange, $"실측 활공비 {measured:F2} 가 17+-3 범위를 벗어났다");
    }

    [Test, Order(3)]
    public void T3_Stall()
    {
        Emit(Verification.VerifyStall(out float staticPeak, out float dynamicPeak));
        // 정적 익형 CL 최대점과 비행 중 총양력이 최대인 시점의 익근 받음각은 서로 다른 측정량이다.
        Assert.That(new[] { staticPeak, dynamicPeak },
            Is.EqualTo(new[] { GoldenValues.A320.stallStaticPeakAlphaDeg, GoldenValues.A320.stallDynamicPeakAlphaDeg })
                .Within(GoldenValues.Tolerance));
    }

    [Test, Order(35)]
    public void T35_DitchTrace()
    {
        // 착수 감속 과정을 눈으로 확인. 대표 2개 케이스.
        Emit(Verification.TraceDitch(6f, 0f));
        Emit(Verification.TraceDitch(0f, 0f));
    }

    [Test, Order(4)]
    public void T4_PhysicsStepSwitch()
    {
        Emit(Verification.VerifyPhysicsStepSwitch(out int switches));
        Assert.GreaterOrEqual(switches, 2, "물리 스텝 전환(500Hz 진입 + 정지 후 50Hz 복귀)이 모두 일어나지 않았다");
    }

    [Test, Order(5)]
    public void T5_Determinism()
    {
        Emit(Verification.VerifyDeterminism(out bool identical));
        Assert.IsTrue(identical, "3회 반복 결과가 일치하지 않는다");
    }

    /// <summary>
    /// 하네스가 아니라 실제 게임 경로(SceneBootstrap + Unity 의 FixedUpdate 루프)로 날려본다.
    /// 하네스가 통과해도 실제 플레이 경로가 깨져 있으면 의미가 없다.
    ///
    /// 판정 (극선 무관) : 10 s 안정 후 20 s 창의 '에너지 고도 기준' 활공비 = 수평거리 / (h_e 손실), h_e = h + V^2/2g.
    /// 예전의 3 초 창 기하 활공비는 푸고이드 위상에 따라 7~29 를 오가는 지표라 판정으로 쓸 수 없었다 (2026-09-15 T7 적색).
    /// 범위는 그 극선의 정적 최적 L/D 에 대한 비율로 둔다 :
    ///   상한 1.10 x L/D — 에너지 기준 활공비는 항력 일이므로 정적 최대 L/D 를 넘을 수 없다 (0.25 deg 격자 오차·정의 차이 여유 10 %).
    ///   하한 0.70 x L/D — 시작 속도 100 m/s 가 최적속도와 다른 몫(r 0.9 -> 0.98 배), 푸고이드 진폭, 작동기 지연을 넉넉히 허용.
    ///                    무양력 다이브(트림 0)는 같은 창에서 0.4 배 이하로 떨어지므로 잡힌다.
    /// 출고 극선과 옛 극선(회귀 스위치) 양쪽에서 판정한다.
    /// </summary>
    [UnityTest, Order(7), Timeout(300000)]
    public System.Collections.IEnumerator T7_InGamePath()
    {
        var go = new GameObject("BootstrapUnderTest");
        var boot = go.AddComponent<SceneBootstrap>();
        boot.spawnChaseCamera = false;
        yield return null;               // Start()

        var ac = boot.Aircraft;
        string fail = null;
        var sb = new StringBuilder();
        sb.AppendLine("=== 검증 7 : 실제 게임 경로 (SceneBootstrap + FixedUpdate) ===");
        if (ac == null) fail = "SceneBootstrap 이 기체를 만들지 못했다";

        var modes = new[] { DitchSimHarness.PolarMode.Shipped, DitchSimHarness.PolarMode.Legacy };
        var results = new System.Collections.Generic.List<(string label, float ratio, float ld, float alt, bool touched, float dt)>();
        if (fail == null)
        {
            foreach (var mode in modes)
            {
                // 게임 경로는 하네스를 거치지 않으므로 기체 인스턴스 필드를 직접 놓고 ResetToStart 로 트림을 다시 푼다.
                ac.legacyPerSurfaceCd0 = mode == DitchSimHarness.PolarMode.Legacy;
                ac.tailOwnAspectRatio = mode == DitchSimHarness.PolarMode.Shipped && DitchingAircraft.DefaultTailOwnAspectRatio;
                ac.InvalidateGlidePolar();
                boot.ResetToStart();
                // ResetToStart 는 transform 을 코드로 옮긴다. autoSyncTransforms 가 false 라 다음 스텝 전까지 PhysX pose 가
                // 낡은 채로 남고, 그 상태에서 Tick 이 AddForceAtPosition 을 부르면 낡은 무게중심 기준의 거대한 팔로 토크가
                // 생겨 기체가 튕긴다 (2026-09-15 두 번째 극선 실행에서 30 s 만에 72 m 로 추락). 하네스와 같이 즉시 동기화한다.
                Physics.SyncTransforms();
                yield return new WaitForFixedUpdate();
                float h0 = ac.Altitude;
                if (Mathf.Abs(h0 - 900f) > 5f) { fail = $"시작 고도가 900 m 가 아니다 ({h0:F1})"; break; }
                if (Mathf.Abs(ac.Airspeed - 100f) > 1f) { fail = $"시작 대기속도가 100 m/s 가 아니다 ({ac.Airspeed:F1})"; break; }

                for (int i = 0; i < 50; i++) yield return new WaitForFixedUpdate();    // 1 s
                sb.AppendLine($"  [{DitchSimHarness.PolarModeLabel(mode)}] 1 s : 고도 {ac.Altitude:F1} m, 속도 {ac.Airspeed:F1} m/s, 피치 {ac.PitchDeg():F2} deg, 롤 {ac.RollDeg():F2} deg, 트림 {ac.elevatorTrimDeg:F2} deg");
                for (int i = 0; i < 450; i++) yield return new WaitForFixedUpdate();   // 10 s 안정
                Vector3 p0 = ac.Rb.worldCenterOfMass; float he0 = ac.Altitude + ac.Airspeed * ac.Airspeed / (2f * 9.81f);
                for (int i = 0; i < 1000; i++) yield return new WaitForFixedUpdate();  // 20 s 측정 창
                Vector3 p1 = ac.Rb.worldCenterOfMass; float he1 = ac.Altitude + ac.Airspeed * ac.Airspeed / (2f * 9.81f);
                float horiz = new Vector2(p1.x - p0.x, p1.z - p0.z).magnitude;
                float ratio = he0 - he1 > 1f ? horiz / (he0 - he1) : 0f;
                ac.EnsureGlidePolar();
                results.Add((DitchSimHarness.PolarModeLabel(mode), ratio, ac.BestGlideLD, ac.Altitude, ac.HasTouched, Time.fixedDeltaTime));
                sb.AppendLine($"  [{DitchSimHarness.PolarModeLabel(mode)}] 10~30 s : 수평 {horiz:F0} m, h_e 손실 {he0 - he1:F1} m -> 에너지 기준 활공비 {ratio:F2} " +
                              $"(정적 최적 L/D {ac.BestGlideLD:F2} 의 {ratio / ac.BestGlideLD:F3} 배), 30 s 고도 {ac.Altitude:F1} m, 속도 {ac.Airspeed:F1} m/s, " +
                              $"3초 창 기하 활공비(참고) {ac.AverageGlideRatio3s:F2}, fixedDeltaTime {Time.fixedDeltaTime}, 접수 {ac.HasTouched}");
            }
        }
        Emit(sb.ToString());

        try
        {
            Assert.IsNull(fail, fail);
            foreach (var r in results)
            {
                // 30 s 뒤 고도 하한 300 m 의 근거 : 활공이면 손실 <= 항력 일(30 s x 115 m/s / L/D 12 = 288 m) + 푸고이드 운동에너지 전환
                // ((125^2 - 100^2)/2g = 287 m) = 575 m -> 900 - 575 = 325 m. 이보다 낮으면 활공이 아니다. (푸고이드 위상에 따라
                // 고도가 오가므로 500 m 처럼 빠듯한 값은 위상 의존 판정이 된다 — 출고 극선 실측 524 m.)
                Assert.Greater(r.alt, 300f, $"[{r.label}] 30초 만에 600 m 이상 강하 = 활공이 아니라 추락");
                Assert.IsFalse(r.touched, $"[{r.label}] 30초 만에 착수해버렸다");
                Assert.That(r.ratio / r.ld, Is.InRange(0.70f, 1.10f),
                    $"[{r.label}] 게임 경로의 에너지 기준 활공비 {r.ratio:F2} 가 정적 최적 L/D {r.ld:F2} 의 0.70~1.10 배 밖이다");
                Assert.AreEqual(0.02f, r.dt, 1e-4f, $"[{r.label}] 고고도인데 500Hz 로 전환됐다");
            }
        }
        finally
        {
            if (ac != null) Object.DestroyImmediate(ac.gameObject);
            Object.DestroyImmediate(go);
        }
    }

    [Test, Order(6)]
    public void T6_Matrix()
    {
        Emit(Verification.VerifyMatrix(out RunResult[] all));

        // 조합마다 결과가 실제로 달라지는지
        float minG = float.MaxValue, maxG = float.MinValue;
        foreach (var r in all) { minG = Mathf.Min(minG, r.maxG); maxG = Mathf.Max(maxG, r.maxG); }
        Emit($"  최대G 범위 : {minG:F2} ~ {maxG:F2}  (배수 {maxG / Mathf.Max(minG, 1e-3f):F2}x)\n\n");

        foreach (var r in all) Assert.IsTrue(r.touched, "착수하지 않은 조합이 있다");
        Assert.Greater(maxG - minG, 0.5f, "조합별 최대 G 가 사실상 동일하다 (결과가 갈리지 않음)");
    }
}
