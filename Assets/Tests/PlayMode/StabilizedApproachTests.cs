using System;
using System.Collections.Generic;
using System.Linq;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;

public class StabilizedApproachTests
{
    [TestCase(-100f, false)]
    [TestCase(999f, false)]
    [TestCase(1000f, false)]
    [TestCase(1001f, true)]
    public void T61_DescentLimit(float descentFpm, bool expectedExceeded)
    {
        bool actual = FafApproachMeasurement.ExceedsDescentLimit(descentFpm);
        TestContext.WriteLine(FormattableString.Invariant(
            $"faf-limit|{descentFpm:R}|{expectedExceeded}|{actual}"));
        Assert.That(actual, Is.EqualTo(expectedExceeded), $"FAF 강하율 {descentFpm} ft/min");
    }

    [TestCase(WindMode.Off)]
    [TestCase(WindMode.Primary)]
    [TestCase(WindMode.Secondary)]
    [Timeout(900000)]
    public void T62_Runway22AllBankLimits(WindMode mode)
    {
        var def = HudsonScenario.Create();
        def.SelectedWind = mode;
        var runway = def.LandingSites.Single(site => site.runwayIdentOverride != null &&
            Array.IndexOf(site.runwayIdentOverride, "22") >= 0);
        var mismatches = new List<string>();
        using (DitchSimHarness.ScriptedPhysicsScope.Begin())
        {
            DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
            try
            {
                foreach (float bank in DubinsVerification.Banks)
                {
                    bool crossedFaf = false;
                    var result = ScenarioVerification.FlyStraight(def, runway, true, maxBankDeg: bank,
                        measureDubinsTracking: true, separateLandingBudget: true, runwayDirection: "RWY 22",
                        runwayTrace: line => crossedFaf |= line.StartsWith("[RWY] FAF ", StringComparison.Ordinal));
                    var assessment = result.fafMeasurement;
                    string expected = !crossedFaf ? "NotReached"
                        : assessment.DescentFpm > 1000f ? "DescentLimitExceeded"
                        : "DescentWithinLimit";
                    if (expected != assessment.Status.ToString())
                        mismatches.Add(FormattableString.Invariant(
                            $"{bank:R}° / {assessment.DescentFpm:R} ft/min / 기대 {expected} / 실제 {assessment.Status} / 목표 접지 {result.reached}"));
                    TestContext.WriteLine(FormattableString.Invariant(
                        $"faf-run|{mode}|{bank:R}|{assessment.Status}|{result.flightTime:R}|{result.touchXZ.x:R}|{result.touchXZ.y:R}|{result.grade}|{result.reached}"));
                    if (assessment.HasSample)
                        TestContext.WriteLine(FormattableString.Invariant(
                            $"faf-sample|{mode}|{bank:R}|{assessment.TimeSec:R}|{assessment.AltitudeM:R}|{assessment.AltitudeDeviationM:R}|{assessment.TrueAirspeedMps:R}|{assessment.EquivalentAirspeedKt:R}|{assessment.GroundSpeedMps:R}|{assessment.DescentFpm:R}|{assessment.CrossTrackM:R}|{result.fafStationPassed}"));
                }
            }
            finally
            {
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
        }
        Assert.That(mismatches, Is.Empty, $"{mode}에서 FAF 통과 또는 강하율 판정이 일치하지 않는 뱅크 상한");
    }
}
