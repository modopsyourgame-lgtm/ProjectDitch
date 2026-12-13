using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 검증용 자동조종. 목표 지점을 향해 최적 활공 자세로 직진한다.
    ///
    /// 피치 : DitchingAircraft 의 자세 유지 법칙(PD)으로 최적 활공 피치를 유지.
    /// 롤   : 방위 오차 -> 뱅크각 지령 -> 에일러론 PD.
    /// 조종면 편향 속도 한계는 그대로 적용되므로, 사람이 낼 수 없는 입력은 여기서도 낼 수 없다.
    /// </summary>
    public class GlideAutopilot
    {
        /// <summary>
        /// 최대 뱅크각 [deg].
        /// 주의 : 25 는 근거 없이 잡은 임의값이었다. 선회율 g*tan(phi)/V 와
        /// 선회 반경 V^2/(g*tan(phi)) 가 모두 이 값에 강하게 의존하므로
        /// 회항 가능 여부를 좌우한다. 스윕으로 측정한 값을 쓸 것.
        /// </summary>
        public float maxBankDeg = 25f;
        public float headingToBankGain = 1.2f;   // deg 뱅크 / deg 방위오차
        public float rollKp = 0.10f;
        public float rollKd = 0.020f;

        /// <summary>[14-b] SteerAlongDubins 의 선회 반경 기준 속도 [m/s]. 0 이면(기본값) 그때그때의
        /// 실측 대기속도(ac.Airspeed)를 쓴다 — 설정하면 그 값을 고정으로 쓴다.
        /// 도달성 판정(Probe 의 bestSpeed)과 같은 값을 넣어야 판정이 가정한 기하와 실제로 맞는다 —
        /// 실측 속도를 쓰면 선회 중 속도가 흔들릴 때마다(가속·감속) 반경이 같이 흔들려 매 재계산마다
        /// 경로 형식이 바뀌어 버렸다(라과디아 회항에서 실측, 4~7 km 이탈).</summary>
        public float radiusReferenceSpeedMps = 0f;

        /// <summary>[14-d] 경로를 설계(반경 산정)할 때 쓰는 뱅크는 maxBankDeg 의 이 비율까지만 쓴다 —
        /// 나머지는 되먹임 보정용 여유로 남겨둔다. 최초 설계(1.0, 여유 없음)로 돌려보니 허드슨(형식도
        /// 안 바뀌고 재계산도 2번뿐인데) 실비행경로가 Dubins 해의 2.47배였다 — 원인은 선회 구간에서
        /// 순뱅크가 이미 maxBankDeg 를 꽉 채워, 편차가 생겨도(예: 의도보다 넓게 돎) 더 조일 방향으로
        /// 뱅크를 더 줄 여지가 전혀 없었다(허드슨 t=19.1s, e=-307 m 로 재확정할 때까지 못 조였다).
        /// 0.75 는 당시 되먹임 여유를 둔 실험값이다. 최적값으로 검증된 값은 아니다.</summary>
        public float planningBankFraction = DefaultPlanningBankFraction;

        public const float DefaultPlanningBankFraction = 0.75f;

        public static float PlanningBankDeg(float maxBankDeg, float fraction = DefaultPlanningBankFraction)
            => maxBankDeg * Mathf.Clamp01(fraction);

        readonly DitchingAircraft ac;
        float pitchCmdDeg;

        public GlideAutopilot(DitchingAircraft aircraft)
        {
            ac = aircraft;
            ac.EnsureGlidePolar();
            // 최적 활공 자세 : theta = alpha_opt + gamma_opt
            float gamma = -Mathf.Atan2(1f, Mathf.Max(0.01f, ac.BestGlideLD)) * Mathf.Rad2Deg;
            pitchCmdDeg = ac.BestGlideAlphaDeg + gamma;
        }

        public float PitchCommandDeg => pitchCmdDeg;

        /// <summary>바디 롤 각속도 [deg/s]. + 가 우 롤이 되도록 부호를 맞춘다.</summary>
        float RollRateDeg => -ac.transform.InverseTransformDirection(ac.Rb.angularVelocity).z * Mathf.Rad2Deg;

        public float CurrentHeadingDeg
        {
            get
            {
                Vector3 f = ac.transform.forward;
                return Mathf.Atan2(f.x, f.z) * Mathf.Rad2Deg;
            }
        }

        public static float HeadingToward(Vector3 from, Vector3 to)
        {
            Vector3 d = to - from; d.y = 0f;
            return Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
        }

        internal float GroundTrackDeg => TrackOrHeading(ac.Rb.linearVelocity);
        internal float AirTrackDeg => ac.HasAmbientWind ? TrackOrHeading(ac.AirVelocityWorld) : CurrentHeadingDeg;
        float TrackOrHeading(Vector3 velocity)
        {
            Vector2 horizontal = WindKinematics.Horizontal(velocity);
            return horizontal.sqrMagnitude > 1f ? WindKinematics.Heading(horizontal) : CurrentHeadingDeg;
        }

        /// <summary>목표 방위를 향해 조종 입력을 갱신한다.</summary>
        public void SteerToHeading(float targetHeadingDeg)
        {
            float err = Mathf.DeltaAngle(CurrentHeadingDeg, targetHeadingDeg);
            float bankCmd = Mathf.Clamp(err * headingToBankGain, -maxBankDeg, maxBankDeg);
            ApplyBankCommand(bankCmd);
        }

        /// <summary>뱅크각 지령을 그대로 자세유지 PD 에 넣는다(방위 오차를 거치지 않는다).
        /// DeltaAngle 로 방위 오차를 재는 방식은 180 도를 넘는 선회를 표현할 수 없다 —
        /// 항상 '더 가까운 쪽'을 골라 의도한 선회 방향과 반대로 돌 수 있다. 큰 선회를 직접
        /// 지령해야 할 때(SteerAlongDubins) 이 경로로 그 결함을 피한다.</summary>
        void ApplyBankCommand(float bankCmdDeg)
        {
            BankCommandDeg = bankCmdDeg;
            float bankErr = bankCmdDeg - ac.RollDeg();
            ac.rollInput = Mathf.Clamp(rollKp * bankErr - rollKd * RollRateDeg, -1f, 1f);
            ac.pitchInput = ac.AttitudeHoldPitchInput(pitchCmdDeg);
            ac.yawInput = 0f;
        }

        public void SteerToPoint(Vector3 target)
            => SteerToGroundTrack(HeadingToward(ac.Rb.worldCenterOfMass, target));

        internal void SteerToGroundTrack(float trackDeg)
        {
            float heading = ac.HasAmbientWind
                ? WindKinematics.CrabHeading(trackDeg, WindKinematics.Horizontal(ac.AirVelocityWorld).magnitude,
                    WindKinematics.Horizontal(ac.AmbientWindWorld))
                : trackDeg;
            SteerToHeading(heading);
        }

        // =====================================================================
        // [14-d] Dubins 경로 확정 후 추종("commit-and-track") — 판정이 쓰는 것과 구조적으로
        // 같은 경로를 실제로 난다.
        //
        // 이전 설계([14-b], 2s 마다 다시 풀어 첫 세그먼트 방향만 읽음)의 결함 : [14-c] 진단(T51)으로
        // 실측하니 "형식이 근접 동률에서만 뒤집힌다"는 가설은 틀렸다 — 성공한 허드슨도 실패한
        // 라과디아와 똑같이 9번 뒤집혔다. 대신 실비행경로가 Dubins 해경로의 1.9~2.4배였다 —
        // 매번 새로 풀어 "지금 어느 쪽으로 돌 것인가"만 읽는 방식은 애초에 경로를 추종하고
        // 있지 않았다. 허드슨의 "성공"도 여유(+396 m)가 이 방황을 버틴 것뿐이었다. 돌면 상태가
        // 바뀌고, 바뀐 상태에서는 반대 형식이 다시 최단이 되는 뱅뱅 제어 한계순환이었다(형식이
        // 바뀌든 안 바뀌든 일어난다 — 라과디아 t=34.1s 뒤집힘은 2위와 7085 m 차이로 근접 동률도
        // 아니었다).
        //
        // 방법 : Dubins 를 한 번 풀어 형식과 각 호의 매개변수(중심·반경·시작각·끝각)·직선 구간의
        // 양 끝점을 전부 고정한다(DubinsPath.BuildSegments) — 그 뒤로는 이 고정 경로만 추종
        // 대상이다. 매 물리 스텝 현재 위치를 그 경로 위에 투영해 횡방향 편차 e 와 진행방향
        // 오차 ψ 를 구하고, 뱅크 지령 = (그 지점 경로 곡률이 요구하는 순뱅크) + (e·ψ 되먹임 보정)
        // 으로 조종한다. 경로는 e 가 임계를 넘을 때만 다시 푼다 — 더는 주기적으로 재계산하지 않는다.
        // "첫 세그먼트 거의 끝" 같은 조기 전환 판정도 없앴다 — 진행도(along, 세그먼트 끝 도달)로
        // 다음 세그먼트로 넘어가고, 마지막 세그먼트를 다 지나면 최종 접근으로 인계한다.
        //
        // 되먹임 게인 유도 : 소각 근사로
        //   e_dot = V ψ,   ψ_dot = (g/V)(Kx e + Kpsi ψ_ctrl)   [ψ_ctrl = 경로기수 - 현재기수]
        // 를 결합하면 e_ddot + (g Kpsi/V) e_dot + (g Kx) e = 0. 표준 2차계 e_ddot + 2ζωn e_dot
        // + ωn² e = 0 과 맞추면 Kx = ωn²/g [rad/m], Kpsi = 2ζωn V/g [무차원] 이다(도출 과정은
        // 이 파일과 같은 서명 방식 — 안쪽 자세유지 루프의 Kp/Kd 를 T9 1차 지연 근사에서 유도한
        // 것과 같은 절차, DITCHING_REPORT.md 참고). 임계감쇠(ζ=1) · 정착시간 12 s(ωn=4/12≈0.33
        // rad/s)를 설계값으로 잡았다 — 안쪽 롤 자세유지 루프(rollKp/rollKd, 시상수 ~0.2 s 급)보다
        // 한 자릿수 이상 느려 두 루프가 서로 안 싸운다. 이 12 s 는 임의의 설계 선택이라는 것을
        // 밝힌다 — 검증(T50 의 실비행/Dubins 해 경로길이비)으로 확인하고, 목표(≤1.15)에 못
        // 미치면 측정으로 재조정한 값을 근거와 함께 보고한다.
        //
        // 재계산 임계값 : 현재 세그먼트 반경의 20%(직선 구간·퇴화 시엔 바닥값 100 m 를 쓴다).
        // 이 분율 이상 벗어나면 국소 선형화(소각 근사)가 더는 그 세그먼트를 잘 대표하지 못한다고
        // 보고 다시 푼다. 정상 추종 중에는(경로가 시작점에서 바로 풀려 e=ψ=0 으로 출발하고,
        // 바람이 없는 시뮬레이션이라) 이 임계를 넘을 일이 거의 없어야 한다 — 넘는다면 그 자체가
        // 버그(예: 구현 결함으로 경로를 놓침)의 신호다.
        // =====================================================================
        public const float GuidanceDampingRatio = 1f;
        public const float GuidanceSettlingTimeSec = 12f;
        public const float CrossTrackReplanFractionOfRadius = 0.2f;
        public const float CrossTrackReplanFloorM = 100f;

        DubinsPath.DubinsSegment[] committedPath;
        WindDubinsTrack committedGroundTrack;
        int committedSegIdx;
        bool pathCommitted;
        bool committedPathComplete;
        DubinsType committedType = DubinsType.None;
        float committedFallbackHeadingDeg;
        bool committedIsFallback;

        // 측정에서 재계획 전후를 구별한다. 조종 입력이나 전환 조건에는 쓰지 않는다.
        internal int PlanRevision { get; private set; }
        internal bool PlanComplete => committedPathComplete;
        internal float BankCommandDeg { get; private set; }
        internal bool TrackingCommittedPlan { get; private set; }

        internal bool TryMeasurePlan(Vector2 position, out float progressM, out float lengthM, out bool atEnd)
        {
            progressM = lengthM = 0f;
            atEnd = false;
            if (!pathCommitted || committedIsFallback) return false;

            var segment = committedPath[committedSegIdx];
            ProjectSegment(committedSegIdx, position, out float along, out _, out _, out _);
            if (committedGroundTrack != null)
            {
                progressM = committedGroundTrack.Progress(committedSegIdx, along);
                lengthM = committedGroundTrack.Length;
                atEnd = committedSegIdx == committedPath.Length - 1 && along >= segment.length;
                return true;
            }
            // 호를 시작하기 전의 각도가 360° 가까운 진행도로 접히는 경우에는 가까운 끝점을 쓴다.
            if (segment.kind != 'S' && along > segment.length)
                along = (position - segment.start).sqrMagnitude < (position - segment.end).sqrMagnitude
                    ? 0f : segment.length;

            progressM = Mathf.Clamp(along, 0f, segment.length);
            for (int i = 0; i < committedPath.Length; i++)
            {
                lengthM += committedPath[i].length;
                if (i < committedSegIdx) progressM += committedPath[i].length;
            }
            float heading = ToCompass(segment.headingEndRad) * Mathf.Deg2Rad;
            var direction = new Vector2(Mathf.Sin(heading), Mathf.Cos(heading));
            atEnd = committedSegIdx == committedPath.Length - 1 && along >= segment.length
                    && Vector2.Dot(position - segment.end, direction) >= 0f;
            return true;
        }

        /// <summary>[14-c/14-d 진단] 비어 있지 않으면 매 재계산(최초 확정 + 임계 초과 재확정) 시점마다
        /// 한 줄씩 기록한다 — 형식·길이·상위 두 후보 길이차·재계산 사유·위치·기수.</summary>
        public System.Action<string> diagnosticLog;

        static float ToCompass(float mathRad) => 90f - mathRad * Mathf.Rad2Deg;

        /// <summary>확정 경로의 한 세그먼트 위에 점 p 를 투영한다.</summary>
        static void Project(DubinsPath.DubinsSegment seg, Vector2 p,
                            out float alongM, out float crossTrackM, out float pathHeadingDeg, out float curvaturePerM)
        {
            if (seg.kind == 'S')
            {
                float hdg = ToCompass(seg.headingStartRad);
                Vector2 dir = new Vector2(Mathf.Sin(hdg * Mathf.Deg2Rad), Mathf.Cos(hdg * Mathf.Deg2Rad));
                Vector2 left = new Vector2(-dir.y, dir.x);
                Vector2 rel = p - seg.start;
                alongM = Vector2.Dot(rel, dir);
                crossTrackM = Vector2.Dot(rel, left);
                pathHeadingDeg = hdg;
                curvaturePerM = 0f;
            }
            else
            {
                Vector2 rel = p - seg.center;
                float dist = rel.magnitude;
                float rho = Mathf.Atan2(rel.x, rel.y) * Mathf.Rad2Deg;   // 나침반형 각도(중심->점)
                float heading0 = ToCompass(seg.headingStartRad);
                if (seg.kind == 'R')
                {
                    pathHeadingDeg = rho + 90f;
                    float rho0 = heading0 - 90f;
                    float fwdDeg = Mathf.Repeat(rho - rho0, 360f);   // R 선회는 rho 가 진행방향으로 증가
                    alongM = seg.radius * fwdDeg * Mathf.Deg2Rad;
                    crossTrackM = dist - seg.radius;
                    curvaturePerM = 1f / Mathf.Max(1f, seg.radius);
                }
                else // 'L'
                {
                    pathHeadingDeg = rho - 90f;
                    float rho0 = heading0 + 90f;
                    float fwdDeg = Mathf.Repeat(rho0 - rho, 360f);   // L 선회는 rho 가 진행방향으로 감소
                    alongM = seg.radius * fwdDeg * Mathf.Deg2Rad;
                    crossTrackM = seg.radius - dist;
                    curvaturePerM = -1f / Mathf.Max(1f, seg.radius);
                }
            }
        }

        void ProjectSegment(int index, Vector2 position, out float along, out float cross,
            out float heading, out float curvature)
        {
            if (committedGroundTrack != null)
                committedGroundTrack.Project(index, position, out along, out cross, out heading, out curvature);
            else
                Project(committedPath[index], position, out along, out cross, out heading, out curvature);
        }

        void CommitPath(Vector2 fromXZ, float fromHeadingDeg, Vector2 goalXZ, float goalHeadingDeg,
                        float radius, float airspeed, string reason)
        {
            Vector2 wind = WindKinematics.Horizontal(ac.AmbientWindWorld);
            bool windy = WindKinematics.Present(wind);
            var path = windy
                ? DubinsPath.SolveDrifting(fromXZ, fromHeadingDeg, goalXZ, goalHeadingDeg, radius, airspeed, wind)
                : DubinsPath.SolveCompass(fromXZ, fromHeadingDeg, goalXZ, goalHeadingDeg, radius);
            bool typeChanged = path.valid && committedType != DubinsType.None && committedType != path.type;
            committedGroundTrack = null;

            if (diagnosticLog != null && !windy)
            {
                float bestLen = float.PositiveInfinity, secondLen = float.PositiveInfinity;
                var all = DubinsPath.AllCandidates(fromXZ, DubinsPath.FromCompass(fromHeadingDeg),
                    goalXZ, DubinsPath.FromCompass(goalHeadingDeg), radius);
                foreach (var c in all)
                {
                    if (!c.valid) continue;
                    float len = c.TotalLength;
                    if (len < bestLen) { secondLen = bestLen; bestLen = len; }
                    else if (len < secondLen) secondLen = len;
                }
                diagnosticLog($"t={ac.SimTime:F1}s [{reason}] type={(path.valid ? path.type.ToString() : "무효")} " +
                    $"len={(path.valid ? path.TotalLength : float.NaN):F0}m 2위와차이={(secondLen - bestLen):F0}m " +
                    $"위치=({fromXZ.x:F0},{fromXZ.y:F0}) 기수={fromHeadingDeg:F1} " +
                    $"{(typeChanged ? "<<< 형식 바뀜" : "")}");
            }

            if (path.valid)
            {
                committedPath = DubinsPath.BuildSegments(path, fromXZ, DubinsPath.FromCompass(fromHeadingDeg));
                if (windy) committedGroundTrack = new WindDubinsTrack(committedPath, airspeed, wind);
                committedSegIdx = 0;
                committedType = path.type;
                committedIsFallback = committedPath.Length == 0;   // 전 구간 길이 0(시작=목표) 인 퇴화
            }
            else
            {
                committedIsFallback = true;   // 반경 0/무한대 등 — 점 조준으로 후퇴
            }
            if (committedIsFallback)
                committedFallbackHeadingDeg = HeadingToward(new Vector3(fromXZ.x, 0f, fromXZ.y), new Vector3(goalXZ.x, 0f, goalXZ.y));
            pathCommitted = true;
            PlanRevision++;
        }

        /// <summary>목표(goalXZ, goalHeadingDeg)까지 Dubins 경로를 한 번 확정하고, 그 고정 경로를
        /// 횡방향 편차·진행방향 오차로 추종한다. 편차가 임계를 넘을 때만 다시 확정한다.</summary>
        public void SteerAlongDubins(Vector2 goalXZ, float goalHeadingDeg, bool trackFinalCenterline = false)
        {
            TrackingCommittedPlan = false;
            Vector3 p3 = ac.Rb.worldCenterOfMass;
            Vector2 p = new Vector2(p3.x, p3.z);
            float speedForRadius = radiusReferenceSpeedMps > 1f ? radiusReferenceSpeedMps : Mathf.Max(1f, ac.Airspeed);
            float planningBankDeg = PlanningBankDeg(maxBankDeg, planningBankFraction);
            float radius = DubinsPath.TurnRadius(speedForRadius, planningBankDeg);

            if (!pathCommitted)
                CommitPath(p, AirTrackDeg, goalXZ, goalHeadingDeg, radius, speedForRadius, "최초확정");

            if (committedPathComplete)
            {
                SteerFinal(goalXZ, goalHeadingDeg, trackFinalCenterline);
                return;
            }

            if (committedIsFallback)
            {
                SteerToGroundTrack(committedFallbackHeadingDeg);
                return;
            }

            // 현재 세그먼트에서 진행도가 그 끝을 지났으면 다음 세그먼트로 넘어간다.
            for (int guard = 0; guard < committedPath.Length; guard++)
            {
                ProjectSegment(committedSegIdx, p, out float along, out _, out _, out _);
                bool lastSeg = committedSegIdx == committedPath.Length - 1;
                if (along < committedPath[committedSegIdx].length || lastSeg) break;
                committedSegIdx++;
            }

            var seg = committedPath[committedSegIdx];
            ProjectSegment(committedSegIdx, p, out float alongM, out float crossTrackM, out float pathHeadingDeg, out float curvature);

            // 끝난 구간의 편차는 더 이상 경로 이탈이 아니다. 마지막 구간이면 인계를 유지한다.
            if (committedSegIdx == committedPath.Length - 1 && alongM >= seg.length)
            {
                committedPathComplete = true;
                SteerFinal(goalXZ, goalHeadingDeg, trackFinalCenterline);
                return;
            }

            float segRadiusForThreshold = seg.kind == 'S' ? 0f : seg.radius;
            float threshold = Mathf.Max(CrossTrackReplanFloorM, CrossTrackReplanFractionOfRadius * segRadiusForThreshold);

            if (Mathf.Abs(crossTrackM) > threshold)
            {
                CommitPath(p, AirTrackDeg, goalXZ, goalHeadingDeg, radius, speedForRadius, $"편차초과 e={crossTrackM:F0}m");
                if (committedIsFallback)
                {
                    SteerToGroundTrack(committedFallbackHeadingDeg);
                    return;
                }
                ProjectSegment(committedSegIdx, p, out alongM, out crossTrackM, out pathHeadingDeg, out curvature);
            }

            // 정착시간 GuidanceSettlingTimeSec, 임계감쇠 GuidanceDampingRatio 로 유도한 게인(위 주석 참고).
            float wn = 4f / GuidanceSettlingTimeSec;
            float kxRadPerM = (wn * wn) / 9.81f;
            float feedbackSpeed = committedGroundTrack != null ? ac.GroundSpeed : speedForRadius;
            float kPsi = 2f * GuidanceDampingRatio * wn * feedbackSpeed / 9.81f;

            float bankFfDeg = Mathf.Atan2(curvature * speedForRadius * speedForRadius, 9.81f) * Mathf.Rad2Deg;
            float actualHeading = committedGroundTrack != null ? GroundTrackDeg : CurrentHeadingDeg;
            float headingErrDeg = Mathf.DeltaAngle(actualHeading, pathHeadingDeg);
            float bankFbDeg = kxRadPerM * Mathf.Rad2Deg * crossTrackM + kPsi * headingErrDeg;
            float bankCmd = Mathf.Clamp(bankFfDeg + bankFbDeg, -maxBankDeg, maxBankDeg);
            TrackingCommittedPlan = true;
            ApplyBankCommand(bankCmd);
        }

        internal void SteerFinal(Vector2 lineOriginXZ, float headingDeg, bool trackCenterline)
        {
            if (!trackCenterline)
            {
                SteerToGroundTrack(headingDeg);
                return;
            }

            Vector3 position = ac.Rb.worldCenterOfMass;
            float headingRad = headingDeg * Mathf.Deg2Rad;
            Vector2 left = new Vector2(-Mathf.Cos(headingRad), Mathf.Sin(headingRad));
            float crossTrackM = Vector2.Dot(new Vector2(position.x, position.z) - lineOriginXZ, left);
            // 기존 유도 시간만큼 전방의 중심선을 조준하고 방위 유지 루프를 사용한다.
            float lookAheadM = Mathf.Max(1f, ac.HasAmbientWind ? ac.GroundSpeed : ac.Airspeed) * GuidanceSettlingTimeSec;
            float interceptDeg = Mathf.Atan2(crossTrackM, lookAheadM) * Mathf.Rad2Deg;
            SteerToGroundTrack(headingDeg + interceptDeg);
        }

        internal void FollowEnergyPath(Vector2 tangent, float crossTrackM, float curvaturePerM)
        {
            const float gravity = 9.81f;
            float wn = 4f / GuidanceSettlingTimeSec;
            float speed = ac.GroundSpeed;
            float airspeed = ac.Airspeed;
            float bankFeedForward = Mathf.Atan2(curvaturePerM * airspeed * airspeed, gravity) * Mathf.Rad2Deg;
            float trackError = Mathf.DeltaAngle(GroundTrackDeg, WindKinematics.Heading(tangent));
            float bankFeedback = wn * wn / gravity * Mathf.Rad2Deg * crossTrackM +
                2f * GuidanceDampingRatio * wn * speed / gravity * trackError;
            ApplyBankCommand(Mathf.Clamp(bankFeedForward + bankFeedback, -maxBankDeg, maxBankDeg));
        }

        /// <summary>마지막으로 받은 플레어 목표 피치 [deg]. 계측용이며 조종에는 쓰지 않는다.</summary>
        public float LastFlarePitchDeg { get; private set; } = float.NaN;

        /// <summary>플레어. 목표 피치를 유지하고 롤은 수평으로.</summary>
        public void Flare(float thetaCmdDeg)
        {
            LastFlarePitchDeg = thetaCmdDeg;
            BankCommandDeg = 0f;
            float bankErr = 0f - ac.RollDeg();
            ac.rollInput = Mathf.Clamp(rollKp * bankErr - rollKd * RollRateDeg, -1f, 1f);
            ac.pitchInput = ac.AttitudeHoldPitchInput(thetaCmdDeg);
            ac.yawInput = 0f;
        }
    }
}
