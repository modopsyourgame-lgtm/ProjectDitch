using System;
using System.Linq;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine;
using Segment = Ditching.Scenario.DubinsPath.DubinsSegment;

public class RunwayEnergyApproachTests
{
    const float Radius = 1000f; // Synthetic geometry from the before-only probe.

    [TestCase('R')]
    [TestCase('L')]
    public void TracksSignedRotationAcrossTheStartAndThroughAFullLap(char turn)
    {
        float sign = turn == 'R' ? 1f : -1f;
        Vector2 start = Vector2.up * Radius;
        float heading = DubinsPath.FromCompass(sign * 90f);
        Segment arc = RunwayEnergyPlanner.Circuit(start, heading, Radius, turn, 2, 0f).Single();
        var exit = new Segment { kind = 'S', start = start, end = start + Vector2.right * sign * Radius,
            headingStartRad = heading, headingEndRad = heading, length = Radius };
        var cursor = new RunwayPathCursor(new[] { arc, exit });

        Sample(-1f);
        Assert.That(cursor.AlongM, Is.LessThan(0f));
        Assert.That(cursor.OnFinalLeg, Is.False);
        foreach (float degrees in new[] { 0f, 5f, 90f, 180f, 270f, 359f, 365f })
            Sample(degrees);
        Assert.That(cursor.ProgressM, Is.EqualTo(Radius * 365f * Mathf.Deg2Rad).Within(0.01f));
        Assert.That(cursor.OnFinalLeg, Is.False);

        Sample(364f);
        Sample(365f);
        Sample(365f);
        Assert.That(cursor.ProgressM, Is.EqualTo(Radius * 365f * Mathf.Deg2Rad).Within(0.01f));
        foreach (float degrees in new[] { 450f, 540f, 630f, 719f, 721f })
            Sample(degrees);
        Assert.That(cursor.OnFinalLeg, Is.True);

        void Sample(float sweptDeg)
        {
            float angle = sign * sweptDeg * Mathf.Deg2Rad;
            Vector2 radial = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle));
            Vector2 tangent = sign * new Vector2(radial.y, -radial.x);
            Assert.That(cursor.Sample(radial * Radius, tangent), Is.True);
        }
    }

    [TestCase("김리 32L", 35f, true, false)]
    [TestCase("김리 32R", 35f, true, false)]
    [TestCase("위니펙 13/31", 50f, false, false)]
    [TestCase("위니펙 18/36", 35f, true, true)]
    [Timeout(600000)]
    public void MeasureEnergyManagedFlightFromTheT50Pose(string siteName, float bank,
        bool requireHandoff, bool requireTargetContact)
    {
        var def = GimliScenario.Create();
        var site = def.LandingSites.Single(candidate => candidate.displayName == siteName);
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            try
            {
                DubinsVerification.Probe(def, out _, out _);
                var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: bank,
                    useEnergyApproach: true, diagnosticLog: TestContext.WriteLine);
                var measurement = result.fafMeasurement;
                var handoff = result.energyHandoff;
                var gate = result.energyLastGate;
                var direction = WindKinematics.Track(result.landingHeadingDeg);
                var offset = result.touchXZ - result.thresholdXZ;
                TestContext.WriteLine(FormattableString.Invariant(
                    $"energy-run|{siteName}|{result.energyApproachStatus}|{result.energyApproachReason}|{result.energyApproachReplans}|{result.energyFirstPlanM:R}|{result.energyFirstPlanLossM:R}|{result.energyFirstPlanArrivalM:R}|{result.energyApproachFlownM:R}|{result.energyMinFafM:R}|{result.energyMaxFafM:R}|{result.energyAtLastGateM:R}|{result.energyAtHandoffM:R}|{result.flightTime:R}|{result.touched}|{result.reached}|{result.touchDistanceToSite:R}"));
                TestContext.WriteLine(FormattableString.Invariant(
                    $"energy-crossings|{siteName}|{measurement.HasSample}|{measurement.TimeSec:R}|{measurement.AltitudeM:R}|{measurement.CrossTrackM:R}|{handoff.HasSample}|{handoff.TimeSec:R}|{handoff.AltitudeM:R}|{handoff.TrueAirspeedMps:R}|{handoff.DescentFpm:R}|{handoff.CrossTrackM:R}"));
                TestContext.WriteLine(FormattableString.Invariant(
                    $"energy-contact|{siteName}|{result.siteEffectiveLengthM:R}|{Vector2.Dot(offset, direction):R}|{Vector2.Dot(offset, new Vector2(direction.y, -direction.x)):R}|{result.grade}|{result.endReason}"));
                TestContext.WriteLine(FormattableString.Invariant(
                    $"energy-gate|{siteName}|{gate.HasSample}|{gate.TimeSec:R}|{gate.AltitudeM:R}|{gate.TrueAirspeedMps:R}|{gate.GroundSpeedMps:R}|{gate.DescentFpm:R}|{gate.CrossTrackM:R}"));
                Assert.That(result.energyFirstPlanM, Is.GreaterThan(0f), result.energyApproachReason);
                Assert.That(result.energyFirstPlanArrivalM, Is.InRange(result.energyMinFafM, result.energyMaxFafM));
                Assert.That(handoff.HasSample, Is.EqualTo(result.energyApproachStatus == RunwayEnergyStatus.HandedOff));
                Assert.That(gate.HasSample, Is.True, "A final-leg crossing must be measured even if the gate rejects it.");
                Assert.That(measurement.HasSample, Is.True, "The approach must measure its aligned FAF crossing.");
                Assert.That(Mathf.Abs(measurement.CrossTrackM), Is.LessThanOrEqualTo(def.centerlineCaptureToleranceM),
                    FormattableString.Invariant($"{siteName}: reported FAF altitude {measurement.AltitudeM:R} m at {measurement.TimeSec:R} s."));
                Assert.That(measurement.TrackErrorDeg, Is.LessThanOrEqualTo(def.finalApproachInterceptAngleDeg));
                if (requireHandoff) Assert.That(handoff.HasSample, Is.True, result.energyApproachReason);
                if (requireTargetContact) Assert.That(result.touched && result.reached, Is.True);
                if (result.energyAtLastGateM < result.energyMinFafM)
                    Assert.That(handoff.HasSample, Is.False, "A crossing below the energy reserve must not hand off.");
                if (handoff.HasSample)
                {
                    Assert.That(handoff.TimeSec, Is.GreaterThanOrEqualTo(measurement.TimeSec));
                    Assert.That(result.energyAtHandoffM, Is.InRange(result.energyMinFafM, result.energyMaxFafM));
                }
            }
            finally
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
        }
    }

    [TestCase("김리 32L", 35f, 5143.05957f)]
    [TestCase("김리 32R", 35f, 5163.63525f)]
    [TestCase("위니펙 13/31", 50f, 1965.83325f)]
    [TestCase("위니펙 18/36", 35f, 2471.30078f)]
    [Timeout(600000)]
    public void MeasuresTheSameFafAltitudeOnTheOriginalDubinsApproach(string siteName, float bank, float expectedAltitude)
    {
        var def = GimliScenario.Create();
        var site = def.LandingSites.Single(candidate => candidate.displayName == siteName);
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        DubinsVerification.Probe(def, out _, out _);
        var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: bank,
            measureDubinsTracking: true, useEnergyApproach: false);
        var crossing = result.fafMeasurement;
        TestContext.WriteLine(FormattableString.Invariant(
            $"standard-faf|{siteName}|{crossing.HasSample}|{crossing.TimeSec:R}|{crossing.AltitudeM:R}|{crossing.CrossTrackM:R}"));
        Assert.That(crossing.HasSample, Is.True);
        Assert.That(crossing.AltitudeM, Is.EqualTo(expectedAltitude));
    }

    // 기대값의 근거는 A320Spec / B767Spec 의 플레어 필드 주석과 DITCHING_REPORT §42-1 이다.
    [TestCase("Hudson", "라과디아 04/22", 50f, 9.144f, 10f)]
    [TestCase("Gimli", "위니펙 18/36", 35f, 30f, 5.5f)]
    [Timeout(600000)]
    public void RunwayFlareFollowsAircraftHeightAndPitch(string scenario, string siteName, float bank,
        float expectedHeightM, float expectedPitchDeg)
    {
        var def = scenario == "Hudson" ? HudsonScenario.Create() : GimliScenario.Create();
        var site = def.LandingSites.Single(candidate => candidate.displayName == siteName);
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            try
            {
                DubinsVerification.Probe(def, out _, out _);
                var result = ScenarioVerification.FlyStraight(def, site, true, maxBankDeg: bank);
                TestContext.WriteLine(FormattableString.Invariant(
                    $"flare-start|{siteName}|{result.flareStartLowestM:R}|{result.flarePitchCommandDeg:R}|{result.energyApproachStatus}"));
                Assert.That(result.energyApproachStatus, Is.EqualTo(RunwayEnergyStatus.HandedOff),
                    "The flare branch is only reachable after the FAF handoff.");
                // 최초 진입 스텝은 문턱 바로 아래다. 0.5m 는 한 물리 스텝의 강하량보다 크다.
                Assert.That(result.flareStartLowestM, Is.InRange(expectedHeightM - 0.5f, expectedHeightM));
                Assert.That(result.flarePitchCommandDeg, Is.EqualTo(expectedPitchDeg));
                if (result.aircraftSpec.tailContactPitchDeg > 0f)
                    Assert.That(result.flarePitchCommandDeg, Is.LessThan(result.aircraftSpec.tailContactPitchDeg));
            }
            finally
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
        }
    }

    [Test]
    public void OptInReportsUnsupportedWindWithoutFlyingTheLegacyRoute()
    {
        var def = HudsonScenario.Create();
        def.SelectedWind = WindMode.Primary;
        var runway = def.LandingSites.First(candidate => candidate.kind == TerrainKind.Runway);
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            var result = ScenarioVerification.FlyStraight(def, runway, true, useEnergyApproach: true);
            Assert.That(result.energyApproachStatus, Is.EqualTo(RunwayEnergyStatus.UnsupportedApproach));
            Assert.That(result.endReason, Is.EqualTo(ScenarioVerification.ApproachEndReason.EnergyApproachUnavailable));
            Assert.That(result.flightSteps, Is.Zero);
        }
    }

    [Test]
    public void OptInReportsUnmappedStartWithoutAssumingOpenWaterCoverage()
    {
        var def = GimliScenario.Create();
        var runway = def.LandingSites.First();
        def.polygons.Clear();
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            var result = ScenarioVerification.FlyStraight(def, runway, true, useEnergyApproach: true);
            Assert.That(result.energyApproachStatus, Is.EqualTo(RunwayEnergyStatus.NoSupportedRoute));
            Assert.That(result.endReason, Is.EqualTo(ScenarioVerification.ApproachEndReason.EnergyApproachUnavailable));
            Assert.That(result.flightSteps, Is.Zero);
        }
    }
}
