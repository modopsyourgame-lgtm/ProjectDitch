using System;
using System.IO;
using System.Security.Cryptography;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public class WindPhysicsTests
{
    [TestCase(0.625f, 0f)]
    [TestCase(0f, 0.25f)]
    public void ScenarioAircraftUsesScenarioTurbulence(float scenarioIntensity, float globalIntensity)
    {
        var scenario = GimliScenario.Create();
        scenario.weather.turbulenceMps = scenarioIntensity;
        float savedIntensity = DitchSimHarness.Turbulence;
        DitchSimHarness.Turbulence = globalIntensity;
        DitchingAircraft aircraft = null;
        try
        {
            aircraft = DitchSimHarness.CreateScenario(scenario);
            TestContext.WriteLine(FormattableString.Invariant(
                $"scenario-turbulence|{scenarioIntensity:R}|{globalIntensity:R}|{aircraft.turbulence.intensity:R}"));
            Assert.That(aircraft.turbulence.intensity, Is.EqualTo(scenarioIntensity));
            Assert.That(DitchSimHarness.Turbulence, Is.EqualTo(globalIntensity));
        }
        finally
        {
            DitchSimHarness.Destroy(aircraft);
            DitchSimHarness.Turbulence = savedIntensity;
        }
    }

    [Test]
    public void DumpSupplementalGoldenMeasurements()
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        using var polar = DitchSimHarness.PolarModeScope.Begin(DitchSimHarness.PolarMode.Shipped);
        bool sync = DitchSimHarness.SyncOnCreate;
        bool adaptive = DitchSimHarness.AdaptiveSubstep;
        bool cap = DitchSimHarness.CapSlamming;
        bool ignoreLogs = LogAssert.ignoreFailingMessages;
        try
        {
            LogAssert.ignoreFailingMessages = true;
            DitchSimHarness.CapSlamming = true;
            DitchSimHarness.LegacyPerSurfaceCd0 = true;
            DitchSimHarness.SyncOnCreate = false;
            DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            Verification.RunMatrix(out var preSync);
            DitchSimHarness.SyncOnCreate = true;
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            DitchSimHarness.AdaptiveSubstep = false;
            Verification.RunMatrix(out var capOnly);
            DitchSimHarness.AdaptiveSubstep = true;
            Verification.RunMatrix(out var capAndAdaptive);
            for (int i = 0; i < preSync.Length; i++)
            {
                string label = A320Spec.BaselineLabels[i];
                TestContext.WriteLine($"golden|RunMatrix|BaselineLabels[{i}]|{label}");
                Golden("T1B pre-sync", label, preSync[i].maxG);
                Golden("T8B cap-only", label, capOnly[i].maxG);
                Golden("T8B cap-and-adaptive", label, capAndAdaptive[i].maxG);
            }

            DitchSimHarness.LegacyPerSurfaceCd0 = false;
            Verification.VerifyBestGlide(out _, out float wingOnly);
            Golden("T2A", "wingOnlyLD", wingOnly);
            var gimli = GimliScenario.Create();
            Golden("T45", "WinnipegNm", Vector2.Distance(gimli.startPositionXZ, GimliScenario.WinnipegArpXZ) / 1852f);
            Golden("T45", "GimliNm", Vector2.Distance(gimli.startPositionXZ, GimliScenario.Gimli32LCenterXZ) / 1852f);
        }
        finally
        {
            LogAssert.ignoreFailingMessages = ignoreLogs;
            DitchSimHarness.SyncOnCreate = sync;
            DitchSimHarness.AdaptiveSubstep = adaptive;
            DitchSimHarness.CapSlamming = cap;
            DitchSimHarness.SetPerturbation(1337, 0f, 0f);
        }

        static void Golden(string test, string field, float value)
            => TestContext.WriteLine(FormattableString.Invariant(
                $"golden|{test}|{field}|{value:R}|{BitConverter.SingleToInt32Bits(value):X8}"));
    }

    // Each trace includes every simulated step, including first contact and full stop.
    [TestCase(6f, 0f, "04BF85C03579A094814F43AFF9583E799B83B54C7DD08FD2B883E9739D2F9202")]
    [TestCase(10f, 10f, "70BFBB56F4564A7431A6844892FC70F6AC455E57CEE71F0EE776AE369B2231C7")]
    public void WindOffMatchesPreWindTrajectory(float pitch, float roll, string expectedSha256)
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        using var polar = DitchSimHarness.PolarModeScope.Begin(DitchSimHarness.PolarMode.Shipped);
        using var bytes = new MemoryStream();
        using var output = new BinaryWriter(bytes);
        var aircraft = DitchSimHarness.CreateDitchApproach(pitch, roll, 25f, 80f, -3f);
        try
        {
            var result = new RunResult();
            WriteState(output, aircraft);
            while (!aircraft.HasStopped && aircraft.SimTime < 60f)
            {
                Assert.That(DitchSimHarness.Step(aircraft, result), Is.True);
                WriteState(output, aircraft);
            }
            DitchSimHarness.Collect(aircraft, result);
            output.Write(result.grade);
            output.Write(result.impactPitch);
            output.Write(result.impactRoll);
            output.Write(result.impactSink);
            output.Write(result.impactSpeed);
            output.Write(result.impactTime);
            output.Write(result.maxG);
            output.Write(result.energyAtTouch);
            output.Write(result.energyEnd);
            output.Flush();

            using var sha = SHA256.Create();
            string digest = BitConverter.ToString(sha.ComputeHash(bytes.ToArray())).Replace("-", "");
            TestContext.WriteLine($"wind-off pitch={pitch:R} roll={roll:R} steps={result.steps} bytes={bytes.Length} " +
                $"contact={result.impactTime:R}s TAS={result.impactSpeed:R}m/s stop={result.simTime:R}s " +
                $"grade={result.grade} sha256={digest}");
            Assert.That(result.touched && result.stopped, Is.True);
            Assert.That(digest, Is.EqualTo(expectedSha256));
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    [Test]
    public void WindOnUsesAirVelocityForIndicationAndPanelLoads()
    {
        var ambientWind = new Vector3(0f, 0f, 10f);
        var airVelocity = new Vector3(0f, -5f, 110f);
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        var calm = Step(airVelocity, Vector3.zero);
        var windy = Step(airVelocity + ambientWind, ambientWind);
        float impulseError = Vector3.Distance(calm.velocity, windy.velocity - ambientWind);
        TestContext.WriteLine($"GS={windy.initialGroundSpeed:R}m/s TAS={windy.initialAirspeed:R}m/s " +
            $"expected TAS={airVelocity.magnitude:R}m/s one-step air velocity error={impulseError:R}m/s");
        Assert.That(windy.initialAirspeed, Is.EqualTo(airVelocity.magnitude).Within(1e-4f));
        Assert.That(impulseError, Is.LessThan(1e-4f));
    }

    [Test]
    public void WindOnDubinsClosesGroundEndpointAndCrabsToFinalTrack()
    {
        var start = new Vector2(-2000f, 500f);
        var finish = new Vector2(1000f, -7000f);
        var wind = new Vector2(10f, 6f);
        const float speed = 110f;
        const float heading0 = 0f, finalTrack = 180f;
        float radius = DubinsPath.TurnRadius(speed, 30f);
        var airPath = DubinsPath.SolveDrifting(start, heading0, finish, finalTrack, radius, speed, wind);
        Assert.That(airPath.valid, Is.True);
        DubinsPath.EndPose(airPath, start, DubinsPath.FromCompass(heading0), out var airEnd, out float airHeading);
        float seconds = airPath.TotalLength / speed;
        float miss = Vector2.Distance(airEnd + wind * seconds, finish);
        var terminalVelocity = speed * new Vector2(Mathf.Cos(airHeading), Mathf.Sin(airHeading)) + wind;
        float terminalTrack = Mathf.Atan2(terminalVelocity.x, terminalVelocity.y) * Mathf.Rad2Deg;
        float trackError = Mathf.Abs(Mathf.DeltaAngle(terminalTrack, finalTrack));
        TestContext.WriteLine($"radius={radius:R}m duration={seconds:R}s ground endpoint error={miss:R}m " +
            $"terminal ground track error={trackError:R}deg");
        Assert.That(miss, Is.LessThan(0.1f));
        Assert.That(trackError, Is.LessThan(0.01f));
    }

    [TestCase(-10f)]
    [TestCase(10f)]
    public void WindOnStraightTrackUsesGroundProgressForTravelTime(float tailwind)
    {
        const float airspeed = 100f, distance = 9000f;
        var path = DubinsPath.SolveDrifting(Vector2.zero, 90f, new Vector2(distance, 0f), 90f,
            DubinsPath.TurnRadius(airspeed, 30f), airspeed, new Vector2(tailwind, 0f));
        Assert.That(path.valid, Is.True);
        float duration = path.TotalLength / airspeed;
        float expected = distance / (airspeed + tailwind);
        TestContext.WriteLine($"tailwind={tailwind:R}m/s duration={duration:R}s expected={expected:R}s");
        Assert.That(duration, Is.EqualTo(expected).Within(0.002f));
    }

    static (float initialAirspeed, float initialGroundSpeed, Vector3 velocity) Step(Vector3 velocity, Vector3 wind)
    {
        var aircraft = DitchSimHarness.Create(new Vector3(0f, 850f, 0f), Quaternion.identity, velocity);
        try
        {
            aircraft.AmbientWindWorld = wind;
            float airspeed = aircraft.Airspeed;
            float groundSpeed = aircraft.GroundSpeed;
            Assert.That(DitchSimHarness.Step(aircraft, new RunResult()), Is.True);
            return (airspeed, groundSpeed, aircraft.Rb.linearVelocity);
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    static void WriteState(BinaryWriter output, DitchingAircraft aircraft)
    {
        output.Write(aircraft.SimTime);
        output.Write(aircraft.DesiredFixedDelta);
        WriteVector(output, aircraft.Rb.position);
        WriteVector(output, aircraft.Rb.linearVelocity);
        WriteVector(output, aircraft.Rb.angularVelocity);
        var rotation = aircraft.Rb.rotation;
        output.Write(rotation.x);
        output.Write(rotation.y);
        output.Write(rotation.z);
        output.Write(rotation.w);
        output.Write(aircraft.Airspeed);
        output.Write(aircraft.HasTouched);
        output.Write(aircraft.HasStopped);
    }

    static void WriteVector(BinaryWriter output, Vector3 value)
    {
        output.Write(value.x);
        output.Write(value.y);
        output.Write(value.z);
    }
}
