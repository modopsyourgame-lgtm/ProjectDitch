using System;
using System.Reflection;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine;

// Before-only probe. Exercise the current projection and FAF sampler without changing runtime code.
public class Bl006ABaselineProbe
{
    const float RadiusM = 1000f;
    static readonly MethodInfo Project = typeof(GlideAutopilot)
        .GetMethod("Project", BindingFlags.NonPublic | BindingFlags.Static);
    static readonly MethodInfo AtCrossing = typeof(FafApproachMeasurement)
        .GetMethod("AtCrossing", BindingFlags.NonPublic | BindingFlags.Static);

    [TestCase('R')]
    [TestCase('L')]
    public void RepeatedPositionStillHasAccumulatedProgress(char turn)
    {
        var segment = Arc(turn, 450f);
        float firstM = ProjectAlong(segment, 5f);
        float afterLapM = ProjectAlong(segment, 365f);
        float oneLapM = RadiusM * 2f * Mathf.PI;
        TestContext.WriteLine(FormattableString.Invariant(
            $"arc-lap|{turn}|{firstM:R}|{afterLapM:R}|{oneLapM:R}|{(RadiusM * 365f * Mathf.Deg2Rad):R}"));
        Assert.Greater(afterLapM, oneLapM, "A point on the second lap must be beyond one full turn.");
    }

    [TestCase('R')]
    [TestCase('L')]
    public void MovingJustBehindArcStartDoesNotReachExit(char turn)
    {
        var segment = Arc(turn, 90f);
        float beforeStartM = ProjectAlong(segment, -1f);
        TestContext.WriteLine(FormattableString.Invariant(
            $"arc-start|{turn}|{-1}|{beforeStartM:R}|{segment.length:R}"));
        Assert.Less(beforeStartM, segment.length, "One degree behind the start must not advance the segment.");
    }

    [Test]
    public void LegacyFafPlaneSamplesBothTheEarlierDetourAndFinalCrossing()
    {
        var early = SampleFaf(500f, 1000f, 0f);
        var final = SampleFaf(0f, 304.8f, 10f);
        TestContext.WriteLine(FormattableString.Invariant(
            $"faf-planes|{early.HasSample}|{early.TimeSec:R}|{early.CrossTrackM:R}|{final.HasSample}|{final.TimeSec:R}|{final.CrossTrackM:R}"));
        Assert.That(early.HasSample && final.HasSample, Is.True,
            "The legacy sampler reports a plane crossing even in the earlier detour.");
    }

    static DubinsPath.DubinsSegment Arc(char turn, float sweepDeg)
    {
        float turnSign = turn == 'R' ? 1f : -1f;
        return new DubinsPath.DubinsSegment
        {
            kind = turn,
            start = new Vector2(0f, RadiusM),
            end = RadialPoint(turnSign * sweepDeg),
            headingStartRad = DubinsPath.FromCompass(turnSign * 90f),
            headingEndRad = DubinsPath.FromCompass(turnSign * (90f + sweepDeg)),
            radius = RadiusM,
            length = RadiusM * sweepDeg * Mathf.Deg2Rad
        };
    }

    static Vector2 RadialPoint(float azimuthDeg)
    {
        float radians = azimuthDeg * Mathf.Deg2Rad;
        return new Vector2(Mathf.Sin(radians), Mathf.Cos(radians)) * RadiusM;
    }

    static float ProjectAlong(DubinsPath.DubinsSegment segment, float sweptDeg)
    {
        float turnSign = segment.kind == 'R' ? 1f : -1f;
        object[] args = { segment, RadialPoint(turnSign * sweptDeg), 0f, 0f, 0f, 0f };
        Project.Invoke(null, args);
        return (float)args[2];
    }

    static FafApproachMeasurement SampleFaf(float crossTrackM, float altitudeM, float startTimeSec)
    {
        var before = new Vector3(crossTrackM, altitudeM, -10f);
        var after = new Vector3(crossTrackM, altitudeM, 10f);
        var velocity = new Vector3(0f, -1f, 100f);
        return (FafApproachMeasurement)AtCrossing.Invoke(null, new object[]
        {
            Vector2.zero, Vector2.up, 0f, before, after, velocity, velocity, startTimeSec, startTimeSec + 1f, Vector3.zero
        });
    }
}
