using System;
using System.Collections;
using System.IO;
using System.Security.Cryptography;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

public class LandingGearDragTests
{
    [SetUp]
    public void AssertNoAircraftOrGlobalOverrides() => PlayModeIsolationAudit.AssertCleanSetup();

    // 기어 구현 전 코드(1739397)에서 채록한 B767 무풍 지문. A320 지문은 WindPhysicsTests 가 지킨다.
    const string B767PreGearSha256 = "F677FFD69280771AED755EFE91B63B3932A1B9FDF92F2BAEF2937E33451530E9";
    // §41-2 의 값. 제원 해시에 넣지 않으므로 여기서 고정한다.
    const float B767CleanDeltaCd = 0.02236161f;
    const float B767FullFlapDeltaCd = 0.01218322f;

    [Test]
    public void GearDownWithAirborneDragAddsTheB767Increment()
    {
        var off = OneStep(false);
        var on = OneStep(true);
        float rho = Atmosphere.Density(1000f);
        float expectedN = 0.5f * rho * off.before.sqrMagnitude * 283.3f * B767CleanDeltaCd;
        float measuredN = -Vector3.Dot(on.after - off.after, off.before.normalized) * off.massKg / off.dt;
        TestContext.WriteLine(FormattableString.Invariant($"gear-increment|{measuredN:R}|{expectedN:R}"));
        Assert.That(measuredN, Is.EqualTo(expectedN).Within(expectedN * 0.01f));
        // COM 에 작용하므로 같은 스텝의 각속도는 달라지지 않는다.
        Assert.That((on.angular - off.angular).magnitude, Is.LessThan(1e-6f));
    }

    static (Vector3 before, Vector3 after, Vector3 angular, float massKg, float dt) OneStep(bool airborneDrag)
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        var velocity = new Vector3(0f, -3f, 100f);
        var aircraft = DitchSimHarness.Create(new Vector3(0f, 1000f, 0f), Quaternion.identity, velocity,
            B767Spec.Create());
        try
        {
            aircraft.ConfigureGear(new LandingGearData { airborneDrag = airborneDrag });
            aircraft.CommandGear(true);
            Assert.That(DitchSimHarness.Step(aircraft, new RunResult()), Is.True);
            return (velocity, aircraft.Rb.linearVelocity, aircraft.Rb.angularVelocity, aircraft.Rb.mass,
                aircraft.SimTime);
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    public void GearDragOffOrGearUpKeepsThePreGearTrajectory(bool airborneDrag, bool down)
    {
        Assert.That(FlyB767(aircraft => Configure(aircraft, airborneDrag, down)), Is.EqualTo(B767PreGearSha256));
    }

    // 지문 시험이 항력을 실제로 감지하는지 확인하는 대조.
    [Test]
    public void AirborneGearDragChangesTheTrajectory()
    {
        Assert.That(FlyB767(aircraft => Configure(aircraft, true, true)), Is.Not.EqualTo(B767PreGearSha256));
    }

    static void Configure(DitchingAircraft aircraft, bool airborneDrag, bool down)
    {
        aircraft.ConfigureGear(new LandingGearData { airborneDrag = airborneDrag });
        if (down) aircraft.CommandGear(true);
    }

    [Test]
    public void GearDataKeepsEstimatesSeparateAndLeavesA320Empty()
    {
        var profile = B767Spec.Create().landingGearDrag;
        Assert.That(profile.cleanFlapDeltaCd, Is.EqualTo(B767CleanDeltaCd));
        Assert.That(profile.fullFlapDeltaCd, Is.EqualTo(B767FullFlapDeltaCd));
        Assert.That(profile.isEstimate, Is.True);
        Assert.That(A320Spec.CreateA320214().landingGearDrag, Is.Null);
    }

    [Test]
    public void UnsupportedGearStatesAddNoForceAndResetClearsThem()
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();

        // 김리 사고 형상 : 주기어 잠금, 전방기어 미잠금. 계수가 없다.
        var gimli = GimliScenario.Create();
        gimli.landingGear.airborneDrag = true;
        CheckUnsupported(DitchSimHarness.CreateScenario(gimli), GearLegState.DownUnlocked);

        // A320 은 계수가 없다.
        var hudson = HudsonScenario.Create();
        hudson.landingGear.airborneDrag = true;
        CheckUnsupported(DitchSimHarness.CreateScenario(hudson), GearLegState.DownLocked);

        static void CheckUnsupported(DitchingAircraft aircraft, GearLegState expectedNose)
        {
            try
            {
                for (int repeat = 0; repeat < 2; repeat++)
                {
                    Assert.That(aircraft.GearCommandDown, Is.False);
                    Assert.That(aircraft.GearState.IsAll(GearLegState.UpLocked), Is.True);
                    aircraft.CommandGear(true);
                    Assert.That(aircraft.GearState.nose, Is.EqualTo(expectedNose));
                    Assert.That(aircraft.GearState.leftMain, Is.EqualTo(GearLegState.DownLocked));
                    Assert.That(aircraft.GearDragDataMissing, Is.True);
                    Assert.That(DitchSimHarness.Step(aircraft, new RunResult()), Is.True);
                    Assert.That(aircraft.LastGearDragN, Is.Zero);
                    aircraft.ResetRun();
                }
            }
            finally { DitchSimHarness.Destroy(aircraft); }
        }
    }

    [UnityTearDown]
    public IEnumerator UnloadFlightScene()
    {
        var scene = SceneManager.GetSceneByName("Hudson1549");
        if (!scene.isLoaded) yield break;
        foreach (var root in scene.GetRootGameObjects()) root.SetActive(false);
        if (SceneManager.sceneCount == 1) SceneManager.CreateScene("LandingGearTestsEmpty");
        yield return SceneManager.UnloadSceneAsync(scene);
    }

    // 게임의 G 동작과 리셋이 기체의 같은 상태를 바꾸고, 경고 입력이 그 실제 상태를 읽는지 본다.
    // 배치 실행에서는 가상 키 이벤트가 게임 프레임에 닿지 않아 키가 부르는 메서드를 직접 호출한다.
    [UnityTest]
    public IEnumerator GearCommandAndResetShareOneStateInTheScene()
    {
        yield return SceneManager.LoadSceneAsync("Hudson1549", LoadSceneMode.Single);
        yield return null;
        var runner = Object.FindFirstObjectByType<ScenarioRunner>();
        var aircraft = runner.Aircraft;

        runner.ResetToStart();
        Expect(false);
        foreach (bool expected in new[] { true, false, true })
        {
            runner.ToggleGearCommand();
            Expect(expected);
        }
        runner.ResetToStart();
        Expect(false);

        void Expect(bool down)
        {
            Assert.That(aircraft.GearCommandDown, Is.EqualTo(down));
            Assert.That(aircraft.GearDownAndLocked, Is.EqualTo(down));
            Assert.That(runner.FlightAlerts.GearDown, Is.EqualTo(down));
            Assert.That(aircraft.airborneGearDrag, Is.False, "공중 기어 항력은 기본 꺼짐이다.");
        }
    }

    // 접지 전 공중 구간과 접수·정지까지 모든 물리 스텝의 상태를 해시한다.
    static string FlyB767(Action<DitchingAircraft> configure)
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        using var polar = DitchSimHarness.PolarModeScope.Begin(DitchSimHarness.PolarMode.Shipped);
        using var bytes = new MemoryStream();
        using var output = new BinaryWriter(bytes);
        var aircraft = DitchSimHarness.Create(new Vector3(0f, 60f, 0f), Quaternion.Euler(-8f, 0f, 0f),
            new Vector3(0f, -3f, 75f), B767Spec.Create());
        try
        {
            configure?.Invoke(aircraft);
            var result = new RunResult();
            Write(output, aircraft);
            while (!aircraft.HasStopped && aircraft.SimTime < 60f)
            {
                Assert.That(DitchSimHarness.Step(aircraft, result), Is.True);
                Write(output, aircraft);
            }
            output.Flush();
            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-", "");
            TestContext.WriteLine(FormattableString.Invariant(
                $"gear-fingerprint|steps={result.steps}|touched={aircraft.HasTouched}|touch={aircraft.ImpactTime:R}|tas={aircraft.ImpactAirspeed:R}|sim={aircraft.SimTime:R}|{digest}"));
            return digest;
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    static void Write(BinaryWriter output, DitchingAircraft aircraft)
    {
        output.Write(aircraft.SimTime);
        Vector3 p = aircraft.Rb.position, v = aircraft.Rb.linearVelocity, w = aircraft.Rb.angularVelocity;
        Quaternion q = aircraft.Rb.rotation;
        foreach (float value in new[] { p.x, p.y, p.z, q.x, q.y, q.z, q.w, v.x, v.y, v.z, w.x, w.y, w.z })
            output.Write(value);
    }
}
