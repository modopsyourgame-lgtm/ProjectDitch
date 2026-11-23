using System;

namespace Ditching.Scenario
{
    public enum FlightAlertPower { Main, Standby, Unknown }
    public enum FlightControlLaw { Unspecified, Normal, Alternate, Direct }

    [Serializable]
    public sealed class FlightAlertEquipment
    {
        public const FlightAlert All = FlightAlert.BankAngle | FlightAlert.SinkRate | FlightAlert.TooLowFlaps |
            FlightAlert.TooLowGear | FlightAlert.AltitudeCallout | FlightAlert.TooLowTerrain | FlightAlert.PullUp |
            FlightAlert.Stall;

        // Honeywell Mode 6에서 제공하는 기존 게임 콜아웃 메뉴.
        internal static readonly int[] StandardCalloutsFeet = { 2500, 1000, 500, 400, 300, 200, 100, 50, 40, 30, 20, 10, 5 };

        public FlightAlert supported = All;
        public FlightAlert verifiedOnStandby;
        public FlightAlert inhibitedInNormalLaw;
        public int[] calloutsFeet = (int[])StandardCalloutsFeet.Clone();
    }

    [Serializable]
    public sealed class FlightAlertConditions
    {
        public FlightAlertPower power;
        public FlightControlLaw controlLaw;
        public bool useScenarioCallouts;
        public int[] scenarioCalloutsFeet = Array.Empty<int>();

        public FlightAlert AvailableFor(FlightAlertEquipment equipment)
        {
            FlightAlert available = power switch
            {
                FlightAlertPower.Main => equipment.supported,
                FlightAlertPower.Standby => equipment.supported & equipment.verifiedOnStandby,
                _ => FlightAlert.None
            };
            if (controlLaw == FlightControlLaw.Normal) available &= ~equipment.inhibitedInNormalLaw;
            return available;
        }

        public int[] CalloutsFor(FlightAlertEquipment equipment)
            => useScenarioCallouts ? scenarioCalloutsFeet ?? Array.Empty<int>()
                : equipment.calloutsFeet ?? FlightAlertEquipment.StandardCalloutsFeet;
    }
}
