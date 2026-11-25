using System;
using System.Collections.Generic;
using UnityEngine;
using Segment = Ditching.Scenario.DubinsPath.DubinsSegment;

namespace Ditching.Scenario
{
    public enum RunwayEnergyStatus
    {
        NotRequested, UnsupportedApproach, InsufficientEnergy, NoSupportedRoute, Following, HandedOff,
        EndedBeforeHandoff
    }

    internal sealed class RunwayEnergyPlan
    {
        internal readonly Segment[] Segments;
        internal readonly float LengthM;
        internal readonly float LossM;
        internal readonly float ArrivalEnergyM;
        internal readonly float NominalDurationSec;
        readonly float[] lossAfterLegM;
        readonly float bestLD, turnMultiplier;

        internal RunwayEnergyPlan(Segment[] segments, float lengthM, float lossM, float arrivalEnergyM,
            float nominalTasMps, float bestLD, float turnMultiplier)
        {
            Segments = segments;
            LengthM = lengthM;
            LossM = lossM;
            ArrivalEnergyM = arrivalEnergyM;
            NominalDurationSec = lengthM / nominalTasMps;
            this.bestLD = bestLD;
            this.turnMultiplier = turnMultiplier;
            lossAfterLegM = new float[segments.Length];
            for (int i = segments.Length - 2; i >= 0; i--)
                lossAfterLegM[i] = lossAfterLegM[i + 1] + segments[i + 1].length * LossPerMeter(segments[i + 1]);
        }

        internal float RemainingLossM(int leg, float alongM)
        {
            Segment segment = Segments[leg];
            float remaining = segment.length - Mathf.Clamp(alongM, 0f, segment.length);
            return lossAfterLegM[leg] + remaining * LossPerMeter(segment);
        }

        float LossPerMeter(Segment segment) => (segment.kind == 'S' ? 1f : turnMultiplier) / bestLD;
    }

    // Search the six Dubins connections, lateral detours, and closed circuits before the final straight.
    // Costs use the existing best-glide/turn approximation. The runway length supplies a model energy
    // band for this search; landing performance and an operational stabilized-approach envelope are separate.
    internal sealed class RunwayEnergyPlanner
    {
        // These resolutions bound the numerical search and terrain sampling, not flight acceptance.
        const float OffsetResolutionM = 1f;
        const float TerrainChordSagittaM = 1f;

        readonly TerrainField terrain;
        readonly Vector2 faf, finalDirection;
        readonly float finalHeadingRad, approachDistanceM, bestLD;
        readonly float terrainCeilingM;
        readonly List<TerrainPolygon> coverage = new List<TerrainPolygon>();
        readonly Vector2 minXZ, maxXZ;

        internal float MinimumEnergyM { get; }
        internal float MaximumEnergyM { get; }
        internal float ReferenceTasMps { get; }
        internal Vector2 Faf => faf;
        internal Vector2 FinalDirection => finalDirection;

        internal RunwayEnergyPlanner(ScenarioDefinition definition, TerrainField terrain, Vector2 faf,
            Vector2 direction, float approachDistanceM, float remainingRunwayM, float bestLD, float referenceTas)
        {
            this.terrain = terrain;
            this.faf = faf;
            finalDirection = direction;
            finalHeadingRad = Mathf.Atan2(direction.y, direction.x);
            this.approachDistanceM = approachDistanceM;
            this.bestLD = bestLD;
            MinimumEnergyM = approachDistanceM / bestLD;
            MaximumEnergyM = MinimumEnergyM + remainingRunwayM / bestLD;
            ReferenceTasMps = referenceTas;
            terrainCeilingM = MinimumEnergyM;

            minXZ = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
            maxXZ = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
            foreach (var polygon in definition.polygons)
            {
                if (polygon.pointsXZ == null || polygon.pointsXZ.Length < 3) continue;
                coverage.Add(polygon);
                foreach (var vertex in polygon.pointsXZ)
                {
                    minXZ = Vector2.Min(minXZ, vertex);
                    maxXZ = Vector2.Max(maxXZ, vertex);
                }
            }
        }

        internal float Energy(float altitudeM, float tasMps)
            => DubinsReachability.EnergyHeight(altitudeM, tasMps, ReferenceTasMps);

        internal RunwayEnergyStatus Find(Vector2 start, float startHeadingDeg, float energyM,
            float planTasMps, float bankDeg, out RunwayEnergyPlan selected)
        {
            selected = null;
            if (!float.IsFinite(energyM) || !float.IsFinite(planTasMps) || planTasMps <= 0f)
                return RunwayEnergyStatus.NoSupportedRoute;
            if (energyM < MinimumEnergyM) return RunwayEnergyStatus.InsufficientEnergy;
            float radius = DubinsPath.TurnRadius(planTasMps, bankDeg);
            if (!float.IsFinite(radius) || radius <= 0f || coverage.Count == 0)
                return RunwayEnergyStatus.NoSupportedRoute;

            float heading = DubinsPath.FromCompass(startHeadingDeg);
            // Give the heading controller its existing settling distance on the aligned final leg.
            float leadM = Mathf.Min(approachDistanceM, ReferenceTasMps * GlideAutopilot.GuidanceSettlingTimeSec);
            Vector2 lead = faf - finalDirection * leadM;
            var final = new Segment { kind = 'S', start = lead, end = faf, length = leadM,
                headingStartRad = finalHeadingRad, headingEndRad = finalHeadingRad };
            float turnMultiplier = DubinsPath.TurnSinkMultiplier(bankDeg);
            float maximumLoss = energyM - MinimumEnergyM;
            float minimumLoss = energyM - MaximumEnergyM;
            RunwayEnergyPlan best = null;
            bool anyAffordable = false;
            float coverageSpacing = Mathf.Sqrt(8f * radius * TerrainChordSagittaM);
            var direct = DubinsPath.AllCandidates(start, heading, lead, finalHeadingRad, radius);

            void Consider(Segment[] first, Segment[] second, float lossM)
            {
                if (lossM > maximumLoss) return;
                anyAffordable = true;
                if (lossM < minimumLoss) return;
                float lengthM = final.length;
                foreach (var s in first) lengthM += s.length;
                foreach (var s in second) lengthM += s.length;
                if (best != null && lengthM >= best.LengthM) return;
                var segments = new Segment[first.Length + second.Length + 1];
                first.CopyTo(segments, 0);
                second.CopyTo(segments, first.Length);
                segments[segments.Length - 1] = final;
                if (!HasCoverage(segments, coverageSpacing)) return;
                best = new RunwayEnergyPlan(segments, lengthM, lossM, energyM - lossM,
                    planTasMps, bestLD, turnMultiplier);
            }

            foreach (var connection in direct)
            {
                if (!connection.valid) continue;
                float loss = DubinsPath.AltitudeCost(connection, bestLD, bankDeg) + leadM / bestLD;
                var suffix = DubinsPath.BuildSegments(connection, start, heading);
                Consider(Array.Empty<Segment>(), suffix, loss);
            }
            // Short connections can spend the missing energy without a full circuit. Sample both sides
            // of the chord and refine each cost-band crossing, including a branch change in a connector.
            Vector2 chord = lead - start;
            if (chord.sqrMagnitude > 0f)
            {
                Vector2 middle = (lead + start) * 0.5f;
                Vector2 aside = new Vector2(-chord.y, chord.x).normalized;
                float midHeading = Mathf.Atan2(chord.y, chord.x);
                float targetLoss = (Mathf.Max(0f, minimumLoss) + maximumLoss) * 0.5f;
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 normal = aside * side;
                    float limit = DistanceToBounds(middle, normal);
                    // Start at zero offset so the crossing in the first interval is considered too.
                    float previous = 0f;
                    float previousCost = Detour(previous, false);
                    for (float offset = Mathf.Min(radius, limit); offset > previous; offset = Mathf.Min(offset + radius, limit))
                    {
                        float cost = Detour(offset, true);
                        if (float.IsFinite(previousCost) && float.IsFinite(cost) &&
                            (previousCost <= targetLoss) != (cost <= targetLoss))
                        {
                            float low = previous, high = offset;
                            bool lowCostsLess = previousCost <= targetLoss;
                            while (high - low > OffsetResolutionM)
                            {
                                float probe = (low + high) * 0.5f;
                                if ((Detour(probe, true) <= targetLoss) == lowCostsLess) low = probe;
                                else high = probe;
                            }
                            Detour(low, true);
                            Detour(high, true);
                        }
                        previous = offset;
                        previousCost = cost;
                    }

                    float Detour(float offset, bool consider)
                    {
                        Vector2 via = middle + normal * offset;
                        var outLeg = DubinsPath.Solve(start, heading, via, midHeading, radius);
                        var inLeg = DubinsPath.Solve(via, midHeading, lead, finalHeadingRad, radius);
                        float loss = DubinsPath.AltitudeCost(outLeg, bestLD, bankDeg) +
                            DubinsPath.AltitudeCost(inLeg, bestLD, bankDeg) + leadM / bestLD;
                        if (consider && loss >= minimumLoss && loss <= maximumLoss)
                            Consider(DubinsPath.BuildSegments(outLeg, start, heading),
                                DubinsPath.BuildSegments(inLeg, via, midHeading), loss);
                        return loss;
                    }
                }
            }

            float loopCost = 2f * Mathf.PI * radius * turnMultiplier / bestLD;
            float straightSettlingM = planTasMps * GlideAutopilot.GuidanceSettlingTimeSec;
            foreach (var connection in direct)
            {
                if (!connection.valid) continue;
                float baseLoss = DubinsPath.AltitudeCost(connection, bestLD, bankDeg) + leadM / bestLD;
                float roomForLoops = maximumLoss - baseLoss;
                // Fewer circuits are tried when longer tangents are needed. Each candidate is
                // constrained by available energy and by the scenario's terrain coverage.
                for (int laps = Mathf.FloorToInt(roomForLoops / loopCost); laps >= 1; laps--)
                {
                    float turningLoss = laps * loopCost;
                    var suffix = DubinsPath.BuildSegments(connection, start, heading);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        char turn = side == 1 ? 'L' : 'R';
                        // A circle needs no roll reversal between laps. An elongated circuit needs
                        // space for the existing roll/heading loop to settle on each tangent.
                        if (baseLoss + turningLoss >= minimumLoss && turningLoss <= roomForLoops)
                            Consider(Circuit(start, heading, radius, turn, laps, 0f), suffix,
                                baseLoss + turningLoss);
                        float maxStraight = (roomForLoops - turningLoss) * bestLD / (2f * laps);
                        float minStraight = Mathf.Max(straightSettlingM,
                            (minimumLoss - baseLoss - turningLoss) * bestLD / (2f * laps));
                        if (minStraight <= maxStraight)
                        {
                            float straight = (minStraight + maxStraight) * 0.5f;
                            Consider(Circuit(start, heading, radius, turn, laps, straight), suffix,
                                baseLoss + turningLoss + 2f * laps * straight / bestLD);
                        }
                    }
                }
            }

            selected = best;
            if (best != null) return RunwayEnergyStatus.Following;
            return anyAffordable ? RunwayEnergyStatus.NoSupportedRoute : RunwayEnergyStatus.InsufficientEnergy;
        }

        float DistanceToBounds(Vector2 origin, Vector2 direction)
        {
            float x = direction.x == 0f ? float.PositiveInfinity :
                ((direction.x > 0f ? maxXZ.x : minXZ.x) - origin.x) / direction.x;
            float y = direction.y == 0f ? float.PositiveInfinity :
                ((direction.y > 0f ? maxXZ.y : minXZ.y) - origin.y) / direction.y;
            return Mathf.Max(0f, Mathf.Min(x, y));
        }

        internal static Segment[] Circuit(Vector2 start, float heading, float radius,
            char turn, int laps, float straightM)
        {
            DubinsType word = turn == 'L' ? DubinsType.LSL : DubinsType.RSR;
            if (straightM == 0f)
            {
                var circle = new DubinsResult { valid = true, type = word, radius = radius, t = 2f * Mathf.PI * laps };
                var full = DubinsPath.BuildSegments(circle, start, heading);
                full[0].end = start;
                full[0].headingEndRad = heading;
                return full;
            }
            Vector2 forward = new Vector2(Mathf.Cos(heading), Mathf.Sin(heading));
            Vector2 endStraight = start + forward * straightM;
            var straight = new Segment { kind = 'S', start = start, end = endStraight,
                length = straightM, headingStartRad = heading, headingEndRad = heading };
            var turnAndReturn = new DubinsResult { valid = true, type = word,
                radius = radius, t = Mathf.PI, p = straightM / radius, q = Mathf.PI };
            var returnLeg = DubinsPath.BuildSegments(turnAndReturn, endStraight, heading);
            returnLeg[returnLeg.Length - 1].end = start;
            returnLeg[returnLeg.Length - 1].headingEndRad = heading;
            var circuit = new Segment[laps * (returnLeg.Length + 1)];
            for (int i = 0; i < circuit.Length; i += returnLeg.Length + 1)
            {
                circuit[i] = straight;
                returnLeg.CopyTo(circuit, i + 1);
            }
            return circuit;
        }

        bool HasCoverage(Segment[] segments, float spacing)
        {
            foreach (var segment in segments)
            {
                int samples = Mathf.Max(1, Mathf.CeilToInt(segment.length / spacing));
                for (int i = 0; i <= samples; i++)
                {
                    Vector2 point = DubinsPath.GroundPoint(segment, segment.length * i / samples,
                        0f, 1f, Vector2.zero, out _);
                    if (!ContainsTerrain(point) || terrain.DisplayGroundY(point) >= terrainCeilingM)
                        return false;
                }
            }
            return true;
        }

        internal bool ContainsTerrain(Vector2 position)
        {
            foreach (var polygon in coverage)
                if (polygon.Contains(position)) return true;
            return false;
        }
    }
}
