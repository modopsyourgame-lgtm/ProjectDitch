using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Ditching;
using Ditching.Scenario;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestRunner;
using Object = UnityEngine.Object;

[assembly: TestRunCallback(typeof(PlayModeIsolationAuditCallbacks))]

[SetUpFixture]
public sealed class PlayModeIsolationAuditFixture
{
    [OneTimeSetUp]
    public void StartAudit() => PlayModeIsolationAudit.StartIfRequested();
}

public sealed class PlayModeIsolationAuditCallbacks : ITestRunCallback
{
    public void RunStarted(ITest testsToRun) { }
    public void RunFinished(ITestResult testResults) => PlayModeIsolationAudit.EndRun();

    public void TestStarted(ITest test)
    {
        if (!test.IsSuite) PlayModeIsolationAudit.Boundary("setup", test.FullName);
    }

    public void TestFinished(ITestResult result)
    {
        if (!result.Test.IsSuite) PlayModeIsolationAudit.Boundary("teardown", result.Test.FullName);
    }
}

public sealed class PlayModeIsolationAudit : MonoBehaviour
{
    sealed class AircraftHistory
    {
        public string FirstTest;
        public double FirstSeen;
        public int FirstFrame;
        public int Violations;
        public float Peak;
    }

    static PlayModeIsolationAudit active;
    readonly Dictionary<int, AircraftHistory> history = new Dictionary<int, AircraftHistory>();
    StreamWriter writer;
    static ILogHandler originalLogger;
    string test = "<before tests>";
    string previous = "<none>";
    string previousGlobals;
    string globalsChangedBy = "<before tests>";
    int guardLogs;
    int violations;

    internal static void StartIfRequested()
    {
        string path = Environment.GetEnvironmentVariable("DITCH_ISOLATION_AUDIT_PATH");
        if (!Application.isPlaying) return;
        originalLogger = Debug.unityLogger.logHandler;
        if (active != null || string.IsNullOrEmpty(path)) return;
        var host = new GameObject(nameof(PlayModeIsolationAudit));
        DontDestroyOnLoad(host);
        active = host.AddComponent<PlayModeIsolationAudit>();
        active.writer = new StreamWriter(path) { AutoFlush = true, NewLine = "\n" };
        active.Write("header", "kind", "editor-realtime-s", "frame", "test", "previous-test", "details...");
        active.Sample();
        SceneManager.sceneLoaded += active.OnSceneLoaded;
        Application.logMessageReceived += active.OnLog;
    }

    internal static void AssertCleanSetup()
    {
        int live = Object.FindObjectsByType<DitchingAircraft>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length;
        Assert.That((live, GlobalsAreDefault()), Is.EqualTo((0, true)),
            $"PlayMode setup requires zero aircraft and default globals. {Globals()}");
    }

    internal static void Boundary(string phase, string name)
    {
        if (active == null) return;
        active.test = name;
        active.Snapshot(phase);
        if (phase == "teardown")
        {
            active.previous = name;
            active.test = "<between tests>";
        }
    }

    internal static void EndRun()
    {
        if (active == null) return;
        active.test = "<after tests>";
        active.Snapshot("run-finished");
    }

    void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Sample();
        Write("scene-load", scene.name, mode.ToString());
    }

    void LateUpdate() => Sample();

    void OnDestroy()
    {
        if (active != this) return;
        SceneManager.sceneLoaded -= OnSceneLoaded;
        Application.logMessageReceived -= OnLog;
        Write("end", $"log-errors={guardLogs}", $"violations={violations}");
        writer?.Dispose();
        active = null;
    }

    DitchingAircraft[] Sample()
    {
        var aircraft = Object.FindObjectsByType<DitchingAircraft>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        foreach (var ac in aircraft)
        {
            int id = ac.GetInstanceID();
            if (!history.TryGetValue(id, out var seen))
            {
                seen = new AircraftHistory { FirstSeen = Time.realtimeSinceStartupAsDouble, FirstTest = test, FirstFrame = Time.frameCount };
                history.Add(id, seen);
            }

            int count = ac.EnergyViolations;
            int increase = count < seen.Violations ? count : count - seen.Violations;
            if (increase > 0)
            {
                violations += increase;
                Write("counter", $"id={id}", $"increase={increase}", $"aircraft-count={count}",
                    $"total={violations}", Number(ac.SimTime), Number(ac.MaxEnergyViolationJ), seen.FirstTest);
            }
            seen.Violations = count;
            seen.Peak = ac.MaxEnergyViolationJ;
        }
        return aircraft;
    }

    void OnLog(string condition, string stack, LogType type)
    {
        if (EnergyGuardLogCapture.IsEnergyGuardError(condition, type))
        {
            guardLogs++;
            var emitters = Object.FindObjectsByType<DitchingAircraft>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .Where(ac => !history.TryGetValue(ac.GetInstanceID(), out var h) || ac.EnergyViolations > h.Violations)
                .Select(ac => ac.GetInstanceID());
            string changed = string.Join(",", emitters);
            var aircraft = Sample();
            if (guardLogs <= 50)
            {
                Write("guard", guardLogs.ToString(), "counter-changed=" + changed,
                    string.Join(" | ", condition.Split('\n').Take(2)), FlightCall(stack), AircraftList(aircraft));
            }
        }
        else if (condition.StartsWith("[TOUCH]", StringComparison.Ordinal)
            && (test.Contains("T51_") || condition.StartsWith("[TOUCH] t=14.695s", StringComparison.Ordinal)))
        {
            Write("touch", condition, FlightCall(stack), AircraftList(Sample()));
        }
    }

    static string FlightCall(string stack) => string.Join(" | ", stack.Split('\n')
        .Where(line => line.Contains("DitchingAircraft:") || line.Contains("DitchSimHarness:")
            || line.Contains("ScenarioVerification:") || line.Contains("VerificationTests:")));

    void Snapshot(string kind)
    {
        var aircraft = Sample();
        var runners = Object.FindObjectsByType<ScenarioRunner>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var cameras = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        string scenes = string.Join(",", Enumerable.Range(0, SceneManager.sceneCount)
            .Select(i => SceneManager.GetSceneAt(i)).Select(s => $"{s.name}:{s.handle}:{s.isLoaded}"));
        string globals = Globals();
        if (globals != previousGlobals)
        {
            globalsChangedBy = kind == "teardown" ? test : previous;
            previousGlobals = globals;
        }
        Write(kind, $"aircraft={aircraft.Length}", $"harness={aircraft.Count(ac => ac.externallyDriven)}",
            $"cameras={cameras.Length}", "scenes=" + scenes, $"globals-default={GlobalsAreDefault()}",
            "globals=" + globals, "globals-changed-by=" + globalsChangedBy,
            "wind=" + string.Join(",", runners.Select(r => $"{r.gameObject.scene.name}:{r.Definition?.SelectedWind}:{r.Definition?.ActiveWindWorld}")),
            AircraftList(aircraft));
    }

    static bool GlobalsAreDefault() => !RegressionInputs.HudsonFafM.HasValue && !RegressionInputs.GimliFafM.HasValue
        && !RegressionInputs.A320TouchdownMps.HasValue && !RegressionInputs.B767TouchdownMps.HasValue
        && DitchSimHarness.Seed == 1337 && DitchSimHarness.ToleranceDeg == 0 && DitchSimHarness.Turbulence == 0
        && DitchSimHarness.TurbulenceSeed == 4242 && DitchSimHarness.SyncOnCreate && DitchSimHarness.CapSlamming
        && DitchSimHarness.AdaptiveSubstep && !DitchSimHarness.LegacyPerSurfaceCd0
        && DitchSimHarness.TailOwnAspectRatio == DitchingAircraft.DefaultTailOwnAspectRatio
        && Physics.simulationMode == SimulationMode.FixedUpdate
        && ReferenceEquals(Debug.unityLogger.logHandler, originalLogger);

    static string Globals() => $"overrides={Optional(RegressionInputs.HudsonFafM)}/{Optional(RegressionInputs.GimliFafM)}/"
        + $"{Optional(RegressionInputs.A320TouchdownMps)}/{Optional(RegressionInputs.B767TouchdownMps)};"
        + $"perturbation={DitchSimHarness.Seed}/{Number(DitchSimHarness.ToleranceDeg)}/{Number(DitchSimHarness.Turbulence)}/{DitchSimHarness.TurbulenceSeed};"
        + $"harness={DitchSimHarness.SyncOnCreate}/{DitchSimHarness.CapSlamming}/{DitchSimHarness.AdaptiveSubstep}/{DitchSimHarness.CurrentPolarMode};"
        + $"physics={Physics.simulationMode};logger={Debug.unityLogger.logHandler.GetType().Name}/baseline:{ReferenceEquals(Debug.unityLogger.logHandler, originalLogger)}";

    string AircraftList(DitchingAircraft[] aircraft) => string.Join(" || ", aircraft.Select(ac =>
    {
        int id = ac.GetInstanceID();
        AircraftHistory seen = history[id];
        return $"id={id};name={ac.name};scene={ac.gameObject.scene.name}:{ac.gameObject.scene.handle};"
            + $"first-seen={Number(seen.FirstSeen)}@{seen.FirstFrame};first-test={seen.FirstTest};"
            + $"external={ac.externallyDriven};active={ac.isActiveAndEnabled};sim={Number(ac.SimTime)};"
            + $"touch={ac.HasTouched}/{Number(ac.ImpactTime)};energy={seen.Violations}/{Number(seen.Peak)};wind={ac.AmbientWindWorld}";
    }));

    static string Number(double value) => FormattableString.Invariant($"{value:R}");
    static string Optional(float? value) => value.HasValue ? Number(value.Value) : "null";

    void Write(string kind, params string[] fields)
    {
        writer?.WriteLine(string.Join("\t", new[] { kind, Number(Time.realtimeSinceStartupAsDouble),
            Time.frameCount.ToString(), test, previous }.Concat(fields).Select(field => field.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '))));
    }
}
