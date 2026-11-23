using System;
using System.Collections.Generic;
using System.Linq;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine.TestTools;

public class ObservedWindMeasurements
{
    [TestCase(WindMode.Off)]
    [TestCase(WindMode.Primary)]
    [TestCase(WindMode.Secondary)]
    [Timeout(900000)]
    public void CompareObservedHudsonWind(WindMode mode)
    {
        var def = HudsonScenario.Create();
        def.SelectedWind = mode;
        var wind = def.ActiveWindWorld;
        bool previousLogPolicy = LogAssert.ignoreFailingMessages;
        LogAssert.ignoreFailingMessages = true;
        try
        {
            Emit($"wind|{mode}|sample|{wind.x:R}|{wind.z:R}|{def.startAirspeedMps:R}");
            DubinsVerification.VerifyDubinsReachability(def, out var bestGroups, out var directions);
            foreach (var group in bestGroups) Emit($"wind|{mode}|group|{group.Key}|{group.Value:R}");
            foreach (var best in directions)
            {
                Emit($"wind|{mode}|direction|{best.siteName}|{best.dirLabel}|{best.marginM:R}|{best.bankDeg:R}|{best.fafRequiredM:R}|{best.flightTimeSec:R}");
            }

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                var delay = DubinsVerification.ScanDecisionDelay(def);
                var series = delay.Series(false);
                foreach (var group in series)
                    Emit($"wind|{mode}|delay|{group.Key}|{DubinsVerification.DelayScan.CrossSec(group.Value, delay.tN):R}");

                int rwy22 = delay.labels.FindIndex(label => label.EndsWith("RWY 22", StringComparison.Ordinal));
                var values = new List<float>();
                foreach (var at in delay.margins) values.Add(at[rwy22]);
                Emit($"wind|{mode}|delay|22|{DubinsVerification.DelayScan.CrossSec(values, delay.tN):R}");

                var runway = def.LandingSites.Single(site => site.runwayIdentOverride != null &&
                    Array.IndexOf(site.runwayIdentOverride, "22") >= 0);
                foreach (float bankLimit in DubinsVerification.Banks)
                {
                    var result = ScenarioVerification.FlyStraight(def, runway, true, maxBankDeg: bankLimit,
                        measureDubinsTracking: true, separateLandingBudget: true, runwayDirection: "RWY 22", runwayTrace: _ => { });
                    WriteContact(mode, "22", bankLimit, result);
                }
            }

            ScenarioVerification.VerifyFullRun(def, out _, out var hudson);
            WriteContact(mode, "Hudson", 25f, hudson);
            RiverCapacityVerification.Verify(def, out float maximum);
            RiverCapacityVerification.VerifyAbsorbCriterion(def, out float budget, out float lastOk, out float firstFail);
            Emit($"wind|{mode}|river|{maximum:R}|{budget:R}|{lastOk:R}|{firstFail:R}");
        }
        finally
        {
            LogAssert.ignoreFailingMessages = previousLogPolicy;
            DitchSimHarness.SetPerturbation(1337, 0f, 0f);
        }
    }

    static void WriteContact(WindMode mode, string route, float bank, ScenarioVerification.ApproachResult result)
    {
        string position = FormattableString.Invariant($"{result.touchXZ.x:R}|{result.touchXZ.y:R}|{result.flightTime:R}");
        string outcome = FormattableString.Invariant($"{result.grade}|{result.touched}|{result.reached}|{result.touchSiteName}|{result.touchDistanceToSite:R}");
        string trace = FormattableString.Invariant($"{result.impactSpeed:R}|{result.impactGroundSpeed:R}|{result.fafStationPassed}|{result.thresholdCrossed}|{result.thresholdCrossTrackM:R}|{result.replans}");
        Emit($"wind|{mode}|contact|{route}|{bank:R}|{position}|{outcome}|{trace}");
    }

    static void Emit(FormattableString line) => TestContext.WriteLine(line.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
