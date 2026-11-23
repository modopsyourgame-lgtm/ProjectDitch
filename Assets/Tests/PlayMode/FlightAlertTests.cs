using System.Reflection;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using UnityEngine;

public class FlightAlertTests
{
    static FlightAlertSample Sample(float feet, float fpm = 0f, float knots = 150f, float bank = 0f,
        float alpha = 0f, bool gear = true, bool flaps = true, bool shaker = false, bool airborne = true)
        => new FlightAlertSample(feet, fpm, knots, bank, alpha, gear, flaps, shaker, airborne);

    [TestCase(FlightAlert.PullUp, true, 500f, 3100f, 150f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.PullUp, false, 500f, 2300f, 150f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.PullUp, false, 2500f, 9000f, 150f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.SinkRate, true, 500f, 2100f, 150f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.SinkRate, false, 500f, 1500f, 150f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.SinkRate, false, 500f, -3100f, 150f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.TooLowTerrain, true, 800f, 0f, 240f, 0f, 0f, false, false)]
    [TestCase(FlightAlert.TooLowTerrain, false, 950f, 0f, 240f, 0f, 0f, false, false)]
    [TestCase(FlightAlert.TooLowTerrain, true, 700f, 0f, 230f, 0f, 0f, true, false)]
    [TestCase(FlightAlert.TooLowTerrain, false, 900f, 0f, 230f, 0f, 0f, true, false)]
    [TestCase(FlightAlert.TooLowTerrain, false, 100f, 0f, 240f, 0f, 0f, true, true)]
    [TestCase(FlightAlert.BankAngle, true, 300f, 0f, 150f, -41f, 0f, true, true)]
    [TestCase(FlightAlert.BankAngle, false, 300f, 0f, 150f, 40f, 0f, true, true)]
    [TestCase(FlightAlert.BankAngle, true, 90f, 0f, 150f, 26f, 0f, true, true)]
    [TestCase(FlightAlert.BankAngle, false, 90f, 0f, 150f, 24f, 0f, true, true)]
    [TestCase(FlightAlert.BankAngle, false, 4f, 0f, 150f, 45f, 0f, true, true)]
    [TestCase(FlightAlert.Stall, true, 3000f, 0f, 150f, 0f, 16f, true, true)]
    [TestCase(FlightAlert.Stall, true, 3000f, 0f, 150f, 0f, -16f, true, true)]
    [TestCase(FlightAlert.Stall, false, 3000f, 0f, 150f, 0f, 14f, true, true)]
    [TestCase(FlightAlert.TooLowGear, true, 499f, 0f, 189f, 0f, 0f, false, false)]
    [TestCase(FlightAlert.TooLowGear, false, 501f, 0f, 189f, 0f, 0f, false, false)]
    [TestCase(FlightAlert.TooLowGear, false, 499f, 0f, 189f, 0f, 0f, true, false)]
    [TestCase(FlightAlert.TooLowFlaps, true, 244f, 0f, 158f, 0f, 0f, true, false)]
    [TestCase(FlightAlert.TooLowFlaps, false, 246f, 0f, 158f, 0f, 0f, true, false)]
    [TestCase(FlightAlert.TooLowFlaps, false, 244f, 0f, 158f, 0f, 0f, true, true)]
    public void T57_WarningBoundaries(FlightAlert flag, bool expected, float feet, float fpm, float knots,
        float bank, float alpha, bool gear, bool flaps)
    {
        var state = new FlightAlertLogic().Update(Sample(feet, fpm, knots, bank, alpha, gear, flaps));
        bool actual = (state.Active & flag) != 0;
        TestContext.WriteLine($"RA={feet} ft sink={fpm} fpm speed={knots} kt bank={bank}° AoA={alpha}° " +
            $"gear={gear} flaps={flaps} {flag} expected={expected} actual={actual} selected={state.Selected}");
        Assert.That(actual, Is.EqualTo(expected));
    }

    [TestCase(16f, true, true)]
    [TestCase(14f, true, false)]
    [TestCase(16f, false, false)]
    public void T57_StickShaker(float alpha, bool installed, bool expected)
    {
        var state = new FlightAlertLogic().Update(Sample(3000f, alpha: alpha, shaker: installed));
        TestContext.WriteLine($"AoA={alpha}° shakerInstalled={installed} selected={state.Selected} shaker={state.StickShaker}");
        Assert.That(state.StickShaker, Is.EqualTo(expected));
    }

    [TestCase(2500), TestCase(1000), TestCase(500), TestCase(400), TestCase(300), TestCase(200), TestCase(100)]
    [TestCase(50), TestCase(40), TestCase(30), TestCase(20), TestCase(10), TestCase(5)]
    public void T57_AltitudeCalloutCrossing(int gate)
    {
        var logic = new FlightAlertLogic();
        int initial = logic.Update(Sample(gate - 1)).CalloutFeet;
        int climbing = logic.Update(Sample(gate + 1)).CalloutFeet;
        var first = logic.Update(Sample(gate - 1, 500f));
        logic.Update(Sample(gate + 1));
        int duplicate = logic.Update(Sample(gate - 1, 500f)).CalloutFeet;
        logic.Reset();
        logic.Update(Sample(gate + 1));
        int reset = logic.Update(Sample(gate - 1, 500f)).CalloutFeet;
        TestContext.WriteLine($"{gate + 1}->{gate - 1} ft initial={initial} climb={climbing} crossing={first.CalloutFeet} " +
            $"selected={first.Selected} second crossing={duplicate} after reset={reset}");
        Assert.That(new[] { initial, climbing, first.CalloutFeet, duplicate, reset }, Is.EqualTo(new[] { 0, 0, gate, 0, gate }));
        Assert.That(first.Selected, Is.EqualTo(FlightAlert.AltitudeCallout));
    }

    [TestCase(FlightAlert.PullUp, FlightAlert.PullUp | FlightAlert.SinkRate | FlightAlert.TooLowTerrain | FlightAlert.BankAngle,
        500f, 3100f, 240f, 45f, 0f, false, false)]
    [TestCase(FlightAlert.Stall, FlightAlert.Stall | FlightAlert.PullUp | FlightAlert.SinkRate | FlightAlert.BankAngle,
        500f, 3100f, 150f, 45f, 16f, true, true)]
    [TestCase(FlightAlert.TooLowTerrain, FlightAlert.TooLowTerrain | FlightAlert.SinkRate | FlightAlert.BankAngle,
        500f, 2100f, 240f, 45f, 0f, false, false)]
    [TestCase(FlightAlert.TooLowGear, FlightAlert.TooLowGear | FlightAlert.SinkRate | FlightAlert.BankAngle,
        110f, 1500f, 180f, 45f, 0f, false, false)]
    [TestCase(FlightAlert.TooLowFlaps, FlightAlert.TooLowFlaps | FlightAlert.SinkRate | FlightAlert.BankAngle,
        210f, 1500f, 150f, 45f, 0f, true, false)]
    [TestCase(FlightAlert.SinkRate, FlightAlert.SinkRate | FlightAlert.BankAngle, 500f, 2100f, 150f, 45f, 0f, true, true)]
    public void T57_ConcurrentWarnings(FlightAlert selected, FlightAlert active, float feet, float fpm,
        float knots, float bank, float alpha, bool gear, bool flaps)
    {
        var state = new FlightAlertLogic().Update(Sample(feet, fpm, knots, bank, alpha, gear, flaps, shaker: true));
        TestContext.WriteLine($"RA={feet} ft sink={fpm} fpm speed={knots} kt bank={bank}° AoA={alpha}° " +
            $"active={state.Active} selected={state.Selected} expected={selected}");
        Assert.That(new[] { state.Active, state.Selected }, Is.EqualTo(new[] { active, selected }));
    }

    [TestCase(180f, FlightAlert.AltitudeCallout, FlightAlert.TooLowGear)]
    [TestCase(240f, FlightAlert.TooLowTerrain, FlightAlert.TooLowTerrain)]
    public void T57_CalloutPriority(float knots, FlightAlert selected, FlightAlert mode4)
    {
        var logic = new FlightAlertLogic();
        logic.Update(Sample(501f, knots: knots, gear: false, flaps: false));
        var state = logic.Update(Sample(499f, 500f, knots, gear: false, flaps: false));
        TestContext.WriteLine($"501->499 ft speed={knots} kt crossing={state.CalloutFeet} active={state.Active} selected={state.Selected}");
        Assert.That(state.CalloutFeet, Is.EqualTo(500));
        Assert.That(new[] { state.Active, state.Selected }, Is.EqualTo(new[] { FlightAlert.AltitudeCallout | mode4, selected }));
    }

    [Test]
    public void T57_WarningsClearOnTouch()
    {
        var logic = new FlightAlertLogic();
        var flight = logic.Update(Sample(20f, 3100f, 240f, 45f, 16f, false, false, true));
        var touch = logic.Update(Sample(0f, 3100f, 240f, 45f, 16f, false, false, true, false));
        TestContext.WriteLine($"20->0 ft sink=3100 fpm speed=240 kt bank=45° AoA=16° flight={flight.Active} touch={touch.Active}");
        Assert.That(new[] { flight.Selected, touch.Selected }, Is.EqualTo(new[] { FlightAlert.Stall, FlightAlert.None }));
        Assert.That(touch.Active, Is.EqualTo(FlightAlert.None));
        Assert.That(touch.StickShaker, Is.False);
    }

    [TestCase(true, FlightAlert.PullUp, 1000, false)]
    [TestCase(false, FlightAlert.None, 0, false)]
    public void T60_HistoricalWarningAvailability(bool hudson, FlightAlert selected, int callout, bool shaker)
    {
        var def = hudson ? HudsonScenario.Create() : GimliScenario.Create();
        var aircraft = DitchSimHarness.Create(def.StartPositionWorld, def.StartRotation, def.StartVelocityWorld,
            def.AircraftOrDefault);
        try
        {
            var terrain = aircraft.gameObject.AddComponent<TerrainField>();
            terrain.Build(def);
            var alerts = aircraft.gameObject.AddComponent<ScenarioFlightAlerts>();
            alerts.terrain = terrain;
            var refresh = typeof(ScenarioFlightAlerts).GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic);
            refresh.Invoke(alerts, new object[] { Sample(1001f, shaker: def.AircraftOrDefault.hasStickShaker) });
            refresh.Invoke(alerts, new object[] { Sample(999f, shaker: def.AircraftOrDefault.hasStickShaker) });
            var crossing = alerts.State;
            refresh.Invoke(alerts, new object[] { Sample(499f, 3100f, 240f, 45f, 16f,
                gear: false, flaps: false, shaker: def.AircraftOrDefault.hasStickShaker) });
            var concurrent = alerts.State;
            TestContext.WriteLine($"scenario={def.displayName} 1001->999ft callout={crossing.CalloutFeet}ft; " +
                $"499ft 3100fpm 240kt bank=45° AoA=16° active={concurrent.Active} " +
                $"selected={concurrent.Selected} shaker={concurrent.StickShaker}");
            Assert.That(crossing.CalloutFeet, Is.EqualTo(callout));
            Assert.That(concurrent.Selected, Is.EqualTo(selected));
            Assert.That(concurrent.StickShaker, Is.EqualTo(shaker));
            Assert.That(concurrent.Active.HasFlag(FlightAlert.Stall), Is.False);
            Assert.That(concurrent.Active.HasFlag(FlightAlert.TooLowTerrain), Is.EqualTo(hudson));
            Assert.That(concurrent.CalloutFeet, Is.Zero);
        }
        finally { DitchSimHarness.Destroy(aircraft); }
    }

    [TestCase(-50f, 140f, 79.75f, TerrainKind.Land)]
    [TestCase(0f, 140f, 140f, TerrainKind.Water)]
    [TestCase(50f, 140f, 79.75f, TerrainKind.Runway)]
    [TestCase(120f, 140f, 140f, TerrainKind.Water)]
    [TestCase(-50f, 40f, 0f, TerrainKind.Land)]
    public void T58_RadioAltitude(float x, float altitude, float expected, TerrainKind kind)
    {
        var go = new GameObject("Radio terrain test");
        try
        {
            var terrain = go.AddComponent<TerrainField>();
            var def = new ScenarioDefinition();
            def.palette.landHeightM = 60f;
            def.palette.showGrid = false;
            def.polygons.Add(Rect(TerrainKind.Land, -100, 100, 0.25f));
            def.polygons.Add(Rect(TerrainKind.Water, -10, 10, 2f));
            def.polygons.Add(Rect(TerrainKind.Runway, 40, 60, 0.5f));
            terrain.Build(def);
            var position = new Vector3(x, altitude, 0f);
            float result = terrain.RadioAltitudeM(position);
            TestContext.WriteLine($"x={x} m y={altitude} m terrain={kind} expected RA={expected} m actual={result} m");
            Assert.That(terrain.Classify(position, out _), Is.EqualTo(kind));
            Assert.That(result, Is.EqualTo(expected));
        }
        finally { Object.DestroyImmediate(go); }
    }

    static TerrainPolygon Rect(TerrainKind kind, float left, float right, float renderY)
        => new TerrainPolygon
        {
            kind = kind,
            renderY = renderY,
            pointsXZ = new[] { new Vector2(left, -100), new Vector2(right, -100),
                new Vector2(right, 100), new Vector2(left, 100) }
        };
}
