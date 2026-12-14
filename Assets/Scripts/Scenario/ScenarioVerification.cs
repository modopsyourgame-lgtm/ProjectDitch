using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>시나리오 레이어 검증. 전부 실제 PhysX 스텝으로 돌린다.</summary>
    public static class ScenarioVerification
    {
        /// <summary>시나리오 지형만 만들어 판정에 쓰는 임시 오브젝트.</summary>
        static TerrainField MakeTerrain(ScenarioDefinition def, out GameObject host)
        {
            host = new GameObject("VerifyTerrain");
            var tf = host.AddComponent<TerrainField>();
            tf.Build(def);
            return tf;
        }

        // =====================================================================
        // 검증 2 : 시작 지점 기하
        // =====================================================================
        public static string VerifyGeometry(out float bestLD)
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 검증 2 : 시작 지점에서 각 후보지까지 ===");
            sb.AppendLine($"시나리오 : {def.displayName}  (모든 좌표는 근사값, NTSB 보고서 및 지도로 검증 필요)");
            sb.AppendLine($"시작 : 좌표 ({def.startPositionXZ.x:F0}, {def.startPositionXZ.y:F0}) m, " +
                          $"고도 {def.startAltitudeM:F0} m, 속도 {def.startAirspeedMps:F0} m/s, " +
                          $"방위 {def.startHeadingDeg:F0} deg, 시각 {def.startClockTime}");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var probe = DitchSimHarness.Create(def.StartPositionWorld, def.StartRotation, def.StartVelocityWorld,
                                                  def.AircraftOrDefault);
                probe.EnsureGlidePolar();
                bestLD = probe.BestGlideLD;
                DitchSimHarness.Destroy(probe);

                float alt = def.startAltitudeM;
                sb.AppendLine($"최적 L/D = {bestLD:F2},  도달 가능 거리 = {bestLD:F2} x {alt:F0} m = {bestLD * alt / 1000f:F2} km");
                sb.AppendLine();
                sb.AppendLine(string.Format("{0,-18} {1,10} {2,12} {3,12} {4,10}",
                    "후보지", "종류", "직선거리[km]", "필요 L/D", "판정"));
                sb.AppendLine(new string('-', 68));

                var tf = MakeTerrain(def, out var host);
                foreach (var site in def.LandingSites)
                {
                    float d = TerrainField.DistanceToSite(def.StartPositionWorld, site);
                    float need = d / alt;
                    sb.AppendLine(string.Format("{0,-18} {1,10} {2,12:F2} {3,12:F2} {4,10}",
                        site.displayName,
                        site.kind == TerrainKind.Water ? "수면" : site.kind == TerrainKind.Runway ? "활주로" : "육지",
                        d / 1000f, need, need <= bestLD ? "도달 가능" : "도달 불가"));
                }
                Object.DestroyImmediate(host);
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 검증 3 / 4 : 자동조종 도달 시험
        // =====================================================================
        public enum ApproachEndReason { Touchdown, TimeLimit, BelowSafetyAltitude, EnergyApproachUnavailable }

        public struct ApproachResult
        {
            public string siteName;
            public AircraftSpec aircraftSpec;
            public bool reached;              // 접지 지점이 해당 폴리곤 안인가
            public string touchSiteName;
            public TerrainKind touchKind;
            public float touchDistanceToSite; // 접지 지점에서 목표 폴리곤까지 [m]
            public float flightTime, travelledKm, impactPitch, impactRoll, impactSink, impactSpeed, maxG;
            public float impactGroundSpeed;
            public bool overflewSite;         // 활공 경로가 폴리곤 상공을 지났는가
            public float altitudeOverSite;    // 최초 통과 시 고도 [m] (남는 고도)
            // 진단
            public float wantHeading, finalHeading, minDistToSite;
            public Vector2 startXZ, touchXZ, targetXZ, enterXZ;
            public float decisionDelay, speedAtDecision, altitudeAtDecision;
            public float timeInsideSite, distanceInsideKm, enterTime;
            public string grade;
            public float minAltitudeDuringTurn, altitudeLostInTurn, turnCompleteTime;
            public float lateralOffsetAtTurnEnd, bankDeg;
            // 최종 접근점(FAF)
            public bool hasFaf;
            public float fafDistanceM, fafRequiredAltM, fafActualAltM, fafMarginM, fafMinDistM;
            public float siteEffectiveLengthM, landLongBudgetM;
            public Vector2 fafXZ, thresholdXZ;
            public float landingHeadingDeg, fafHeadingErrorDeg;
            public bool centerlineCaptured;
            public float centerlineCaptureAltM, centerlineCaptureAlongM, crossTrackM, interceptAlongM;
            public bool fafStationPassed;      // 정렬 허용 범위 안에서 FAF 평면을 통과했는가.
            public FafApproachMeasurement fafMeasurement;
            public float captureMarginM;       // 중심선 포착 시점의 고도 여유 = alt - along/LD
            public float startAlongM, startCrossM, interceptNeedM;
            public bool interceptFeasible;     // along >= D + |cross|/tan(theta) 인가
            // 14-11의 진단 값도 비교용으로 보존한다.
            public float flownPathLengthM, dubinsPathLengthM;
            public bool touched;
            public ApproachEndReason endReason;
            public float timeLimitSec;
            public int flightSteps;
            public bool postLandingTimeLimited;
            public RunwayContactObservation runwayContact;
            public float trackedFlightM, trackedPlanM, committedPlanM;
            public int measuredPlans, completedPlans, replans;
            public FlightEnvelope envelope;
            public float altitudeAtClosestSiteM, altitudeAtPlanCompletionM, planCompletionOffsetM;
            public float firstSiteExitTimeSec, altitudeAtFirstSiteExitM;
            public float thresholdCrossTrackM, firstGuidancePlanM;
            public bool thresholdCrossed;
            public RunwayEnergyStatus energyApproachStatus;
            public string energyApproachReason;
            public int energyApproachReplans;
            public float energyFirstPlanM, energyFirstPlanLossM, energyFirstPlanArrivalM, energyApproachFlownM;
            public float energyMinFafM, energyMaxFafM, energyAtHandoffM, energyAtLastGateM;
            public FafApproachMeasurement energyHandoff, energyLastGate;
            // 최초 플레어 진입 스텝의 최저점 높이 [m]와 지령 피치 [deg]. 진입하지 않으면 NaN.
            public float flareStartLowestM, flarePitchCommandDeg;
        }

        public readonly struct RunwayContactObservation
        {
            public readonly float StationM, LandingDistanceAvailableM, SinkMps, AftPeakLoadN, AftLoadLimitN;
            // 최초 접지 스텝의 지상 속도 [m/s]와 피치 [deg]. 한계 0 은 자료 없음(미판정).
            public readonly float GroundSpeedMps, TireSpeedLimitMps, PitchDeg, TailContactPitchDeg;

            public RunwayContactObservation(float stationM, float landingDistanceAvailableM, float sinkMps,
                float aftPeakLoadN, float aftLoadLimitN, float groundSpeedMps, float tireSpeedLimitMps,
                float pitchDeg, float tailContactPitchDeg)
            {
                GroundSpeedMps = groundSpeedMps;
                TireSpeedLimitMps = tireSpeedLimitMps;
                PitchDeg = pitchDeg;
                TailContactPitchDeg = tailContactPitchDeg;
                StationM = stationM;
                LandingDistanceAvailableM = landingDistanceAvailableM;
                SinkMps = sinkMps;
                AftPeakLoadN = aftPeakLoadN;
                AftLoadLimitN = aftLoadLimitN;
            }
        }

        sealed class RunwayTrace
        {
            readonly Vector2 threshold, direction, right;
            readonly float fafDistance;
            readonly System.Action<string> log;
            float nextSample = float.PositiveInfinity;

            public RunwayTrace(Vector2 threshold, Vector2 direction, float fafDistance, System.Action<string> log)
            {
                this.threshold = threshold;
                this.direction = direction;
                right = new Vector2(direction.y, -direction.x);
                this.fafDistance = fafDistance;
                this.log = log;
            }

            public void Sample(ref ApproachResult result, Vector3 p, Vector3 next, float t, float nextTime,
                               string mode, float heading, float bank, float rollInput)
            {
                var a = new Vector2(p.x, p.z) - threshold;
                var b = new Vector2(next.x, next.z) - threshold;
                float before = Vector2.Dot(a, direction), after = Vector2.Dot(b, direction);
                float crossBefore = Vector2.Dot(a, right), crossAfter = Vector2.Dot(b, right);
                if (result.fafMeasurement.HasSample && float.IsPositiveInfinity(nextSample))
                {
                    var crossing = result.fafMeasurement;
                    Add("FAF", crossing.TimeSec, -fafDistance, crossing.CrossTrackM);
                    nextSample = crossing.TimeSec + 1f;
                }
                while (!result.thresholdCrossed && nextSample <= nextTime && nextSample >= t)
                {
                    float f = (nextSample - t) / (nextTime - t);
                    float along = Mathf.Lerp(before, after, f);
                    if (along >= 0f) break;
                    Add("1s", nextSample, along, Mathf.Lerp(crossBefore, crossAfter, f));
                    nextSample += 1f;
                }
                if (!result.thresholdCrossed && before < 0f && after >= 0f)
                {
                    float f = -before / (after - before);
                    result.thresholdCrossed = true;
                    result.thresholdCrossTrackM = Mathf.Lerp(crossBefore, crossAfter, f);
                    Add("THR", Mathf.Lerp(t, nextTime, f), 0f, result.thresholdCrossTrackM);
                }

                void Add(string label, float time, float along, float cross)
                {
                    log($"[RWY] {label} t={time:F3} along={along:F2} cross={cross:F3} mode={mode} " +
                        $"heading={heading:F2} bankCmd={bank:F2} rollInput={rollInput:F3}");
                }
            }
        }

        public struct FlightEnvelope
        {
            public float peakSinkMps, peakSinkTimeSec, bodyAlphaDeg, minWingAlphaDeg, maxWingAlphaDeg;
            public float maxAbsRollDeg;
            public int stalledWingPanelsAtPeak, maxStalledWingPanels, wingPanels;

            internal void Sample(DitchingAircraft ac)
            {
                maxAbsRollDeg = Mathf.Max(maxAbsRollDeg, Mathf.Abs(ac.RollDeg()));
                float sink = -ac.Rb.linearVelocity.y;
                bool newPeak = sink > peakSinkMps;
                float minAlpha = float.PositiveInfinity, maxAlpha = float.NegativeInfinity;
                int stalled = 0, panels = 0;
                foreach (var surface in ac.Surfaces)
                {
                    if (surface.section != Section.LeftWing && surface.section != Section.RightWing) continue;
                    panels++;
                    float alpha = surface.lastAlphaDeg;
                    if (AirfoilModel.IsStalled(alpha * Mathf.Deg2Rad)) stalled++;
                    minAlpha = Mathf.Min(minAlpha, alpha);
                    maxAlpha = Mathf.Max(maxAlpha, alpha);
                }
                maxStalledWingPanels = Mathf.Max(maxStalledWingPanels, stalled);
                if (!newPeak) return;

                Vector3 velocityBody = ac.transform.InverseTransformDirection(ac.AirVelocityWorld);
                peakSinkMps = sink;
                peakSinkTimeSec = ac.SimTime;
                bodyAlphaDeg = Mathf.Atan2(-velocityBody.y, velocityBody.z) * Mathf.Rad2Deg;
                minWingAlphaDeg = minAlpha;
                maxWingAlphaDeg = maxAlpha;
                stalledWingPanelsAtPeak = stalled;
                wingPanels = panels;
            }
        }

        // 한 계획을 확정한 위치부터 그 계획이 끝나거나 교체·중단된 스텝까지 잰다.
        // 교체·중단이면 같은 끝 위치를 활성 세그먼트에 투영해 계획 쪽도 그 지점까지만 센다.
        sealed class DubinsTracking
        {
            int revision;
            bool measuring;
            Vector2 previous;
            float progress;
            public float FlightM { get; private set; }
            public float PlanM { get; private set; }
            public float CommittedM { get; private set; }
            public int Plans { get; private set; }
            public int Completed { get; private set; }

            public void BeginIfNew(GlideAutopilot ap, Vector2 position)
            {
                if (ap.PlanRevision == revision) return;
                End();
                revision = ap.PlanRevision;
                if (!ap.TryMeasurePlan(position, out _, out float length, out _)) return;
                measuring = true;
                previous = position;
                CommittedM += length;
                Plans++;
            }

            public bool Sample(GlideAutopilot ap, Vector2 position)
            {
                if (!measuring || ap.PlanRevision != revision) return false;
                FlightM += Vector2.Distance(previous, position);
                previous = position;
                ap.TryMeasurePlan(position, out progress, out _, out bool atEnd);
                if (!atEnd) return false;
                Completed++;
                End();
                return true;
            }

            public void End()
            {
                if (!measuring) return;
                PlanM += progress;
                progress = 0f;
                measuring = false;
            }
        }

        /// <summary>
        /// 목표 후보지 방위로 '직진' 한다. 목표점을 계속 재조준하지 않는다 —
        /// 재조준하면 목표를 지나친 뒤 되돌아오려 맴돌기 때문이다.
        /// 초기 방위를 고정하고 고도를 다 쓸 때까지 직진한 뒤,
        ///   (1) 경로가 폴리곤 상공을 지났는가  (2) 접지점이 폴리곤 안인가
        /// 를 따로 기록한다.
        /// </summary>
        /// <summary>
        /// 수면 착수 플레어의 피치 목표 [deg]. §4 조합표의 P10 이다. 착수용 외부 근거는 NTSB AAR-10/03 의
        /// 양 엔진 정지 점검표(약 11 deg). 활주로 플레어에는 쓰지 않는다.
        /// </summary>
        const float WaterFlarePitchDeg = 10f;

        public static ApproachResult FlyStraight(ScenarioDefinition def, TerrainPolygon site,
                                                 bool flareAtEnd, float waterFlareAltitude = 30f,
                                                 bool measureTurn = false, float decisionDelaySec = 0f,
                                                 float maxBankDeg = 25f, System.Action<string> diagnosticLog = null,
                                                 bool measureDubinsTracking = false, bool useMaximumBankForTarget = false,
                                                 bool? useScenarioPoseForTarget = null,
                                                 System.Action<string> runwayTrace = null,
                                                 bool separateLandingBudget = false,
                                                 string runwayDirection = null, bool? useEnergyApproach = null,
                                                 System.Action<DitchingAircraft, bool> stepProbe = null)
        {
            var res = new ApproachResult
            {
                siteName = site.displayName,
                flareStartLowestM = float.NaN, flarePitchCommandDeg = float.NaN,
            };

            var ac = DitchSimHarness.CreateScenario(def);
            Vector2 wind = def.ActiveHorizontalWind;
            bool windy = ac.HasAmbientWind;
            res.aircraftSpec = ac.Spec;
            // 활주로 목표는 기체 제원의 플레어 값을, 그 밖(수면)은 착수 실험값을 쓴다.
            bool runwayTarget = site.kind == TerrainKind.Runway;
            float flareHeightM = runwayTarget ? ac.Spec.runwayFlareHeightM : waterFlareAltitude;
            float flarePitchDeg = runwayTarget ? ac.Spec.runwayFlarePitchDeg : WaterFlarePitchDeg;
            ac.EnsureGlidePolar();
            ac.elevatorTrimDeg = ac.BestGlideTrimDeg;
            Physics.SyncTransforms();
            ac.ResetRun();

            var tf = MakeTerrain(def, out var host);
            var ap = new GlideAutopilot(ac) { maxBankDeg = maxBankDeg, diagnosticLog = diagnosticLog };
            var r = new RunResult();

            Vector3 start = ac.Rb.worldCenterOfMass;
            Vector2 fromXZ0 = new Vector2(start.x, start.z);

            // [14-b] 목표(goalXZ, goalHeadingDeg)를 도달성 판정(EvaluateSite)과 같은 방식으로 고른다 —
            // 다른 기준으로 고르면 "판정은 이 방향을 최선으로 봤는데 실제로는 다른 방향으로 날았다"는
            // 어긋남이 다시 생긴다. 판정에 쓰는 함수를 그대로 재사용한다(재구현하지 않는다).
            ac.EnsureGlidePolar();
            float bestLDForGoal = ac.BestGlideLD;
            float bestSpeedForGoal = ac.BestGlideSpeed();
            // 선회 반경도 판정과 같은 기준속도(bestSpeedForGoal)로 고정한다 — 실측 순간속도를 쓰면
            // 선회 중 속도가 흔들릴 때마다 반경이 같이 흔들려 매 재계산마다 경로 형식이 바뀐다.
            ap.radiusReferenceSpeedMps = bestSpeedForGoal;
            float heForGoal = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeedForGoal);
            bool scenarioPose = useScenarioPoseForTarget ?? useMaximumBankForTarget;
            Vector2 goalStartXZ = scenarioPose ? def.startPositionXZ : fromXZ0;
            float goalStartHeading = scenarioPose ? def.startHeadingDeg : ap.AirTrackDeg;
            var goalCandidates = DubinsReachability.EvaluateSite(def, site, goalStartXZ, goalStartHeading,
                heForGoal, bestLDForGoal, bestSpeedForGoal, maxBankDeg, useMaximumBank: useMaximumBankForTarget);
            DubinsMargin goal = default; bool haveGoal = false;
            foreach (var c in goalCandidates)
                if (c.valid && (runwayDirection == null || c.dirLabel == runwayDirection) &&
                    (!haveGoal || c.marginM > goal.marginM)) { goal = c; haveGoal = true; }

            Vector2 targetXZ = haveGoal ? goal.goalXZ : site.ClosestPoint(fromXZ0);
            Vector3 target = new Vector3(targetXZ.x, 0f, targetXZ.y);
            res.dubinsPathLengthM = haveGoal ? goal.pathLengthM : float.NaN;
            float goalHeadingDeg = haveGoal ? goal.goalHeadingDeg : GlideAutopilot.HeadingToward(start, target);

            // --- 최종 접근점(FAF) : 위에서 고른 목표를 그대로 쓴다(따로 다시 고르지 않는다 —
            // 다시 고르면 조종이 향하는 곳과 여기서 재는 FAF/문턱이 서로 다른 지점을 가리킬 수 있다).
            Vector2 fromXZ = fromXZ0;
            float fafD = def.FafDistanceFor(site);
            Vector2 thrXZ, fafXZ, landDirXZ; float effLen;
            if (haveGoal)
            {
                res.hasFaf = true;
                thrXZ = goal.thresholdXZ;
                fafXZ = goal.goalXZ;
                float gr = goalHeadingDeg * Mathf.Deg2Rad;
                landDirXZ = new Vector2(Mathf.Sin(gr), Mathf.Cos(gr));
                effLen = (site.kind == TerrainKind.Runway && site.TryGetRunwayEnds(out _, out _, out float rlen))
                    ? rlen : goal.remainingAlongM;
            }
            else
            {
                res.hasFaf = site.TryGetApproach(fromXZ, fafD, out thrXZ, out fafXZ, out landDirXZ, out effLen);
            }
            res.fafDistanceM = fafD;
            res.fafXZ = fafXZ;
            res.thresholdXZ = thrXZ;
            if (site.kind == TerrainKind.Runway && res.hasFaf)
                res.fafMeasurement = FafApproachMeasurement.AwaitingCrossing;
            res.siteEffectiveLengthM = effLen;
            res.fafMinDistM = float.MaxValue;
            res.fafRequiredAltM = fafD / Mathf.Max(0.01f, ac.BestGlideLD);
            res.landLongBudgetM = effLen / Mathf.Max(0.01f, ac.BestGlideLD);
            if (windy && haveGoal && site.kind == TerrainKind.Runway)
            {
                res.fafRequiredAltM = goal.fafRequiredM;
                res.landLongBudgetM = WindKinematics.TravelTime(effLen, landDirXZ, bestSpeedForGoal, wind) *
                    (bestSpeedForGoal / bestLDForGoal);
            }
            res.landingHeadingDeg = Mathf.Atan2(landDirXZ.x, landDirXZ.y) * Mathf.Rad2Deg;

            if (res.hasFaf)
            {
                Vector2 rel0 = fromXZ - thrXZ;
                Vector2 back0 = -landDirXZ;
                Vector2 perp0 = new Vector2(landDirXZ.y, -landDirXZ.x);
                res.startAlongM = Vector2.Dot(rel0, back0);
                res.startCrossM = Vector2.Dot(rel0, perp0);
                res.interceptNeedM = Mathf.Abs(res.startCrossM) /
                    Mathf.Tan(def.finalApproachInterceptAngleDeg * Mathf.Deg2Rad);
                res.interceptFeasible = res.startAlongM >= fafD + res.interceptNeedM;
            }

            bool pastFaf = false, fafCaptured = false;
            // FAF 포착 반경. 내적만으로 '통과' 를 판정하면 종방향 위치만 보고
            // 횡방향 오프셋을 무시하므로, 시작점이 FAF 의 착륙방향 하류에 있을 때
            // t=0 에 곧바로 '통과' 로 오판해 목표 반대편으로 날아간다(LGA 에서 실측).
            const float FafCaptureRadiusM = 1000f;

            float wantHeading = GlideAutopilot.HeadingToward(start, target);
            res.wantHeading = wantHeading;
            res.startXZ = new Vector2(start.x, start.z);
            res.targetXZ = targetXZ;
            res.minDistToSite = float.MaxValue;
            float startAlt = ac.Altitude;
            float lockedHeading = float.NaN;   // 폴리곤 진입 후 유지할 방위 (중심선이 없을 때의 대체)
            Vector2 lockedAxisDir = Vector2.zero;
            bool haveCenterline = site.TryGetStripCenterline(out Vector2[] siteCenterline);
            bool turnDone = false;
            res.decisionDelay = decisionDelaySec;
            res.bankDeg = maxBankDeg;
            res.speedAtDecision = ac.Airspeed;
            res.altitudeAtDecision = ac.Altitude;
            res.minAltitudeDuringTurn = startAlt;
            Vector3 prevP = start;
            float flownLen = 0f;
            var tracking = measureDubinsTracking ? new DubinsTracking() : null;
            var trace = runwayTrace != null && haveGoal && site.kind == TerrainKind.Runway
                ? new RunwayTrace(thrXZ, landDirXZ, fafD, runwayTrace) : null;
            bool trackFinalCenterline = haveGoal && site.kind == TerrainKind.Runway && site.trackFinalCenterline;
            float stepStartTime = 0f;

            bool runEnergyApproach = useEnergyApproach ?? RunwayEnergyGuidance.Supports(site, ac);
            var energyGuidance = runEnergyApproach ? RunwayEnergyGuidance.Create(def, tf, site, goal, ac) : null;
            if (runEnergyApproach && energyGuidance == null)
            {
                res.energyApproachStatus = RunwayEnergyStatus.UnsupportedApproach;
                res.energyApproachReason = "requires a runway FAF in calm air";
            }

            float planLengthM = goal.pathLengthM;
            if (!haveGoal || useMaximumBankForTarget)
            {
                // 옛 최대뱅크 판정은 목표 선택에만 사용한다. 시간은 실제 계획뱅크 경로에서 잰다.
                float radius = DubinsPath.TurnRadius(bestSpeedForGoal, GlideAutopilot.PlanningBankDeg(maxBankDeg));
                var plan = windy
                    ? DubinsPath.SolveDrifting(fromXZ0, ap.AirTrackDeg, targetXZ, goalHeadingDeg, radius, bestSpeedForGoal, wind)
                    : DubinsPath.SolveCompass(fromXZ0, ap.CurrentHeadingDeg, targetXZ, goalHeadingDeg, radius);
                planLengthM = plan.valid ? plan.TotalLength : Vector2.Distance(fromXZ0, targetXZ);
            }
            float glideRangeM = Mathf.Max(0f, heForGoal) * bestLDForGoal;
            if (energyGuidance != null) glideRangeM = Mathf.Max(glideRangeM, energyGuidance.InitialGlideRangeM);
            res.timeLimitSec = def.ApproachTimeLimitSec(site, planLengthM,
                haveGoal && site.kind == TerrainKind.Runway, bestSpeedForGoal, glideRangeM, decisionDelaySec);
            if (windy)
            {
                float finalTime = haveGoal && site.kind == TerrainKind.Runway
                    ? WindKinematics.TravelTime(fafD, landDirXZ, bestSpeedForGoal, wind) : 0f;
                float usableGlideTime = glideRangeM / Mathf.Min(bestSpeedForGoal, ac.Spec.touchdownSpeedMps);
                res.timeLimitSec = Mathf.Max(0f, decisionDelaySec) +
                    Mathf.Max(planLengthM / bestSpeedForGoal + finalTime, usableGlideTime);
            }
            bool belowSafetyAltitude = false;
            bool energyApproachUnavailable = runEnergyApproach && energyGuidance == null;
            while (!energyApproachUnavailable && !ac.HasTouched && ac.SimTime < res.timeLimitSec)
            {
                Vector3 p = ac.Rb.worldCenterOfMass;

                float distanceToSite = TerrainField.DistanceToSite(p, site);
                if (distanceToSite < res.minDistToSite)
                {
                    res.minDistToSite = distanceToSite;
                    res.altitudeAtClosestSiteM = ac.Altitude;
                }

                // FAF 최근접 순간의 고도를 기록한다 (조준 여부와 무관하게 측정만).
                if (res.hasFaf)
                {
                    float dFaf = Vector2.Distance(new Vector2(p.x, p.z), fafXZ);
                    if (dFaf < res.fafMinDistM)
                    {
                        res.fafMinDistM = dFaf;
                        // 활주로는 중심선 위 FAF 스테이션 통과로 따로 기록한다.
                        if (site.kind != TerrainKind.Runway)
                        {
                            res.fafActualAltM = ac.Altitude;
                            res.fafHeadingErrorDeg = Mathf.Abs(
                                Mathf.DeltaAngle(windy ? ap.GroundTrackDeg : ap.CurrentHeadingDeg, res.landingHeadingDeg));
                        }
                    }
                    if (dFaf < FafCaptureRadiusM) fafCaptured = true;
                    if (fafCaptured && !pastFaf &&
                        Vector2.Dot(new Vector2(p.x, p.z) - fafXZ, landDirXZ) > 0f)
                        pastFaf = true;
                }
                bool inside = site.Contains(new Vector2(p.x, p.z));
                if (inside && !res.overflewSite)
                {
                    res.overflewSite = true;
                    res.altitudeOverSite = ac.Altitude;
                    // 폴리곤 진입 후에는 권장 접근 방위(강 축 / 활주로 방위)로 정렬해
                    // 남은 고도를 폴리곤 안에서 소진한다. 진입 방위 그대로 두면
                    // 강을 가로질러 12초 만에 빠져나가 550 m 를 버릴 수 없다.
                    lockedHeading = site.preferredHeadingDeg;
                    if (Mathf.Abs(Mathf.DeltaAngle(windy ? ap.GroundTrackDeg : ap.CurrentHeadingDeg, lockedHeading)) > 90f)
                        lockedHeading += 180f;
                    float lr = lockedHeading * Mathf.Deg2Rad;
                    lockedAxisDir = new Vector2(Mathf.Sin(lr), Mathf.Cos(lr));
                    res.enterXZ = new Vector2(p.x, p.z);
                    res.enterTime = ac.SimTime;
                }
                if (!inside && res.overflewSite && res.firstSiteExitTimeSec == 0f)
                {
                    res.firstSiteExitTimeSec = ac.SimTime;
                    res.altitudeAtFirstSiteExitM = ac.Altitude;
                }

                // [14-b] 폴리곤 밖에서는 Dubins 경로를 따른다(도달성 판정과 같은 기하) — 시작 방위
                // 고정이나 단순 점 조준이 아니다. 폴리곤 안에 들어오면(위에서) 방위를 고정해 남은
                // 고도를 소진한다 — 그 지점부터는 이미 목표(FAF/진입 축)에 도달했다고 본다.
                bool usingDubins = false;
                string mode = "Trim";
                if (ac.SimTime < decisionDelaySec)
                {
                    // 판단 지연 : 조종 입력 없음. 트림만 유지된다.
                    ac.pitchInput = ac.rollInput = ac.yawInput = 0f;
                    res.speedAtDecision = ac.Airspeed;
                    res.altitudeAtDecision = ac.Altitude;
                }
                else if (energyGuidance != null)
                {
                    if (!energyGuidance.SteerApproach(ap, ac, goalHeadingDeg, flareAtEnd, out mode))
                    {
                        energyApproachUnavailable = true;
                        break;
                    }
                }
                else if (flareAtEnd && ac.LowestPointAltitude() <= flareHeightM)
                {
                    ap.Flare(flarePitchDeg);
                    mode = "Flare";
                }
                else if (!float.IsNaN(lockedHeading))
                {
                    mode = "PolygonHeading";
                    // [14-b] 강처럼 굽은 띠 폴리곤은 고정 방위 직진이 옆으로 밀려난다(수로가 휘어 있으므로) —
                    // RiverCapacityVerification.FlyAlongRiver 가 이미 겪은 문제와 같다. 중심선이 있으면
                    // 그 위의 전방주시점을 매 스텝 다시 조준한다(굽은 길을 따라간다). 활주로처럼 중심선이
                    // 없는 폴리곤(TryGetStripCenterline 실패)은 기존대로 고정 방위를 쓴다 — 직선이라 문제 없다.
                    if (haveCenterline)
                    {
                        Vector2 cp = new Vector2(p.x, p.z);
                        Vector2 aim = RiverCapacityVerification.LookAheadOnCenterline(
                            siteCenterline, cp, lockedAxisDir, RiverCapacityVerification.LookAheadM);
                        ap.SteerToPoint(new Vector3(aim.x, 0f, aim.y));
                    }
                    else if (trackFinalCenterline && ap.PlanComplete)
                    {
                        ap.SteerFinal(targetXZ, goalHeadingDeg, true);
                        mode = "FinalCenterline";
                    }
                    else
                    {
                        ap.SteerToGroundTrack(lockedHeading);
                    }
                }
                else
                {
                    // [측정 전용] 활주로 중심선·FAF 통과 여부는 계속 기록한다 — 더는 조종에는 쓰지
                    // 않는다(조종은 아래 SteerAlongDubins 하나로 통일했다). 대조용 진단으로 남긴다.
                    if (res.hasFaf && site.kind == TerrainKind.Runway)
                    {
                        Vector2 pXZ = new Vector2(p.x, p.z);
                        Vector2 rel = pXZ - thrXZ;
                        Vector2 back = -landDirXZ;
                        Vector2 perp = new Vector2(landDirXZ.y, -landDirXZ.x);
                        float along = Vector2.Dot(rel, back);
                        float cross = Vector2.Dot(rel, perp);
                        res.crossTrackM = cross;
                        if (Mathf.Abs(cross) <= def.centerlineCaptureToleranceM && along > 0f)
                        {
                            if (!res.centerlineCaptured)
                            {
                                res.centerlineCaptured = true;
                                res.centerlineCaptureAltM = ac.Altitude;
                                res.centerlineCaptureAlongM = along;
                                res.captureMarginM = windy
                                    ? ac.Altitude - WindKinematics.TravelTime(along, landDirXZ, bestSpeedForGoal, wind) *
                                        (bestSpeedForGoal / bestLDForGoal)
                                    : ac.Altitude - along / Mathf.Max(0.01f, ac.BestGlideLD);
                            }
                        }
                    }
                    ap.SteerAlongDubins(targetXZ, goalHeadingDeg, trackFinalCenterline);
                    usingDubins = ap.TrackingCommittedPlan;
                    mode = usingDubins ? "Dubins" : ap.PlanComplete
                        ? (trackFinalCenterline ? "FinalCenterline" : "FinalHeading") : "Fallback";
                }

                if (mode == "Flare" && float.IsNaN(res.flareStartLowestM))
                {
                    res.flareStartLowestM = ac.LowestPointAltitude();
                    res.flarePitchCommandDeg = ap.LastFlarePitchDeg;
                }

                if (usingDubins) tracking?.BeginIfNew(ap, new Vector2(p.x, p.z));
                else tracking?.End();
                if (res.firstGuidancePlanM == 0f && tracking != null &&
                    ap.TryMeasurePlan(new Vector2(p.x, p.z), out _, out float length, out _))
                    res.firstGuidancePlanM = length;
                bool awaitingFaf = res.fafMeasurement.Status == FafDescentStatus.NotReached;
                Vector3 beforeFafVelocity = awaitingFaf ? ac.Rb.linearVelocity : default;
                if (trace != null || awaitingFaf) stepStartTime = ac.SimTime;
                DitchSimHarness.Step(ac, r);
                if (tracking != null && !ac.HasTouched)
                    res.envelope.Sample(ac);
                Vector3 next = ac.Rb.worldCenterOfMass;
                if (awaitingFaf)
                {
                    var crossing = FafApproachMeasurement.AtCrossing(fafXZ, landDirXZ, ac.waterLevelY,
                        p, next, beforeFafVelocity, ac.Rb.linearVelocity, stepStartTime, ac.SimTime, ac.AmbientWindWorld);
                    if (crossing.IsAligned(def))
                    {
                        res.fafMeasurement = crossing;
                        res.fafStationPassed = true;
                        res.fafActualAltM = crossing.AltitudeM;
                        res.fafHeadingErrorDeg = crossing.TrackErrorDeg;
                    }
                }
                trace?.Sample(ref res, p, next, stepStartTime, ac.SimTime, mode,
                              ap.CurrentHeadingDeg, ap.BankCommandDeg, ac.rollInput);
                // 계측 실험용. 두 번째 인자는 정렬한 FAF 평면 통과를 이미 지났는지다.
                stepProbe?.Invoke(ac, res.fafStationPassed);
                flownLen += Vector3.Distance(prevP, next);
                prevP = next;
                Vector2 nextXZ = new Vector2(next.x, next.z);
                if (usingDubins && tracking != null && tracking.Sample(ap, nextXZ))
                {
                    res.altitudeAtPlanCompletionM = ac.Altitude;
                    res.planCompletionOffsetM = Vector2.Distance(nextXZ, targetXZ);
                }

                if (measureTurn && !turnDone)
                {
                    res.minAltitudeDuringTurn = Mathf.Min(res.minAltitudeDuringTurn, ac.Altitude);
                    if (Mathf.Abs(Mathf.DeltaAngle(ap.CurrentHeadingDeg, wantHeading)) < 5f)
                    {
                        turnDone = true;
                        res.turnCompleteTime = ac.SimTime;
                        res.altitudeLostInTurn = startAlt - ac.Altitude;
                        // 목표 방위 축에 대한 횡방향 이동
                        Vector3 axis = ScenarioDefinition.HeadingToDir(wantHeading);
                        Vector3 rel = new Vector3(p.x - start.x, 0f, p.z - start.z);
                        res.lateralOffsetAtTurnEnd = (rel - Vector3.Dot(rel, axis) * axis).magnitude;
                    }
                }
                if (ac.Altitude < -50f)
                {
                    belowSafetyAltitude = true;
                    break;
                }
            }

            Vector3 touch = ac.Rb.worldCenterOfMass;
            res.touchXZ = new Vector2(touch.x, touch.z);
            res.finalHeading = ap.CurrentHeadingDeg;
            res.touchKind = tf.Classify(touch, out string tn);
            res.touchSiteName = tn;
            res.touchDistanceToSite = TerrainField.DistanceToSite(touch, site);
            res.reached = site.Contains(new Vector2(touch.x, touch.z));
            res.flightTime = ac.SimTime;
            res.travelledKm = Vector3.Distance(new Vector3(start.x, 0, start.z), new Vector3(touch.x, 0, touch.z)) / 1000f;
            res.flownPathLengthM = flownLen;
            res.touched = ac.HasTouched;
            if (runEnergyApproach && !res.touched) res.reached = false;
            res.flightSteps = r.steps;
            res.endReason = res.touched ? ApproachEndReason.Touchdown
                : energyApproachUnavailable ? ApproachEndReason.EnergyApproachUnavailable
                : belowSafetyAltitude ? ApproachEndReason.BelowSafetyAltitude : ApproachEndReason.TimeLimit;
            if (energyGuidance != null)
            {
                bool endedBeforeHandoff = energyGuidance.Status == RunwayEnergyStatus.Following;
                res.energyApproachStatus = endedBeforeHandoff
                    ? RunwayEnergyStatus.EndedBeforeHandoff : energyGuidance.Status;
                res.energyApproachReason = endedBeforeHandoff
                    ? res.endReason.ToString() : energyGuidance.Reason;
                res.energyApproachReplans = energyGuidance.Replans;
                res.energyFirstPlanM = energyGuidance.FirstPlanLengthM;
                res.energyFirstPlanLossM = energyGuidance.FirstPlanLossM;
                res.energyFirstPlanArrivalM = energyGuidance.FirstPlanArrivalEnergyM;
                res.energyApproachFlownM = energyGuidance.FlownDistanceM;
                res.energyMinFafM = energyGuidance.MinimumEnergyM;
                res.energyMaxFafM = energyGuidance.MaximumEnergyM;
                res.energyAtHandoffM = energyGuidance.HandoffEnergyM;
                res.energyAtLastGateM = energyGuidance.LastGateEnergyM;
                res.energyHandoff = energyGuidance.Handoff;
                res.energyLastGate = energyGuidance.LastGate;
            }
            if (res.endReason == ApproachEndReason.TimeLimit)
                Debug.Log($"[접근 종료] {site.displayName}: 시간 상한 도달 ({res.flightTime:F3}/{res.timeLimitSec:F3}s, {res.flightSteps} 스텝), 미접지");
            if (tracking != null)
            {
                tracking.End();
                res.trackedFlightM = energyGuidance?.FlownDistanceM ?? tracking.FlightM;
                res.trackedPlanM = energyGuidance?.PlannedDistanceAtProjectionM ?? tracking.PlanM;
                res.committedPlanM = energyGuidance?.CommittedDistanceM ?? tracking.CommittedM;
                res.measuredPlans = energyGuidance?.MeasuredPlans ?? tracking.Plans;
                res.completedPlans = energyGuidance?.CompletedPlans ?? tracking.Completed;
                res.replans = energyGuidance?.Replans ?? Mathf.Max(0, ap.PlanRevision - 1);
            }
            if (res.overflewSite)
            {
                res.distanceInsideKm = Vector2.Distance(res.enterXZ, res.touchXZ) / 1000f;
                res.timeInsideSite = ac.ImpactTime - res.enterTime;
            }
            res.impactPitch = ac.ImpactPitchDeg;
            res.impactRoll = ac.ImpactRollDeg;
            res.impactSink = ac.ImpactSinkRate;
            res.impactSpeed = ac.ImpactAirspeed;
            res.impactGroundSpeed = ac.ImpactGroundSpeed;

            // 접지 후 정지까지 돌려 등급 확정 (육지면 그대로 F)
            if (res.touched && res.touchKind != TerrainKind.Land)
            {
                ac.pitchInput = ac.rollInput = ac.yawInput = 0f;
                // 완주 시험에서는 접근에 쓴 시간이 접지 후 정지 검증의 시간을 깎지 않게 한다.
                float landingDeadline = separateLandingBudget ? res.flightTime + res.timeLimitSec : res.timeLimitSec;
                float stopT = -1f;
                while (ac.SimTime < landingDeadline)
                {
                    DitchSimHarness.Step(ac, r);
                    if (ac.HasStopped) { if (stopT < 0f) stopT = ac.SimTime; if (ac.SimTime - stopT > 1f) break; }
                }
                res.postLandingTimeLimited = ac.SimTime >= landingDeadline &&
                    (stopT < 0f || ac.SimTime - stopT <= 1f);
                if (res.postLandingTimeLimited)
                    Debug.Log($"[접지 후 정산] {site.displayName}: 시간 상한 도달 ({ac.SimTime:F3}/{landingDeadline:F3}s)");
            }
            DitchSimHarness.Collect(ac, r);
            if (site.kind == TerrainKind.Runway)
            {
                float station = Vector2.Dot(res.touchXZ - res.thresholdXZ, landDirXZ);
                float runwayLength = res.siteEffectiveLengthM - site.DisplacedThresholdM(res.landingHeadingDeg);
                res.runwayContact = new RunwayContactObservation(res.touched ? station : float.NaN, runwayLength,
                    res.touched ? res.impactSink : float.NaN,
                    res.touched ? ac.SectionMaxLoad[(int)Section.AftFuselageTail] : float.NaN, ac.limitAftFuselageTail,
                    res.touched ? res.impactGroundSpeed : float.NaN, ac.Spec.maxTireGroundSpeedMps,
                    res.touched ? res.impactPitch : float.NaN, ac.Spec.tailContactPitchDeg);
            }
            res.maxG = r.maxG;
            res.grade = !res.touched ? "미접지" : res.touchKind == TerrainKind.Land ? "F (육지 충돌)" : r.grade;
            bool fafValid = site.kind != TerrainKind.Runway || res.fafStationPassed;
            res.fafMarginM = fafValid ? res.fafActualAltM - res.fafRequiredAltM : float.NaN;

            Object.DestroyImmediate(host);
            DitchSimHarness.Destroy(ac);
            return res;
        }

        public static string VerifyApproaches()
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 검증 3 : 자동조종 직진 도달 시험 ===");
            sb.AppendLine("최적 활공 자세 유지 + 방위 추종. 접지 30 m 전 피치 10 deg 플레어.");
            sb.AppendLine("조종면 편향 속도 한계가 그대로 적용되므로 사람이 못 낼 입력은 여기서도 못 낸다.");
            sb.AppendLine();
            sb.AppendLine(string.Format("{0,-18} {1,9} {2,11} {3,9} {4,-14} {5,9} {6,8} {7,8} {8,7} {9}",
                "목표", "상공통과", "통과시고도", "접지판정", "실제 접지", "이동[km]", "강하율", "속도", "최대G", "등급"));
            sb.AppendLine(new string('-', 118));

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                foreach (var site in def.LandingSites)
                {
                    var r = FlyStraight(def, site, true);
                    sb.AppendLine(string.Format(
                        "{0,-18} {1,9} {2,11} {3,9} {4,-14} {5,9:F2} {6,8:F2} {7,8:F1} {8,7:F2} {9}",
                        r.siteName,
                        r.overflewSite ? "통과" : "미도달",
                        r.overflewSite ? $"{r.altitudeOverSite:F0} m" : "-",
                        r.reached ? "폴리곤 안" : "폴리곤 밖",
                        r.touchSiteName, r.travelledKm, r.impactSink, r.impactSpeed, r.maxG, r.grade));
                    sb.AppendLine($"    [진단] 목표방위 {r.wantHeading:F1} deg -> 최종방위 {r.finalHeading:F1} deg, " +
                                  $"경로상 최소거리 {r.minDistToSite:F0} m,  " +
                                  $"시작({r.startXZ.x:F0},{r.startXZ.y:F0}) 목표({r.targetXZ.x:F0},{r.targetXZ.y:F0}) 접지({r.touchXZ.x:F0},{r.touchXZ.y:F0})");
                    if (r.fafMeasurement.Status != FafDescentStatus.NotApplicable)
                        sb.AppendLine($"    [FAF 계측] {r.fafMeasurement.Describe()}");
                    if (!r.overflewSite)
                        sb.AppendLine($"    -> 상공에 닿지 못함. 접지 지점에서 {r.siteName} 까지 {r.touchDistanceToSite:F0} m 부족");
                    else if (!r.reached)
                        sb.AppendLine($"    -> 상공은 {r.altitudeOverSite:F0} m 고도로 통과했으나 고도가 남아 지나침. " +
                                      $"접지 지점에서 {r.touchDistanceToSite:F0} m 밖 (고도 관리 필요)");
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // [14-b/14-d 신설] Dubins 여유가 양수인 대표 후보를 실제로 날려 정말 닿는지 확인한다.
        //
        // "판정은 닿는다는데 자동조종은 못 간다" 는 불일치가 이 프로젝트에서 네 번 반복됐다
        // (목표 지나친 뒤 맴돌기 / 시작 방위 고정으로 밀림 / 활주로 폭 못 통과 / 큰 선회각 못 따라감).
        // GlideAutopilot.SteerAlongDubins 로 판정과 같은 경로를 실제로 날게 고친 뒤로는, 이 성질
        // (여유 양수 -> 실제로 도달)이 항상 성립해야 한다 — 어긋나면 그 자체가 구현 결함이다.
        //
        // [14-d] 경로 확정 후 추종으로 재설계한 뒤에는 "닿았는가" 만으로는 부족하다 — [14-c] 진단이
        // 보여준 대로 닿아도 Dubins 해경로보다 훨씬 헤매며 닿을 수 있다(여유가 그 방황을 버텨준
        // 것뿐). 실비행경로 ÷ Dubins 해경로 비율을 같이 재고, PathLengthRatioMax 를 판정에 넣는다.
        //
        // 모든 후보를 비행해 추종 품질을 기록하고, 계획뱅크 여유가 양수인 후보에는 실제 접지를 요구한다.
        // =====================================================================
        public struct DubinsVsFlownRow
        {
            public string scenarioName, siteName;
            public float maximumBankMarginM, planningBankDeg, dubinsMarginM;
            public bool reached, touched;
            public bool isRunway;
            public RunwayContactObservation runwayContact;
            public string touchSiteName;
            public float touchDistanceToSiteM;
            public string grade;
            public float trackedFlightM, trackedPlanM, pathLengthRatio;
        }

        /// <summary>실비행경로가 Dubins 해경로의 이 배수를 넘으면 "경로를 추종했다"고 볼 수 없다.
        /// [14-d] 게인 설계값(정착시간 12 s 등)이 이 목표를 달성하는지는 실측으로 확인한다 — 임의로
        /// 완화하지 않는다.</summary>
        public const float PathLengthRatioMax = 1.15f;

        public static string VerifyAutopilotReachesPositiveDubins(out System.Collections.Generic.List<DubinsVsFlownRow> rows)
        {
            var sb = new StringBuilder();
            rows = new System.Collections.Generic.List<DubinsVsFlownRow>();
            sb.AppendLine("=== T50 계획뱅크 도달성 및 확정 경로 추종 품질 ===");
            sb.AppendLine($"  각 후보에서 최대뱅크 판정과 계획뱅크 판정을 나란히 잰다. 최대뱅크 후보 20~50°의 {GlideAutopilot.DefaultPlanningBankFraction:P0}로 계획한다.");
            sb.AppendLine("  확정부터 종료·교체·추종 중단까지 수평 비행거리 / 같은 구간의 확정 경로 길이. 부분 계획은 종료점 투영까지.");
            sb.AppendLine($"  전체 후보 추종 품질을 표시한다. 계획 여유 양수 후보에는 목표 접지와 길이비 ≤ {PathLengthRatioMax:F2}를 요구한다.");
            sb.AppendLine();

            var scenarios = new (string name, ScenarioDefinition def)[]
            {
                ("허드슨", HudsonScenario.Create()),
                ("김리", GimliScenario.Create()),
            };

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                foreach (var (scenarioName, def) in scenarios)
                {
                    sb.AppendLine($"--- {scenarioName} ---");
                    // 주의 : BestGlideSpeed() 는 고도(공기밀도)에 의존한다 — RiverCapacityVerification 처럼
                    // 3000 m 고정 프로브를 쓰면 시나리오 실제 시작고도의 값과 달라진다. 공식 Dubins 계산과
                    // 반드시 같은 값을 써야 하므로 DubinsVerification.Probe 를 그대로 재사용한다.
                    DubinsVerification.Probe(def, out float bestLD, out float bestSpeed);
                    float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);

                    foreach (var site in def.LandingSites)
                    {
                        var bestPlan = DubinsReachability.BestPlanningBank(def, site, def.startPositionXZ,
                            def.startHeadingDeg, he, bestLD, bestSpeed, out float bestBank);
                        float bestMargin = bestPlan.valid ? bestPlan.marginM : float.NegativeInfinity;
                        float maximumMargin = float.NegativeInfinity;
                        float maximumBestBank = bestBank;
                        foreach (float bank in DubinsVerification.Banks)
                        {
                            foreach (var m in DubinsReachability.EvaluateSite(def, site, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, bank, useMaximumBank: true))
                                if (m.valid && m.marginM > maximumMargin) { maximumMargin = m.marginM; maximumBestBank = bank; }
                        }

                        float plannedBank = GlideAutopilot.PlanningBankDeg(bestBank);
                        sb.AppendLine($"  {site.displayName,-18} 최대뱅크 판정 {maximumMargin:F3} m @ {maximumBestBank:F2}° / " +
                                      $"계획뱅크 판정 {bestMargin:F3} m @ {plannedBank:F2}° (조종 상한 {bestBank:F0}°)");
                        var r = FlyStraight(def, site, true, maxBankDeg: bestBank, measureDubinsTracking: true);
                        float ratio = r.trackedPlanM > 0f ? r.trackedFlightM / r.trackedPlanM : float.NaN;
                        rows.Add(new DubinsVsFlownRow
                        {
                            scenarioName = scenarioName, siteName = site.displayName,
                            maximumBankMarginM = maximumMargin, planningBankDeg = plannedBank, dubinsMarginM = bestMargin,
                            reached = r.reached, touched = r.touched, touchSiteName = r.touchSiteName, touchDistanceToSiteM = r.touchDistanceToSite,
                            isRunway = site.kind == TerrainKind.Runway, runwayContact = r.runwayContact,
                            grade = r.grade,
                            trackedFlightM = r.trackedFlightM, trackedPlanM = r.trackedPlanM, pathLengthRatio = ratio
                        });
                        sb.AppendLine($"    -> {(r.touched ? "접지" : "미접지")} / 목표 폴리곤 {(r.reached ? "안" : "밖")}, " +
                                      $"{r.touchSiteName}, 목표까지 {r.touchDistanceToSite:F0} m, 등급 {r.grade} / " +
                                      $"추종 {ratio:F3} ({r.trackedFlightM:F1}/{r.trackedPlanM:F1} m), " +
                                      $"완주 계획 {r.completedPlans}/{r.measuredPlans}, 확정한 전체 길이 {r.committedPlanM:F1} m");
                        string end = r.endReason switch
                        {
                            ApproachEndReason.TimeLimit => "시간 상한 도달",
                            ApproachEndReason.BelowSafetyAltitude => "고도 안전 중단",
                            ApproachEndReason.EnergyApproachUnavailable => "에너지 접근 중단",
                            _ => "접지"
                        };
                        sb.AppendLine($"    종료 {end}, {r.flightTime:F3}/{r.timeLimitSec:F3} s, {r.flightSteps} 스텝, " +
                                      $"위치 ({r.touchXZ.x:F1}, {r.touchXZ.y:F1}) m");
                        sb.AppendLine(System.FormattableString.Invariant(
                            $"T50-flight|{scenarioName}|{site.displayName}|{r.energyApproachStatus}|{r.touched}|{r.reached}|{r.touchDistanceToSite:R}|{r.grade}|{r.flightTime:R}|{r.touchXZ.x:R}|{r.touchXZ.y:R}|{r.fafMarginM:R}|{r.endReason}"));
                        var peak = r.envelope;
                        sb.AppendLine($"    실비행 기체 {r.aircraftSpec.displayName}, {r.aircraftSpec.massKg:F0} kg / " +
                                      $"최대 강하 {peak.peakSinkMps:F5} m/s @ {peak.peakSinkTimeSec:F5} s, " +
                                      $"받음각 동체 {peak.bodyAlphaDeg:F4}°, 날개 {peak.minWingAlphaDeg:F4}~{peak.maxWingAlphaDeg:F4}°, " +
                                      $"실속 패널 {peak.stalledWingPanelsAtPeak}/{peak.wingPanels} (비행 중 최대 {peak.maxStalledWingPanels}), " +
                                      $"최대 절대 롤 {peak.maxAbsRollDeg:F3}°, 재계획 {r.replans}");
                        if (site.kind == TerrainKind.Runway)
                        {
                            if (r.touched)
                            {
                                Vector2 track = WindKinematics.Track(r.landingHeadingDeg);
                                Vector2 right = new Vector2(track.y, -track.x);
                                Vector2 offset = r.touchXZ - r.thresholdXZ;
                                float along = Vector2.Dot(offset, track), cross = Vector2.Dot(offset, right);
                                float runwayEnd = r.siteEffectiveLengthM - site.DisplacedThresholdM(r.landingHeadingDeg);
                                float leftEdge = float.PositiveInfinity, rightEdge = float.NegativeInfinity;
                                foreach (var vertex in site.pointsXZ)
                                {
                                    float lateral = Vector2.Dot(vertex - r.thresholdXZ, right);
                                    leftEdge = Mathf.Min(leftEdge, lateral);
                                    rightEdge = Mathf.Max(rightEdge, lateral);
                                }
                                float sideOutside = Mathf.Max(0f, Mathf.Max(leftEdge - cross, cross - rightEdge));
                                sb.AppendLine(System.FormattableString.Invariant(
                                    $"T50-runway-offset|{site.displayName}|{r.landingHeadingDeg:R}|{along:R}|{Mathf.Max(0f, -along):R}|{Mathf.Max(0f, along - runwayEnd):R}|{cross:R}|{sideOutside:R}"));
                            }
                            if (r.fafMeasurement.Status != FafDescentStatus.NotApplicable)
                                sb.AppendLine($"    [FAF 계측] {r.fafMeasurement.Describe()}");
                            sb.AppendLine($"    활주로 최근접 {r.minDistToSite:F1} m @ 고도 {r.altitudeAtClosestSiteM:F1} m / " +
                                          $"FAF부터 진입단까지 {r.fafDistanceM:F0} m, 활주로 길이 {r.siteEffectiveLengthM:F0} m");
                            if (r.completedPlans > 0)
                                sb.AppendLine($"    마지막 계획 완료 고도 {r.altitudeAtPlanCompletionM:F1} m, FAF에서 {r.planCompletionOffsetM:F1} m, " +
                                              $"FAF 필요 고도 {r.fafRequiredAltM:F1} m");
                            if (r.overflewSite)
                                sb.AppendLine($"    폴리곤 진입 {r.enterTime:F1} s @ 고도 {r.altitudeOverSite:F1} m");
                            if (r.firstSiteExitTimeSec > 0f)
                                sb.AppendLine($"    첫 폴리곤 이탈 {r.firstSiteExitTimeSec:F1} s @ 고도 {r.altitudeAtFirstSiteExitM:F1} m");
                        }
                    }
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // [14-c 진단] SteerAlongDubins 재계산 로그 — "해 형식 불안정" 가설 검증.
        //
        // 라과디아 04/22(RWY22) 만 T50 에서 실패한다. 후보 가설 : 목표까지 남은 두 후보
        // 형식(예: LSL/RSR)의 길이가 서로 팽팽하면(거의 동률) 2 초 재계산마다 위치가 조금만
        // 움직여도 최단 형식이 뒤바뀌어 지령 선회 방향이 통째로 반대가 될 수 있다. 허드슨강은
        // 선회각이 162.5 도로 한쪽에 확실히 치우쳐 있어 이 불안정이 안 드러날 것으로 예상되는
        // 대조군이다. 고치기 전에 먼저 실측만 한다 — 가설이 틀리면 틀린 대로 보고하고 멈춘다.
        // =====================================================================
        public static string VerifyDubinsFollowDiagnostic()
        {
            var def = HudsonScenario.Create();
            TerrainPolygon hudson = default, lga = default;
            foreach (var s in def.LandingSites)
            {
                if (s.displayName == "허드슨강") hudson = s;
                if (s.displayName == "라과디아 04/22") lga = s;
            }

            var sb = new StringBuilder();
            sb.AppendLine("=== [14-c 진단] Dubins 재계산 로그 — 허드슨(대조군) vs 라과디아(실패 사례) ===");

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                DubinsVerification.Probe(def, out float bestLD, out float bestSpeed);
                float he = DubinsReachability.EnergyHeight(def.startAltitudeM, def.startAirspeedMps, bestSpeed);

                foreach (var pair in new[] { (site: hudson, label: "허드슨강(대조군)"), (site: lga, label: "라과디아 04/22(실패 사례)") })
                {
                    float bestMargin = float.NegativeInfinity;
                    float bestBank = DubinsVerification.Banks[0];
                    foreach (float bank in DubinsVerification.Banks)
                        foreach (var m in DubinsReachability.EvaluateSite(def, pair.site, def.startPositionXZ, def.startHeadingDeg, he, bestLD, bestSpeed, bank))
                            if (m.valid && m.marginM > bestMargin) { bestMargin = m.marginM; bestBank = bank; }

                    sb.AppendLine();
                    sb.AppendLine($"--- {pair.label} : 대표 여유 {bestMargin:+0;-0} m, 뱅크 {bestBank:F0} deg ---");

                    var log = new StringBuilder();
                    var r = FlyStraight(def, pair.site, true, 30f, false, 0f, bestBank, s => log.AppendLine(s));

                    string[] lines = log.ToString().Split('\n');
                    int resolveCount = 0, typeChangeCount = 0;
                    float minGap = float.PositiveInfinity;
                    string firstChangeLine = "";
                    foreach (var raw in lines)
                    {
                        string ln = raw.TrimEnd('\r');
                        if (ln.Length == 0) continue;
                        resolveCount++;
                        int gi = ln.IndexOf("2위와차이=");
                        if (gi >= 0)
                        {
                            int gs = gi + "2위와차이=".Length;
                            int ge = ln.IndexOf('m', gs);
                            if (ge > gs && float.TryParse(ln.Substring(gs, ge - gs), out float gap) && gap < minGap)
                                minGap = gap;
                        }
                        if (ln.Contains("<<< 형식 바뀜"))
                        {
                            typeChangeCount++;
                            if (firstChangeLine.Length == 0) firstChangeLine = ln;
                        }
                    }

                    sb.AppendLine($"  재계산 횟수 {resolveCount}, 형식 바뀐 횟수 {typeChangeCount}, 최소 2위와의 길이차 {minGap:F0} m");
                    if (typeChangeCount > 0)
                        sb.AppendLine($"  첫 변경 : {firstChangeLine}");
                    sb.AppendLine($"  결과 : 접지 {(r.reached ? "폴리곤 안(도달)" : "폴리곤 밖(불일치)")}, {r.touchSiteName}, " +
                                  $"목표까지 {r.touchDistanceToSite:F0} m, 등급 {r.grade}");
                    float ratio = (!float.IsNaN(r.dubinsPathLengthM) && r.dubinsPathLengthM > 0f)
                        ? r.flownPathLengthM / r.dubinsPathLengthM : float.NaN;
                    sb.AppendLine($"  실제 비행경로 {r.flownPathLengthM:F0} m / Dubins 해 경로 {r.dubinsPathLengthM:F0} m = 비율 {ratio:F2}");

                    sb.AppendLine("  [원본 로그]");
                    foreach (var raw in lines)
                    {
                        string ln = raw.TrimEnd('\r');
                        if (ln.Length > 0) sb.AppendLine("    " + ln);
                    }
                }

                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 판단 지연 허용치 — 이 값이 곧 게임의 난이도다
        // =====================================================================
        /// <summary>
        /// 엔진 정지 후 N 초간 아무 조작 없이 직진 활공하다가 선회를 개시한다.
        /// 폴리곤 '안에 접지' 하는 최대 N 을 찾는다.
        /// </summary>
        public static string VerifyDecisionDelay(out int[] maxDelays)
        {
            var def = HudsonScenario.Create();
            const float flareAlt = 30f;
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 검증 1 : 판단 지연 허용치 ===");
            sb.AppendLine("엔진 정지 후 N 초간 조종 입력 없음(트림만 유지) -> 선회 개시 -> 폴리곤 진입 후 축 정렬 -> " +
                          $"수면은 최저점 {flareAlt} m 에서 피치 10 deg 플레어, 활주로는 기체 제원의 높이·피치");
            sb.AppendLine("도달 판정 = '폴리곤 안에 접지'. 상공 통과만으로는 인정하지 않는다.");
            sb.AppendLine();

            var sites = new System.Collections.Generic.List<TerrainPolygon>(def.LandingSites);
            maxDelays = new int[sites.Count];

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);

                for (int i = 0; i < sites.Count; i++)
                {
                    var site = sites[i];
                    sb.AppendLine($"--- {site.displayName} ---");
                    sb.AppendLine(string.Format("{0,7} {1,9} {2,10} {3,10} {4,9} {5,9} {6,8} {7}",
                        "지연[s]", "접지판정", "지연후속도", "지연후고도", "여유거리", "강내비행", "최대G", "등급"));
                    sb.AppendLine(new string('-', 82));

                    int best = -1, consecutiveFail = 0;
                    for (int n = 0; n <= 90 && consecutiveFail < 4; n++)
                    {
                        var r = FlyStraight(def, site, true, flareAlt, false, n);
                        if (r.reached) { best = n; consecutiveFail = 0; }
                        else consecutiveFail++;

                        if (r.reached || n % 5 == 0 || consecutiveFail == 1)
                            sb.AppendLine(string.Format("{0,7} {1,9} {2,10:F1} {3,10:F0} {4,9:F0} {5,9:F2} {6,8:F2} {7}",
                                n, r.reached ? "폴리곤 안" : "실패",
                                r.speedAtDecision, r.altitudeAtDecision,
                                r.reached ? 0f : r.touchDistanceToSite,
                                r.distanceInsideKm, r.maxG, r.grade));
                    }
                    maxDelays[i] = best;
                    sb.AppendLine(best < 0
                        ? "  >>> 지연 0 초에서도 도달 불가"
                        : $"  >>> 최대 허용 지연 = {best} 초");
                    sb.AppendLine();
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 완주 시험 — 승리 조건이 실제로 작동하는가
        // =====================================================================
        public static string VerifyFullRun(out bool success) => VerifyFullRun(out success, out _);

        /// <summary>황금값 검증이 접지 좌표·등급·비행시간을 읽을 수 있게 결과를 함께 돌려준다.</summary>
        public static string VerifyFullRun(out bool success, out ApproachResult result)
            => VerifyFullRun(HudsonScenario.Create(), out success, out result);

        public static string VerifyFullRun(ScenarioDefinition def, out bool success, out ApproachResult result)
        {
            result = default;
            const float flareAlt = 30f;
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 검증 2 : 허드슨강 완주 (승리 조건 작동 확인) ===");

            TerrainPolygon hudson = null;
            foreach (var s in def.LandingSites) if (s.kind == TerrainKind.Water) hudson = s;
            if (hudson == null) { success = false; sb.AppendLine("  허드슨강 후보지를 찾지 못했다."); return sb.ToString(); }

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                // 시작 자세는 기존 시나리오 값으로 고정하고, 목표 평가와 추종의 계획뱅크를 맞춘다.
                var r = FlyStraight(def, hudson, true, flareAlt, useScenarioPoseForTarget: true,
                    separateLandingBudget: true);
                success = r.touched && r.reached;
                result = r;

                sb.AppendLine($"플레어 개시 고도 : {flareAlt} m");
                sb.AppendLine("  선택 근거 : 검증 10-C 에서 측정한 P10 조건 달성 창은 8~62 m 였다.");
                sb.AppendLine("  30 m 는 그 창의 중앙 부근이면서, 개시 고도별 표에서 접수 강하율 3.77 m/s ·");
                sb.AppendLine("  속도 76.2 m/s 로 조합표 P10/R0 기준(2.76 m/s, 79.6 m/s)에 가장 가깝다.");
                sb.AppendLine("  20 m 가 강하율은 더 가깝지만 창 하한(8 m)에 붙어 여유가 적다.");
                sb.AppendLine();
                sb.AppendLine($"강 진입 좌표      : ({r.enterXZ.x:F0}, {r.enterXZ.y:F0})  진입 고도 {r.altitudeOverSite:F0} m, t = {r.enterTime:F1} s");
                sb.AppendLine($"접지 좌표         : ({r.touchXZ.x:F0}, {r.touchXZ.y:F0})");
                if (r.touched && r.touchKind != TerrainKind.Land)
                    sb.AppendLine($"접지 후 정산      : {(r.postLandingTimeLimited ? "시간 상한" : "완료")}");
                sb.AppendLine($"폴리곤 판정       : {(r.reached ? "폴리곤 안 (성공)" : "폴리곤 밖 (실패)")}");
                sb.AppendLine($"결과 화면 지명    : {r.touchSiteName} ({r.touchKind})");
                sb.AppendLine();
                sb.AppendLine($"강 위에서 소진    : 고도 {r.altitudeOverSite:F0} m,  시간 {r.timeInsideSite:F1} s,  이동 {r.distanceInsideKm:F2} km");
                sb.AppendLine($"접수 조건         : 피치 {r.impactPitch:F2} deg, 롤 {r.impactRoll:F2} deg, " +
                              $"강하율 {r.impactSink:F2} m/s, 속도 {r.impactSpeed:F1} m/s");
                sb.AppendLine($"최대 G            : {r.maxG:F2}");
                sb.AppendLine($"등급              : {r.grade}");
                sb.AppendLine($"총 비행시간       : {r.flightTime:F1} s");
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>시작 지점 바로 아래 지형 판정 확인 (육지 폴리곤 추가 검증).</summary>
        public static string VerifyStartTerrain(out TerrainKind kind)
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 검증 3 : 육지 폴리곤 추가 확인 ===");
            var tf = MakeTerrain(def, out var host);
            var below = new Vector3(def.startPositionXZ.x, 0f, def.startPositionXZ.y);
            kind = tf.Classify(below, out string name);
            sb.AppendLine($"시작 지점 ({def.startPositionXZ.x:F0}, {def.startPositionXZ.y:F0}) 바로 아래 : {name} ({kind})");
            sb.AppendLine($"  판정 : {(kind == TerrainKind.Land ? "Land — 올바름" : "Land 가 아님 — 육지 폴리곤이 덮지 못함")}");

            sb.AppendLine("  지형 폴리곤 목록 :");
            foreach (var p in def.polygons)
                sb.AppendLine($"    {p.displayName,-16} {p.kind,-8} 정점 {p.pointsXZ.Length,3}개  " +
                              $"후보지 {(p.isLandingSite ? "예" : "아니오")}  권장방위 {p.preferredHeadingDeg:F0} deg");
            Object.DestroyImmediate(host);
            return sb.ToString();
        }

        // =====================================================================
        // 도달원 : 기하 고도 기준 vs 에너지 고도 기준
        // =====================================================================
        public static string VerifyGlideRingEnergy()
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 도달원 검증 : 판단 지연 0~10 초 구간의 반지름 변화 ===");
            sb.AppendLine("조종 입력 없음, 트림만 유지. 시작 113 m/s 는 최적 활공속도보다 빠르므로");
            sb.AppendLine("남는 속도가 고도로 바뀌며 푸고이드 상승 국면에 들어간다.");
            sb.AppendLine();
            sb.AppendLine(string.Format("{0,5} {1,9} {2,9} {3,10} {4,12} {5,12} {6,12}",
                "t[s]", "고도[m]", "속도[m/s]", "에너지고도", "기하기준[km]", "에너지기준[km]", "현재활공비원"));
            sb.AppendLine(new string('-', 76));

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var ac = DitchSimHarness.Create(def.StartPositionWorld, def.StartRotation, def.StartVelocityWorld,
                                                def.AircraftOrDefault);
                ac.EnsureGlidePolar();
                ac.elevatorTrimDeg = ac.BestGlideTrimDeg;
                Physics.SyncTransforms();
                ac.ResetRun();

                var r = new RunResult();
                float nextLog = 0f;
                while (ac.SimTime <= 10.01f)
                {
                    if (ac.SimTime >= nextLog)
                    {
                        nextLog += 1f;
                        float vBest = ac.BestGlideSpeed();
                        float v = ac.Airspeed;
                        float he = ac.Altitude + (v * v - vBest * vBest) / (2f * 9.81f);
                        sb.AppendLine(string.Format("{0,5:F0} {1,9:F0} {2,9:F1} {3,10:F0} {4,12:F2} {5,12:F2} {6,12:F2}",
                            ac.SimTime, ac.Altitude, v, he,
                            ac.BestGlideLD * ac.Altitude / 1000f,
                            GlideRing.BestGlideReachEnergy(ac) / 1000f,
                            ac.AverageGlideRatio3s * ac.Altitude / 1000f));
                    }
                    ac.pitchInput = ac.rollInput = ac.yawInput = 0f;
                    DitchSimHarness.Step(ac, r);
                }
                DitchSimHarness.Destroy(ac);
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // 뱅크각 스윕
        // =====================================================================
        public static string VerifyBankSweep(out float bestBankForLga)
        {
            var def = HudsonScenario.Create();
            float[] banks = { 20f, 25f, 30f, 35f, 40f, 45f, 50f };
            var sb = new StringBuilder();
            sb.AppendLine("=== 뱅크각 스윕 : 자동조종 최대 뱅크각이 회항 가능 여부를 좌우하는가 ===");
            sb.AppendLine("기존 25 deg 는 코드에 근거 주석이 없는 임의값이었다.");
            sb.AppendLine("이론 : 선회율 = g*tan(phi)/V,  선회반경 = V^2/(g*tan(phi))");
            sb.AppendLine();

            bestBankForLga = 25f;
            var sites = new System.Collections.Generic.List<TerrainPolygon>(def.LandingSites);

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);

                foreach (var site in sites)
                {
                    sb.AppendLine($"--- {site.displayName} ---");
                    sb.AppendLine(string.Format("{0,7} {1,11} {2,11} {3,11} {4,11} {5,10} {6,-14} {7}",
                        "뱅크[deg]", "중심선포착", "포착고도", "포착여유", "FAF통과", "FAF고도", "FAF여유[m]", "정렬오차", "판정"));
                    sb.AppendLine(new string('-', 100));

                    float bestShort = float.PositiveInfinity, bestBank = banks[0];
                    foreach (float b in banks)
                    {
                        var r = FlyStraight(def, site, true, 30f, true, 0f, b);
                        float rate = 9.81f * Mathf.Tan(b * Mathf.Deg2Rad) / 100f * Mathf.Rad2Deg;
                        float shortfall = r.reached ? 0f : r.touchDistanceToSite;
                        // 최적 뱅크각은 이제 FAF 고도 여유가 최대인 것으로 고른다.
                        if (!float.IsNaN(r.fafMarginM) && -r.fafMarginM < bestShort) { bestShort = -r.fafMarginM; bestBank = b; }

                        string fafVerdict = !r.hasFaf ? "기하없음"
                            : float.IsNaN(r.fafMarginM) ? "FAF 미도달"
                            : r.fafMarginM < 0f ? "도달 불가"
                            : r.fafMarginM <= r.landLongBudgetM ? "도달 가능"
                            : "도달 가능(고에너지)";
                        sb.AppendLine(string.Format("{0,7:F0} {1,10} {2,9} {3,9} {4,8} {5,9} {6,11} {7,8:F0} {8}",
                            b,
                            r.centerlineCaptured ? $"{r.centerlineCaptureAlongM:F0} m" : "미포착",
                            r.centerlineCaptured ? $"{r.centerlineCaptureAltM:F0}" : "-",
                            r.centerlineCaptured ? $"{r.captureMarginM:F0}" : "-",
                            (site.kind != TerrainKind.Runway || r.fafStationPassed) ? "예" : "아니오",
                            (site.kind != TerrainKind.Runway || r.fafStationPassed) ? $"{r.fafActualAltM:F0}" : "-",
                            float.IsNaN(r.fafMarginM) ? "미도달" : $"{r.fafMarginM:F0}",
                            r.fafHeadingErrorDeg, fafVerdict));
                    }
                    var g0 = FlyStraight(def, site, true, 30f, true, 0f, bestBank);
                    sb.AppendLine(float.IsInfinity(bestShort)
                        ? "  >>> 전 뱅크각에서 FAF 미도달"
                        : $"  >>> FAF 고도 여유 최대 뱅크각 = {bestBank:F0} deg (여유 {-bestShort:F0} m)");
                    sb.AppendLine($"      시작 기준 중심선 좌표 : along {g0.startAlongM:F0} m, cross {g0.startCrossM:F0} m,  " +
                                  $"요격각 {def.finalApproachInterceptAngleDeg:F0} deg 에 필요한 along = {g0.interceptNeedM:F0} m,  " +
                                  $"필요 합계 {def.FafDistanceFor(site) + g0.interceptNeedM:F0} m -> " +
                                  $"{(g0.interceptFeasible ? "요격 기하 성립" : $"기하 불성립 (부족 {def.FafDistanceFor(site) + g0.interceptNeedM - g0.startAlongM:F0} m)")}");
                    sb.AppendLine($"      FAF ({g0.fafXZ.x:F0},{g0.fafXZ.y:F0})  진입단 ({g0.thresholdXZ.x:F0},{g0.thresholdXZ.y:F0})  " +
                                  $"착륙방위 {g0.landingHeadingDeg:F0} deg  유효길이 {g0.siteEffectiveLengthM:F0} m  " +
                                  $"land-long 예산 {g0.landLongBudgetM:F0} m");
                    sb.AppendLine();
                    if (site.kind == TerrainKind.Runway && site.displayName.StartsWith("라과디아"))
                        bestBankForLga = bestBank;
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>
        /// 후보지별 최적 뱅크각으로 최대 허용 지연을 재측정한다.
        /// 판정 기준 두 가지를 함께 낸다:
        ///   (A) FAF 고도 여유 >= 0   — 도달 가능성 (이번에 도입한 기준)
        ///   (B) 폴리곤 안 접지        — 자동조종이 실제로 착륙까지 해냈는가 (도구 성능에 좌우됨)
        /// </summary>
        public static string VerifyDecisionDelayAtBank(float[] banksPerSite, out int[] maxDelaysFaf)
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 판단 지연 허용치 재측정 (후보지별 최적 뱅크각, FAF 기준) ===");
            var sites = new System.Collections.Generic.List<TerrainPolygon>(def.LandingSites);
            maxDelaysFaf = new int[sites.Count];

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                for (int i = 0; i < sites.Count; i++)
                {
                    float bank = i < banksPerSite.Length ? banksPerSite[i] : 25f;
                    sb.AppendLine($"--- {sites[i].displayName}  (뱅크 {bank:F0} deg) ---");
                    sb.AppendLine(string.Format("{0,7} {1,11} {2,11} {3,10} {4,11} {5}",
                        "지연[s]", "FAF고도", "FAF여유[m]", "정렬오차", "폴리곤접지", "FAF 판정"));
                    sb.AppendLine(new string('-', 66));

                    int bestFaf = -1, bestPoly = -1, fail = 0;
                    for (int n = 0; n <= 45 && fail < 3; n++)
                    {
                        var r = FlyStraight(def, sites[i], true, 30f, false, n, bank);
                        bool okFaf = r.hasFaf && r.fafMarginM >= 0f;
                        if (okFaf) { bestFaf = n; fail = 0; } else fail++;
                        if (r.reached) bestPoly = n;

                        if (okFaf || n % 5 == 0 || fail == 1)
                            sb.AppendLine(string.Format("{0,7} {1,11:F0} {2,11:F0} {3,10:F0} {4,11} {5}",
                                n, r.fafActualAltM, r.fafMarginM, r.fafHeadingErrorDeg,
                                r.reached ? "성공" : "실패",
                                okFaf ? "도달 가능" : "도달 불가"));
                    }
                    maxDelaysFaf[i] = bestFaf;
                    sb.AppendLine($"  >>> FAF 기준 최대 허용 지연 = {(bestFaf < 0 ? "0초에서도 불가" : bestFaf + " 초")}" +
                                  $",  폴리곤 접지 기준 = {(bestPoly < 0 ? "0초에서도 불가" : bestPoly + " 초")}");
                    sb.AppendLine();
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        // =====================================================================
        // D 민감도 — 결과의 부호가 D 선택에 얼마나 좌우되는가
        // =====================================================================
        public static string VerifyFafSensitivity(float[] banksPerSite)
        {
            float[] Ds = { 3000f, 3500f, 4000f, 4630f, 5000f, 5330f, 5500f, 6000f };
            // 요격각 60 deg : 30 deg 는 두 활주로 모두 기하 불성립이라 D 민감도를 잴 수 없다.
            // 60 deg 는 테터보로의 최소 요격각 49.7 deg 를 넘어 유효 측정이 나온다.
            const float SweepInterceptDeg = 60f;
            var sb = new StringBuilder();
            sb.AppendLine("=== FAF 거리 D 민감도 ===");
            sb.AppendLine("D = 4630 m 의 '자기일관성' 논증은 순환논증이므로 철회했다.");
            sb.AppendLine("atan(304/4630) = atan(1/15.23) 은 D 를 그 비율로 정의했으니 성립하는 항등식이지 증명이 아니다 (15.23 은 [10-a] 이전 극선의 L/D).");
            sb.AppendLine("D 는 근거 있는 선택값일 뿐이므로 결과 부호의 민감도를 여기서 측정한다.");
            sb.AppendLine("요격각 60 deg 사용 (30 deg 는 두 활주로 모두 기하 불성립이라 측정 불가). NaN = FAF 미도달.");
            sb.AppendLine();

            var baseDef = HudsonScenario.Create();
            var siteNames = new System.Collections.Generic.List<string>();
            foreach (var sN in baseDef.LandingSites) siteNames.Add(sN.displayName);

            sb.AppendLine(string.Format("{0,8} {1,10} {2,-46}", "D[m]", "필요고도", "FAF 고도 여유 [m]"));
            sb.AppendLine(string.Format("{0,8} {1,10} {2,16} {3,16} {4,16}",
                "", "", siteNames.Count > 0 ? siteNames[0] : "-",
                siteNames.Count > 1 ? siteNames[1] : "-",
                siteNames.Count > 2 ? siteNames[2] : "-"));
            sb.AppendLine(new string('-', 72));

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                // '필요고도' 열은 D / (현재 극선의 L/D). 예전에는 15.23 이 하드코딩돼 있었다.
                // (Probe 는 섭동을 0.05 로 켰다가 0 으로 되돌리므로, 본 측정의 섭동 설정보다 먼저 부른다.)
                DubinsVerification.Probe(baseDef, out float bestLdForTable, out _);
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                float prevLga = float.NaN, prevD = float.NaN, signFlipD = float.NaN;

                foreach (float D in Ds)
                {
                    var def = HudsonScenario.Create();
                    def.finalApproachFixDistanceM = D;
                    def.finalApproachInterceptAngleDeg = SweepInterceptDeg;
                    var sites = new System.Collections.Generic.List<TerrainPolygon>(def.LandingSites);
                    var margins = new float[sites.Count];
                    for (int i = 0; i < sites.Count; i++)
                    {
                        float bank = i < banksPerSite.Length ? banksPerSite[i] : 25f;
                        var r = FlyStraight(def, sites[i], true, 30f, false, 0f, bank);
                        margins[i] = r.fafMarginM;
                    }
                    sb.AppendLine(string.Format("{0,8:F0} {1,10:F0} {2,16:F0} {3,16:F0} {4,16:F0}",
                        D, D / bestLdForTable,
                        margins.Length > 0 ? margins[0] : 0f,
                        margins.Length > 1 ? margins[1] : 0f,
                        margins.Length > 2 ? margins[2] : 0f));

                    // 라과디아(인덱스 1) 부호 전환 지점
                    if (margins.Length > 1)
                    {
                        if (!float.IsNaN(prevLga) && prevLga >= 0f && margins[1] < 0f)
                            signFlipD = Mathf.Lerp(prevD, D, prevLga / (prevLga - margins[1]));
                        prevLga = margins[1]; prevD = D;
                    }
                }
                sb.AppendLine();
                sb.AppendLine(float.IsNaN(signFlipD)
                    ? "  라과디아 여유의 부호 전환이 3000~6000 m 구간에 없음"
                    : $"  >>> 라과디아 여유 부호 전환 D = 약 {signFlipD:F0} m (선형 보간)");
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        /// <summary>요격각 스윕 — 30 deg 선택이 지금 구속 조건인지 확인한다.</summary>
        public static string VerifyInterceptAngleSweep(float[] banksPerSite)
        {
            float[] angles = { 30f, 40f, 50f, 60f, 70f, 80f };
            var sb = new StringBuilder();
            sb.AppendLine("=== 요격각 스윕 ===");
            sb.AppendLine("기하 조건 : along >= D + |cross| / tan(theta)");
            sb.AppendLine("  -> tan(theta) >= |cross| / (along - D).  along - D <= 0 이면 어떤 각으로도 불가능하다.");
            sb.AppendLine();

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var probe = HudsonScenario.Create();
                var sites0 = new System.Collections.Generic.List<TerrainPolygon>(probe.LandingSites);

                for (int i = 0; i < sites0.Count; i++)
                {
                    if (sites0[i].kind != TerrainKind.Runway) continue;
                    float bank = i < banksPerSite.Length ? banksPerSite[i] : 25f;
                    sb.AppendLine($"--- {sites0[i].displayName}  (뱅크 {bank:F0} deg) ---");
                    sb.AppendLine(string.Format("{0,9} {1,10} {2,10} {3,11} {4,10} {5,10} {6}",
                        "요격각", "필요along", "기하", "중심선포착", "FAF통과", "FAF여유", "판정"));
                    sb.AppendLine(new string('-', 76));

                    foreach (float th in angles)
                    {
                        var def = HudsonScenario.Create();
                        def.finalApproachInterceptAngleDeg = th;
                        var sites = new System.Collections.Generic.List<TerrainPolygon>(def.LandingSites);
                        var r = FlyStraight(def, sites[i], true, 30f, false, 0f, bank);
                        sb.AppendLine(string.Format("{0,9:F0} {1,10:F0} {2,10} {3,11} {4,10} {5,10} {6}",
                            th, r.interceptNeedM,
                            r.interceptFeasible ? "성립" : "불성립",
                            r.centerlineCaptured ? $"{r.centerlineCaptureAlongM:F0} m" : "미포착",
                            r.fafStationPassed ? "예" : "아니오",
                            float.IsNaN(r.fafMarginM) ? "미도달" : $"{r.fafMarginM:F0} m",
                            float.IsNaN(r.fafMarginM) ? "FAF 미도달"
                              : r.fafMarginM < 0f ? "도달 불가" : "도달 가능"));
                    }

                    var g = FlyStraight(HudsonScenario.Create(), sites0[i], true, 30f, false, 0f, bank);
                    float denom = g.startAlongM - HudsonScenario.Create().FafDistanceFor(sites0[i]);
                    sb.AppendLine(denom <= 0f
                        ? $"  >>> along - D = {denom:F0} m <= 0 : 직선 요격이 어떤 각으로도 불가능. " +
                          "기체가 이미 FAF 보다 진입단에 가까워, 활주로 뒤로 나갔다 되돌아오는 패턴이 필요하다."
                        : $"  >>> 최소 요격각 = atan({Mathf.Abs(g.startCrossM):F0} / {denom:F0}) = " +
                          $"{Mathf.Atan2(Mathf.Abs(g.startCrossM), denom) * Mathf.Rad2Deg:F1} deg");
                    sb.AppendLine();
                }
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }

        public static string VerifyTurnBack()
        {
            var def = HudsonScenario.Create();
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 검증 4 : 시작 즉시 180도 선회해 라과디아로 ===");

            TerrainPolygon lga = null;
            foreach (var s in def.LandingSites)
                if (lga == null && s.kind == TerrainKind.Runway && ScenarioDefinition.GroupOf(s) == "라과디아") lga = s;
            if (lga == null) { sb.AppendLine("  라과디아 후보지를 찾지 못했다."); return sb.ToString(); }

            using (DitchSimHarness.ScriptedPhysicsScope.Begin())
            {
                DitchSimHarness.SetPerturbation(1337, 0.05f, 0f);
                var r = FlyStraight(def, lga, true, 30f, measureTurn: true);

                Vector3 start = def.StartPositionWorld;
                Vector2 tgt = lga.ClosestPoint(new Vector2(start.x, start.z));
                float wantHeading = GlideAutopilot.HeadingToward(start, new Vector3(tgt.x, 0f, tgt.y));
                float turnAngle = Mathf.Abs(Mathf.DeltaAngle(def.startHeadingDeg, wantHeading));

                sb.AppendLine($"  시작 방위 {def.startHeadingDeg:F0} deg -> 목표 방위 {wantHeading:F0} deg  (선회각 {turnAngle:F0} deg)");
                sb.AppendLine($"  선회 완료 시각 : {r.turnCompleteTime:F1} s");
                sb.AppendLine($"  선회로 잃은 고도 : {r.altitudeLostInTurn:F0} m  (시작 {def.startAltitudeM:F0} m -> {def.startAltitudeM - r.altitudeLostInTurn:F0} m)");
                sb.AppendLine($"  상공 통과 : {(r.overflewSite ? $"통과 (고도 {r.altitudeOverSite:F0} m)" : "미도달")}");
                sb.AppendLine($"  접지 판정 : {(r.reached ? "폴리곤 안" : "폴리곤 밖")}, 실제 접지 지형 : {r.touchSiteName} ({r.touchKind})");
                if (!r.reached) sb.AppendLine($"  접지 지점에서 라과디아까지 {r.touchDistanceToSite:F0} m");
                sb.AppendLine($"  비행시간 {r.flightTime:F1} s, 이동 {r.travelledKm:F2} km, 최대G {r.maxG:F2}, 등급 {r.grade}");
                DitchSimHarness.SetPerturbation(1337, 0f, 0f);
            }
            return sb.ToString();
        }
    }
}
