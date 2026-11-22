using System;

namespace Ditching.Scenario
{
    [Flags]
    public enum FlightAlert
    {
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
        public FlightAlertState Update(FlightAlertSample sample) => default;
        public void Reset() { }
    }
}
