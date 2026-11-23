using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ditching.Scenario
{
    [Flags]
    public enum FlightAlert
    {
        // 높은 비트가 먼저 울린다. EGPWS 순서는 Honeywell 060-4241-000 Rev H, pp. 38–39.
        // 별도 비행 경고인 STALL을 맨 위에 두는 것은 게임의 규칙이다.
        None = 0,
        BankAngle = 1 << 0,
        SinkRate = 1 << 1,
        TooLowFlaps = 1 << 2,
        TooLowGear = 1 << 3,
        AltitudeCallout = 1 << 4,
        TooLowTerrain = 1 << 5,
        PullUp = 1 << 6,
        Stall = 1 << 7
    }

    public readonly struct FlightAlertSample
    {
        public readonly float RadioFeet, DescentFpm, ComputedKnots, BankDegrees, WingAlphaDegrees;
        public readonly bool GearDown, LandingFlaps, HasStickShaker, Airborne;

        public FlightAlertSample(float radioFeet, float descentFpm, float computedKnots, float bankDegrees,
            float wingAlphaDegrees, bool gearDown, bool landingFlaps, bool hasStickShaker, bool airborne)
        {
            RadioFeet = radioFeet;
            DescentFpm = descentFpm;
            ComputedKnots = computedKnots;
            BankDegrees = bankDegrees;
            WingAlphaDegrees = wingAlphaDegrees;
            GearDown = gearDown;
            LandingFlaps = landingFlaps;
            HasStickShaker = hasStickShaker;
            Airborne = airborne;
        }
    }

    public readonly struct FlightAlertState
    {
        public readonly FlightAlert Active, Selected;
        public readonly int CalloutFeet;
        public readonly bool StickShaker;

        public FlightAlertState(FlightAlert active, FlightAlert selected, int calloutFeet, bool stickShaker)
        {
            Active = active;
            Selected = selected;
            CalloutFeet = calloutFeet;
            StickShaker = stickShaker;
        }
    }

    public sealed class FlightAlertLogic
    {
        float previousRadioFeet = float.NaN;
        readonly HashSet<int> crossedGates = new HashSet<int>();

        public void Reset()
        {
            previousRadioFeet = float.NaN;
            crossedGates.Clear();
        }

        public FlightAlertState Update(FlightAlertSample sample,
            FlightAlert available = FlightAlertEquipment.All, IReadOnlyList<int> calloutGatesFeet = null)
        {
            if (!sample.Airborne)
            {
                previousRadioFeet = float.NaN;
                return default;
            }

            float feet = sample.RadioFeet;
            FlightAlert active = DescentAlerts(feet, sample.DescentFpm) | ConfigurationAlert(sample);

            // Honeywell Basic Air Transport Bank Angle, pp. 22–23.
            float bankLimit = Mathf.Lerp(10f, 40f, Mathf.InverseLerp(30f, 150f, feet));
            if (feet >= 5f && Mathf.Abs(sample.BankDegrees) > bankLimit)
                active |= FlightAlert.BankAngle;

            if (AirfoilModel.IsStalled(sample.WingAlphaDegrees * Mathf.Deg2Rad)) active |= FlightAlert.Stall;
            int callout = (available & FlightAlert.AltitudeCallout) != 0
                ? CrossedCallout(feet, calloutGatesFeet ?? FlightAlertEquipment.StandardCalloutsFeet) : 0;
            previousRadioFeet = feet;
            if (callout != 0) active |= FlightAlert.AltitudeCallout;
            active &= available;

            return new FlightAlertState(active, HighestPriority(active), callout,
                (active & FlightAlert.Stall) != 0 && sample.HasStickShaker);
        }

        internal static FlightAlert HighestPriority(FlightAlert active)
        {
            for (int bit = (int)FlightAlert.Stall; bit != 0; bit >>= 1)
                if ((active & (FlightAlert)bit) != 0) return (FlightAlert)bit;
            return FlightAlert.None;
        }

        static FlightAlert DescentAlerts(float feet, float descentFpm)
        {
            // Honeywell Mode 1 p. 8의 공개 도표에서 읽은 근사 경계. 단위 ft, ft/min.
            const float ceilingFeet = 2450f;
            const float pullUpKneeFeet = 250f;
            if (feet > ceilingFeet) return FlightAlert.None;

            float sinkRate = Mathf.Lerp(1000f, 4700f, feet / ceilingFeet);
            float pullUp = feet <= pullUpKneeFeet
                ? Mathf.Lerp(1500f, 1800f, feet / pullUpKneeFeet)
                : Mathf.Lerp(1800f, 7000f, Mathf.InverseLerp(pullUpKneeFeet, ceilingFeet, feet));

            FlightAlert active = FlightAlert.None;
            if (descentFpm > sinkRate) active |= FlightAlert.SinkRate;
            if (descentFpm > pullUp) active |= FlightAlert.PullUp;
            return active;
        }

        static FlightAlert ConfigurationAlert(FlightAlertSample sample)
        {
            if (!sample.GearDown)
                return LowClearance(sample.RadioFeet, sample.ComputedKnots, 190f, 500f, FlightAlert.TooLowGear);
            if (!sample.LandingFlaps)
                return LowClearance(sample.RadioFeet, sample.ComputedKnots, 159f, 245f, FlightAlert.TooLowFlaps);
            return FlightAlert.None;
        }

        // Honeywell Mode 4A/4B, pp. 14–16. TAD 없는 항공 수송기 기본 속도 확장.
        static FlightAlert LowClearance(float feet, float knots, float changeoverKnots, float baseFeet, FlightAlert lowSpeedAlert)
        {
            if (knots <= changeoverKnots)
                return feet < baseFeet ? lowSpeedAlert : FlightAlert.None;

            float minClearance = Mathf.Lerp(baseFeet, 1000f, Mathf.InverseLerp(changeoverKnots, 250f, knots));
            return feet < minClearance ? FlightAlert.TooLowTerrain : FlightAlert.None;
        }

        int CrossedCallout(float feet, IReadOnlyList<int> gates)
        {
            int callout = 0;
            for (int i = 0; i < gates.Count; i++)
            {
                int gate = gates[i];
                if (gate <= 0 || !(previousRadioFeet > gate && feet <= gate) || !crossedGates.Add(gate)) continue;
                if (callout == 0 || gate < callout) callout = gate;
            }
            return callout;
        }
    }
}
