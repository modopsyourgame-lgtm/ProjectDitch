using System;
using System.Collections.Generic;
using System.Globalization;
using Ditching;
using NUnit.Framework;
using NUnit.Framework.Interfaces;
using UnityEngine;
using Object = UnityEngine.Object;

[AttributeUsage(AttributeTargets.Method)]
public sealed class NoEnergyGuardErrorsAttribute : Attribute, ITestAction
{
    EnergyGuardLogCapture capture;

    public ActionTargets Targets => ActionTargets.Test;

    public void BeforeTest(ITest test)
    {
        capture = new EnergyGuardLogCapture();
        Application.logMessageReceived += capture.Observe;
    }

    public void AfterTest(ITest test)
    {
        Application.logMessageReceived -= capture.Observe;
        capture.AssertNone();
    }
}

internal sealed class EnergyGuardLogCapture
{
    readonly List<string> errors = new List<string>();

    internal static bool IsEnergyGuardError(string condition, LogType type)
        => type == LogType.Error && condition.StartsWith("[EnergyGuard]", StringComparison.Ordinal);

    internal void Observe(string condition, string stackTrace, LogType type)
    {
        if (IsEnergyGuardError(condition, type)) errors.Add(condition);
    }

    internal void AssertNone()
    {
        TestContext.WriteLine($"energy-guard-count|{errors.Count}");
        Assert.That(errors.Count, Is.Zero, "Energy guard LogError:\n" + string.Join("\n", errors));
    }
}

public class EnergyGuardAssertionTests
{
    [Test]
    public void DetectsInjectedEnergyGainDuringSubmersion()
    {
        using var physics = DitchSimHarness.ScriptedPhysicsScope.Begin();
        var aircraft = DitchSimHarness.Create(new Vector3(0f, -1f, 0f), Quaternion.identity, Vector3.zero);
        var capture = new EnergyGuardLogCapture();
        var saved = Debug.unityLogger.logHandler;
        try
        {
            Debug.unityLogger.logHandler = new IsolatedInjectionLogger(saved, capture);
            const float dt = 0.02f;
            aircraft.PostStep(dt);
            aircraft.Tick(dt);
            Assert.That(aircraft.AnySubmergedThisStep, Is.True);
            float before = aircraft.MechanicalEnergy();
            aircraft.Rb.linearVelocity = Vector3.right * 2f;
            aircraft.PostStep(dt);
            TestContext.WriteLine(FormattableString.Invariant(
                $"injected-energy|{aircraft.SimTime:R}|{aircraft.MechanicalEnergy() - before:R}|{aircraft.MaxEnergyViolationJ:R}|{aircraft.EnergyViolations}"));
            var failure = Assert.Throws<AssertionException>(capture.AssertNone);
            Assert.That(aircraft.EnergyViolations, Is.EqualTo(1));
            Assert.That(failure.Message, Does.Contain("[EnergyGuard]"));
        }
        finally
        {
            Debug.unityLogger.logHandler = saved;
            DitchSimHarness.Destroy(aircraft);
        }
    }

    // Keep the deliberate injection local to this test. Other messages use the normal Unity logger.
    sealed class IsolatedInjectionLogger : ILogHandler
    {
        readonly ILogHandler next;
        readonly EnergyGuardLogCapture capture;

        internal IsolatedInjectionLogger(ILogHandler next, EnergyGuardLogCapture capture)
        {
            this.next = next;
            this.capture = capture;
        }

        public void LogFormat(LogType logType, Object context, string format, params object[] args)
        {
            string condition = string.Format(CultureInfo.InvariantCulture, format, args);
            if (EnergyGuardLogCapture.IsEnergyGuardError(condition, logType))
                capture.Observe(condition, null, logType);
            else
                next.LogFormat(logType, context, format, args);
        }

        public void LogException(Exception exception, Object context) => next.LogException(exception, context);
    }
}
