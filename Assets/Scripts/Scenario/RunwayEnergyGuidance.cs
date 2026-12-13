using UnityEngine;
using Segment = Ditching.Scenario.DubinsPath.DubinsSegment;

namespace Ditching.Scenario
{
    // This cursor belongs to the opted-in approach. The legacy Dubins projection stays stateless.
    internal sealed class RunwayPathCursor
    {
        readonly Segment[] segments;
        Vector2 previousRadial;
        float sweptRad;
        float completedM;

        internal int Index { get; private set; }
        internal float AlongM { get; private set; }
        internal float ProgressM => completedM + Mathf.Clamp(AlongM, 0f, segments[Index].length);
        internal bool OnFinalLeg => Index == segments.Length - 1;
        internal float CrossTrackM { get; private set; }
        internal Vector2 Tangent { get; private set; }
        internal float CurvaturePerM { get; private set; }
        internal Segment Active => segments[Index];

        internal RunwayPathCursor(Segment[] segments)
        {
            this.segments = segments;
            previousRadial = Active.start - Active.center;
        }

        internal bool Sample(Vector2 position, Vector2 travel)
        {
            while (true)
            {
                var segment = Active;
                if (segment.kind == 'S')
                {
                    Tangent = Unit(segment.headingStartRad);
                    var offset = position - segment.start;
                    AlongM = Vector2.Dot(offset, Tangent);
                    CrossTrackM = Vector2.Dot(offset, Left(Tangent));
                    CurvaturePerM = 0f;
                }
                else
                {
                    var radial = position - segment.center;
                    if (radial.sqrMagnitude == 0f || previousRadial.sqrMagnitude == 0f) return false;
                    float dot = Vector2.Dot(previousRadial, radial);
                    float determinant = previousRadial.x * radial.y - previousRadial.y * radial.x;
                    // Antipodal samples provide no turn direction. A normal physics step is much smaller.
                    float delta = Mathf.Atan2(determinant, dot);
                    if (Mathf.Abs(delta) >= Mathf.PI) return false;
                    float sign = segment.kind == 'R' ? 1f : -1f;
                    sweptRad -= sign * delta;
                    previousRadial = radial;
                    AlongM = segment.radius * sweptRad;
                    CrossTrackM = sign * (radial.magnitude - segment.radius);
                    Tangent = -sign * Left(radial.normalized);
                    CurvaturePerM = sign / segment.radius;
                }

                if (OnFinalLeg || !PassedExit(segment, position, travel)) return true;
                completedM += segment.length;
                Index++;
                sweptRad = 0f;
                previousRadial = Active.start - Active.center;
            }
        }

        bool PassedExit(Segment segment, Vector2 position, Vector2 travel)
        {
            Vector2 exit = Unit(segment.headingEndRad);
            return AlongM >= segment.length && Vector2.Dot(position - segment.end, exit) >= 0f &&
                Vector2.Dot(travel, exit) > 0f;
        }

        internal static Vector2 Unit(float mathHeading)
            => new Vector2(Mathf.Cos(mathHeading), Mathf.Sin(mathHeading));

        static Vector2 Left(Vector2 v) => new Vector2(-v.y, v.x);
    }

    internal sealed class RunwayEnergyGuidance
    {
        readonly ScenarioDefinition definition;
        readonly RunwayEnergyPlanner planner;
        RunwayPathCursor cursor;
        RunwayEnergyPlan committedPlan;
        int reserveSegment;
        bool midLegChecked;
        bool previousShortfall;
        float distanceOnReplacedPlansM;
        Vector2 previousPosition;
        Vector3 previousVelocity;
        float previousAltitudeM, previousTimeSec;
        bool havePrevious;

        internal RunwayEnergyStatus Status { get; private set; }
        internal string Reason { get; private set; }
        internal int Replans { get; private set; }
        internal float FirstPlanLengthM { get; private set; }
        internal float FirstPlanLossM { get; private set; }
        internal float FirstPlanArrivalEnergyM { get; private set; }
        internal float FlownDistanceM { get; private set; }
        internal float PlannedDistanceAtProjectionM { get; private set; }
        internal float CommittedDistanceM { get; private set; }
        internal int MeasuredPlans { get; private set; }
        internal int CompletedPlans { get; private set; }
        internal float InitialGlideRangeM { get; private set; }
        internal float MinimumEnergyM => planner.MinimumEnergyM;
        internal float MaximumEnergyM => planner.MaximumEnergyM;
        internal FafApproachMeasurement Handoff { get; private set; } = FafApproachMeasurement.AwaitingCrossing;
        internal FafApproachMeasurement LastGate { get; private set; } = FafApproachMeasurement.AwaitingCrossing;
        internal float HandoffEnergyM { get; private set; }
        internal float LastGateEnergyM { get; private set; } = float.NaN;

        RunwayEnergyGuidance(ScenarioDefinition definition, RunwayEnergyPlanner planner)
        {
            this.definition = definition;
            this.planner = planner;
        }

        internal static bool Supports(TerrainPolygon site, DitchingAircraft aircraft)
            => site.kind == TerrainKind.Runway && !aircraft.HasAmbientWind;

        internal static RunwayEnergyGuidance Create(ScenarioDefinition definition, TerrainField terrain,
            TerrainPolygon site, DubinsMargin goal, DitchingAircraft aircraft)
        {
            float fafDistance = definition.FafDistanceFor(site);
            if (!goal.valid || !Supports(site, aircraft) || fafDistance <= 0f) return null;

            float length = site.TryGetRunwayEnds(out _, out _, out float runwayLength)
                ? runwayLength : goal.remainingAlongM;
            float runwayAfterThreshold = length - site.DisplacedThresholdM(goal.goalHeadingDeg);
            if (runwayAfterThreshold <= 0f) return null;

            float bestLD = aircraft.BestGlideLD;
            float fafAltitude = fafDistance / Mathf.Max(0.01f, bestLD);
            float startAltitude = aircraft.Altitude;
            float referenceTas = aircraft.BestGlideSpeed() *
                Mathf.Sqrt(Atmosphere.Density(startAltitude) / Atmosphere.Density(fafAltitude));
            var planner = new RunwayEnergyPlanner(definition, terrain, goal.goalXZ,
                WindKinematics.Track(goal.goalHeadingDeg), fafDistance, runwayAfterThreshold, bestLD, referenceTas);
            return new RunwayEnergyGuidance(definition, planner)
            {
                InitialGlideRangeM = Mathf.Max(0f, planner.Energy(startAltitude, aircraft.Airspeed)) * bestLD
            };
        }

        internal bool SteerApproach(GlideAutopilot autopilot, DitchingAircraft aircraft, float runwayHeading,
            bool flareAtEnd, out string mode)
        {
            bool onFinal = Status == RunwayEnergyStatus.HandedOff;
            mode = "EnergyApproach";
            if (!onFinal && !Steer(autopilot, aircraft)) return false;
            if (Status != RunwayEnergyStatus.HandedOff) return true;

            if (onFinal && flareAtEnd && aircraft.LowestPointAltitude() <= aircraft.Spec.runwayFlareHeightM)
            {
                autopilot.Flare(aircraft.Spec.runwayFlarePitchDeg);
                mode = "Flare";
            }
            else
            {
                autopilot.SteerFinal(planner.Faf, runwayHeading, true);
                mode = "FinalCenterline";
            }
            return true;
        }

        bool Steer(GlideAutopilot autopilot, DitchingAircraft aircraft)
        {
            Vector3 worldPosition = aircraft.Rb.worldCenterOfMass;
            var position = new Vector2(worldPosition.x, worldPosition.z);
            Vector3 velocity = aircraft.Rb.linearVelocity;
            var travel = new Vector2(velocity.x, velocity.z);
            float altitude = aircraft.Altitude, time = aircraft.SimTime;
            float energy = planner.Energy(altitude, aircraft.Airspeed);
            if (havePrevious) FlownDistanceM += Vector2.Distance(previousPosition, position);
            if (!planner.ContainsTerrain(position))
            {
                Status = RunwayEnergyStatus.NoSupportedRoute;
                Reason = "outside scenario terrain coverage";
                return false;
            }

            string replan = cursor == null ? "initial plan" : null;
            if (cursor != null)
            {
                bool valid = cursor.Sample(position, travel);
                if (valid) PlannedDistanceAtProjectionM = distanceOnReplacedPlansM + cursor.ProgressM;
                float threshold = Mathf.Max(GlideAutopilot.CrossTrackReplanFloorM,
                    GlideAutopilot.CrossTrackReplanFractionOfRadius * cursor.Active.radius);
                if (!valid || Mathf.Abs(cursor.CrossTrackM) > threshold)
                    replan = "lost path alignment";
                else if (!cursor.OnFinalLeg && ReachedReserveCheckpoint())
                {
                    float predicted = energy - committedPlan.RemainingLossM(cursor.Index, cursor.AlongM);
                    // The approximate path cost can briefly underestimate arrival energy while
                    // establishing a turn. Confirm the model shortfall at consecutive checkpoints
                    // beyond the runway-derived planning band before replacing an active route.
                    float band = planner.MaximumEnergyM - planner.MinimumEnergyM;
                    bool shortfall = predicted < planner.MinimumEnergyM - band;
                    if (shortfall && previousShortfall)
                        replan = $"persistent projected FAF energy shortfall ({predicted:F2}m)";
                    previousShortfall = shortfall;
                }
                else if (cursor.OnFinalLeg && havePrevious)
                {
                    // A crossing can authorize handoff only while following the last aligned leg.
                    var crossing = FafApproachMeasurement.AtCrossing(planner.Faf, planner.FinalDirection, 0f,
                        new Vector3(previousPosition.x, previousAltitudeM, previousPosition.y),
                        new Vector3(position.x, altitude, position.y), previousVelocity, velocity,
                        previousTimeSec, time, Vector3.zero);
                    if (crossing.HasSample)
                    {
                        CompletedPlans++;
                        LastGate = crossing;
                        float fraction = (crossing.TimeSec - previousTimeSec) / (time - previousTimeSec);
                        var atGate = Vector3.Lerp(previousVelocity, velocity, fraction);
                        var track = new Vector2(atGate.x, atGate.z);
                        float arrivalEnergy = planner.Energy(crossing.AltitudeM, crossing.TrueAirspeedMps);
                        LastGateEnergyM = arrivalEnergy;
                        if (CanHandOff(crossing, track, arrivalEnergy))
                        {
                            Handoff = crossing;
                            HandoffEnergyM = arrivalEnergy;
                            Status = RunwayEnergyStatus.HandedOff;
                            Reason = null;
                            return true;
                        }
                        replan = "FAF crossing outside the approach budget or alignment";
                    }
                    // On the established final leg, sample the actual FAF before deciding its
                    // energy. A provisional loss estimate here would turn away before the test.
                    else if (Vector2.Dot(planner.Faf - position, planner.FinalDirection) <= 0f)
                        replan = "final leg entered beyond the FAF";
                }
            }

            if (replan != null)
            {
                bool initial = cursor == null;
                if (!initial) Replans++;
                float bank = GlideAutopilot.PlanningBankDeg(autopilot.maxBankDeg, autopilot.planningBankFraction);
                float planTas = aircraft.BestGlideSpeed();
                float heading = travel.sqrMagnitude > 0f ? WindKinematics.Heading(travel) : autopilot.CurrentHeadingDeg;
                Status = planner.Find(position, heading, energy, planTas, bank, out var plan);
                Reason = replan;
                string planDescription = plan == null ? "" :
                    $", plan={plan.LengthM:F1}m/{plan.NominalDurationSec:F1}s, loss={plan.LossM:F2}m, FAF={plan.ArrivalEnergyM:F2}m";
                autopilot.diagnosticLog?.Invoke(
                    $"[Energy approach] t={time:F3}s {replan}: {Status}, energy={energy:F2}m{planDescription}");
                if (plan == null) return false;
                distanceOnReplacedPlansM = PlannedDistanceAtProjectionM;
                MeasuredPlans++;
                CommittedDistanceM += plan.LengthM;
                committedPlan = plan;
                reserveSegment = 0;
                midLegChecked = false;
                previousShortfall = false;
                if (initial)
                {
                    FirstPlanLengthM = plan.LengthM;
                    FirstPlanLossM = plan.LossM;
                    FirstPlanArrivalEnergyM = plan.ArrivalEnergyM;
                }
                cursor = new RunwayPathCursor(plan.Segments);
                if (!cursor.Sample(position, travel))
                {
                    Status = RunwayEnergyStatus.NoSupportedRoute;
                    Reason = "invalid initial projection";
                    return false;
                }
            }

            previousPosition = position;
            previousVelocity = velocity;
            previousAltitudeM = altitude;
            previousTimeSec = time;
            havePrevious = true;
            autopilot.FollowEnergyPath(cursor.Tangent, cursor.CrossTrackM, cursor.CurvaturePerM);
            return true;
        }

        // Check at each leg transition and at the midpoint of long legs. A rolling comparison at
        // every physics step can chase small deviations by continually restarting a valid path.
        bool ReachedReserveCheckpoint()
        {
            if (reserveSegment != cursor.Index)
            {
                reserveSegment = cursor.Index;
                midLegChecked = false;
                return true;
            }
            if (midLegChecked || cursor.AlongM < cursor.Active.length * 0.5f) return false;
            midLegChecked = true;
            return true;
        }

        bool CanHandOff(FafApproachMeasurement crossing, Vector2 travel, float energyM)
            => energyM >= planner.MinimumEnergyM && energyM <= planner.MaximumEnergyM &&
                crossing.DescentFpm >= 0f && crossing.IsAligned(definition, travel, planner.FinalDirection);
    }
}
