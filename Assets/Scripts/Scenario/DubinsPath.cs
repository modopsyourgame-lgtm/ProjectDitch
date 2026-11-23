using UnityEngine;
using M = System.Math;

namespace Ditching.Scenario
{
    public enum DubinsType { None, LSL, RSR, LSR, RSL, RLR, LRL }

    /// <summary>
    /// Dubins 경로 한 해. t, p, q 는 반경 R 로 정규화된 세그먼트다.
    /// CSC 형(LSL/RSR/LSR/RSL) 에서 t, q 는 호의 각도[rad], p 는 직선 길이/R.
    /// CCC 형(RLR/LRL) 에서는 셋 다 호의 각도다.
    /// </summary>
    public struct DubinsResult
    {
        public bool valid;
        public DubinsType type;
        public float t, p, q;
        public float radius;

        public bool IsCsc => type == DubinsType.LSL || type == DubinsType.RSR ||
                             type == DubinsType.LSR || type == DubinsType.RSL;

        public float TotalLength => (t + p + q) * radius;
        public float StraightLength => IsCsc ? p * radius : 0f;
        public float TurnLength => IsCsc ? (t + q) * radius : (t + p + q) * radius;
        public float TurnAngleRad => IsCsc ? (t + q) : (t + p + q);
    }

    /// <summary>
    /// Dubins 최단 경로. 최소 선회 반경 R 을 갖는 이동체가
    /// (시작 위치, 시작 기수) -> (목표 위치, 목표 기수) 로 가는 최단 경로다.
    ///
    /// 표준 알고리즘 (Dubins 1957; Shkel &amp; Lumelsky 2001 의 폐형식) 을 그대로 옮겼다.
    /// 새로 발명하지 않았다.
    ///
    /// 각도 규약 : 이 클래스 내부는 수학 규약(+X 에서 반시계, rad) 을 쓴다.
    /// 프로젝트의 진방위(0 = +Z 북, 시계방향) 는 FromCompass() 로 변환한다.
    /// 평면 좌표는 (x, z) 를 (X, Y) 로 매핑한다.
    /// </summary>
    public static class DubinsPath
    {
        // 퇴화 기하(직선 구간 길이가 정확히 0 인 경우)에서 pSq 가 -1e-16 규모로 떨어져
        // 유효한 CSC 해가 통째로 버려지는 것을 막는다.
        const double NegTol = -1e-9;

        // 시작·목표의 선회원이 일치하는 퇴화. 이때 atan2 의 두 인수가 모두 0 근방이 되어
        // 방향이 무의미해지고 경로 길이가 pi/2 R 대신 2.5 pi R 로 튄다.
        // 자체 검증 C(좌 90도 선회)가 이 결함을 잡았다.
        const double Degen = 1e-6;

        static double Mod2Pi(double x)
        {
            const double T = 2.0 * M.PI;
            double r = x % T;
            return r < 0.0 ? r + T : r;
        }

        /// <summary>진방위[deg] -> 수학 각도[rad]. 방위 0(북, +Z) 는 수학 +Y 이므로 pi/2.</summary>
        public static float FromCompass(float headingDeg) => Mathf.PI * 0.5f - headingDeg * Mathf.Deg2Rad;

        // =====================================================================
        // 6개 후보 (정규화 좌표: 시작 원점·기수 0, 목표는 (d, 0) 방향)
        //
        // 배정밀도로 계산한다. 단정밀도로 두면 d 가 작을 때
        //   pSq = 2 + d^2 - 2 cos(a-b) + ...
        // 에서 2 와 2 가 상쇄되며 d^2 항이 통째로 사라진다(자릿수 소실).
        // 자체 검증 B(같은 직선·같은 기수, L = 1 m, R = 2500 m)가 이 결함을 잡아
        // 길이 1 m 를 0 m 로 내놓았다.
        // =====================================================================

        static bool Lsl(double d, double a, double b, out double t, out double p, out double q)
        {
            t = p = q = 0.0;
            double sa = M.Sin(a), ca = M.Cos(a), sb = M.Sin(b), cb = M.Cos(b);
            double cab = M.Cos(a - b);
            double pSq = 2.0 + d * d - 2.0 * cab + 2.0 * d * (sa - sb);
            if (pSq < 0.0) { if (pSq < NegTol) return false; pSq = 0.0; }
            double y = cb - ca, x = d + sa - sb;
            if (M.Abs(y) < Degen && M.Abs(x) < Degen)
            {
                // 두 좌선회 원이 일치한다 -> 직선 구간이 없고 경로는 단일 좌선회 호다.
                // 이때 atan2(y, x) 의 두 인수가 모두 0 근방이라 방향이 무의미해진다.
                t = Mod2Pi(b - a); p = 0.0; q = 0.0;
                return true;
            }
            double tmp = M.Atan2(y, x);
            t = Mod2Pi(tmp - a);
            p = M.Sqrt(pSq);
            q = Mod2Pi(b - tmp);
            return true;
        }

        static bool Rsr(double d, double a, double b, out double t, out double p, out double q)
        {
            t = p = q = 0.0;
            double sa = M.Sin(a), ca = M.Cos(a), sb = M.Sin(b), cb = M.Cos(b);
            double cab = M.Cos(a - b);
            double pSq = 2.0 + d * d - 2.0 * cab + 2.0 * d * (sb - sa);
            if (pSq < 0.0) { if (pSq < NegTol) return false; pSq = 0.0; }
            double y = ca - cb, x = d - sa + sb;
            if (M.Abs(y) < Degen && M.Abs(x) < Degen)
            {
                // 두 우선회 원이 일치한다 -> 단일 우선회 호.
                t = Mod2Pi(a - b); p = 0.0; q = 0.0;
                return true;
            }
            double tmp = M.Atan2(y, x);
            t = Mod2Pi(a - tmp);
            p = M.Sqrt(pSq);
            q = Mod2Pi(tmp - b);
            return true;
        }

        static bool Lsr(double d, double a, double b, out double t, out double p, out double q)
        {
            t = p = q = 0.0;
            double sa = M.Sin(a), ca = M.Cos(a), sb = M.Sin(b), cb = M.Cos(b);
            double cab = M.Cos(a - b);
            double pSq = -2.0 + d * d + 2.0 * cab + 2.0 * d * (sa + sb);
            if (pSq < 0.0) { if (pSq < NegTol) return false; pSq = 0.0; }
            p = M.Sqrt(pSq);
            double tmp = M.Atan2(-ca - cb, d + sa + sb) - M.Atan2(-2.0, p);
            t = Mod2Pi(tmp - a);
            q = Mod2Pi(tmp - Mod2Pi(b));
            return true;
        }

        static bool Rsl(double d, double a, double b, out double t, out double p, out double q)
        {
            t = p = q = 0.0;
            double sa = M.Sin(a), ca = M.Cos(a), sb = M.Sin(b), cb = M.Cos(b);
            double cab = M.Cos(a - b);
            double pSq = d * d - 2.0 + 2.0 * cab - 2.0 * d * (sa + sb);
            if (pSq < 0.0) { if (pSq < NegTol) return false; pSq = 0.0; }
            p = M.Sqrt(pSq);
            double tmp = M.Atan2(ca + cb, d - sa - sb) - M.Atan2(2.0, p);
            t = Mod2Pi(a - tmp);
            q = Mod2Pi(b - tmp);
            return true;
        }

        static bool Rlr(double d, double a, double b, out double t, out double p, out double q)
        {
            t = p = q = 0.0;
            double sa = M.Sin(a), ca = M.Cos(a), sb = M.Sin(b), cb = M.Cos(b);
            double cab = M.Cos(a - b);
            double tmp = (6.0 - d * d + 2.0 * cab + 2.0 * d * (sa - sb)) / 8.0;
            if (M.Abs(tmp) > 1.0) return false;
            double phi = M.Atan2(ca - cb, d - sa + sb);
            p = Mod2Pi(2.0 * M.PI - M.Acos(tmp));
            t = Mod2Pi(a - phi + Mod2Pi(p * 0.5));
            q = Mod2Pi(a - b - t + Mod2Pi(p));
            return true;
        }

        static bool Lrl(double d, double a, double b, out double t, out double p, out double q)
        {
            t = p = q = 0.0;
            double sa = M.Sin(a), ca = M.Cos(a), sb = M.Sin(b), cb = M.Cos(b);
            double cab = M.Cos(a - b);
            double tmp = (6.0 - d * d + 2.0 * cab + 2.0 * d * (sb - sa)) / 8.0;
            if (M.Abs(tmp) > 1.0) return false;
            // 주의 : atan2 항의 부호는 마이너스다. -a - phi + p/2.
            // 처음에 -a + phi 로 잘못 적었고, 자체 검증 E(경로 적분 종점 일치)가
            // 위치 오차 1.82 R 로 이를 잡아냈다. 기수 오차는 0 이었으므로
            // 길이나 기수만 보는 검사로는 놓친다.
            double phi = M.Atan2(ca - cb, d + sa - sb);
            p = Mod2Pi(2.0 * M.PI - M.Acos(tmp));
            t = Mod2Pi(-a - phi + Mod2Pi(p * 0.5));
            q = Mod2Pi(Mod2Pi(b) - a - t + Mod2Pi(p));
            return true;
        }

        // =====================================================================

        static void Normalize(Vector2 p0, float h0, Vector2 p1, float h1, float radius,
                              out double d, out double a, out double b)
        {
            double dx = (double)p1.x - p0.x, dy = (double)p1.y - p0.y;
            d = M.Sqrt(dx * dx + dy * dy) / radius;
            double theta = Mod2Pi(M.Atan2(dy, dx));
            a = Mod2Pi(h0 - theta);
            b = Mod2Pi(h1 - theta);
        }

        /// <summary>여섯 후보를 모두 풀어 최단을 고른다. 각도는 수학 규약[rad].</summary>
        public static DubinsResult Solve(Vector2 p0, float heading0Rad,
                                         Vector2 p1, float heading1Rad, float radius)
        {
            var best = new DubinsResult { valid = false, radius = radius, type = DubinsType.None };
            if (radius <= 1e-4f || float.IsInfinity(radius)) return best;

            Normalize(p0, heading0Rad, p1, heading1Rad, radius, out double d, out double a, out double b);

            double bestLen = double.MaxValue;
            void Try(bool ok, double t, double p, double q, DubinsType type)
            {
                if (!ok) return;
                double len = t + p + q;
                if (len >= bestLen) return;
                bestLen = len;
                best = new DubinsResult
                {
                    valid = true,
                    type = type,
                    t = (float)t,
                    p = (float)p,
                    q = (float)q,
                    radius = radius
                };
            }

            Try(Lsl(d, a, b, out var t1, out var p1n, out var q1), t1, p1n, q1, DubinsType.LSL);
            Try(Rsr(d, a, b, out var t2, out var p2, out var q2), t2, p2, q2, DubinsType.RSR);
            Try(Lsr(d, a, b, out var t3, out var p3, out var q3), t3, p3, q3, DubinsType.LSR);
            Try(Rsl(d, a, b, out var t4, out var p4, out var q4), t4, p4, q4, DubinsType.RSL);
            Try(Rlr(d, a, b, out var t5, out var p5, out var q5), t5, p5, q5, DubinsType.RLR);
            Try(Lrl(d, a, b, out var t6, out var p6, out var q6), t6, p6, q6, DubinsType.LRL);

            return best;
        }

        /// <summary>진방위[deg] 입력판. 평면 좌표는 (x, z).</summary>
        public static DubinsResult SolveCompass(Vector2 p0XZ, float heading0Deg,
                                                Vector2 p1XZ, float heading1Deg, float radius)
            => Solve(p0XZ, FromCompass(heading0Deg), p1XZ, FromCompass(heading1Deg), radius);

        /// <summary>Constant horizontal wind. Translate the endpoint by its negative drift during flight.</summary>
        public static DubinsResult SolveDrifting(Vector2 start, float startAirHeadingDeg, Vector2 goal,
            float finalGroundTrackDeg, float radius, float airspeed, Vector2 windMps)
        {
            if (!WindKinematics.Present(windMps))
                return SolveCompass(start, startAirHeadingDeg, goal, finalGroundTrackDeg, radius);
            if (!(radius > 1e-4f) || float.IsInfinity(radius) ||
                !WindKinematics.TryTrack(WindKinematics.Track(finalGroundTrackDeg), airspeed, windMps,
                    out var finalAirVelocity, out _))
                return default;

            float startHeading = FromCompass(startAirHeadingDeg);
            float finalHeading = Mathf.Atan2(finalAirVelocity.y, finalAirVelocity.x);
            float windSpeed = windMps.magnitude;
            float seconds = Vector2.Distance(start, goal) / airspeed;
            const float endpointToleranceM = 0.01f; // Numerical residual on the translated endpoint.
            for (int i = 0; i < 20; i++)
            {
                var candidate = Solve(start, startHeading, goal - windMps * seconds, finalHeading, radius);
                if (!candidate.valid) return default;
                float candidateTime = candidate.TotalLength / airspeed;
                if (Mathf.Abs(candidateTime - seconds) * windSpeed <= endpointToleranceM) return candidate;
                seconds = candidateTime;
            }

            // Fixed-point iteration can jump near switches between Dubins words. A bounded time
            // solve covers these cases without using a still-air solution when closure fails.
            float minimumGroundSpeed = airspeed - windSpeed;
            if (minimumGroundSpeed <= 0f) return default;
            float low = 0f;
            float high = (Vector2.Distance(start, goal) + 8f * Mathf.PI * radius) / minimumGroundSpeed;
            for (int i = 0; i < 40; i++)
            {
                seconds = (low + high) * 0.5f;
                var candidate = Solve(start, startHeading, goal - windMps * seconds, finalHeading, radius);
                if (!candidate.valid) return default;
                float candidateTime = candidate.TotalLength / airspeed;
                if (Mathf.Abs(candidateTime - seconds) * windSpeed <= endpointToleranceM) return candidate;
                if (candidateTime > seconds) low = seconds;
                else high = seconds;
            }
            return default;
        }

        internal static Vector2 GroundPoint(DubinsSegment segment, float alongM, float priorAirM,
            float airspeed, Vector2 windMps, out Vector2 groundVelocity)
        {
            double x = segment.start.x, z = segment.start.y, heading = segment.headingStartRad;
            double radius = segment.kind == 'S' ? 1d : segment.radius;
            Step(segment.kind, alongM / radius, radius, ref x, ref z, ref heading);
            groundVelocity = new Vector2((float)M.Cos(heading), (float)M.Sin(heading)) * airspeed + windMps;
            return new Vector2((float)x, (float)z) + windMps * ((priorAirM + alongM) / airspeed);
        }

        /// <summary>여섯 후보 전부를 반환한다(검증용).</summary>
        public static DubinsResult[] AllCandidates(Vector2 p0, float heading0Rad,
                                                   Vector2 p1, float heading1Rad, float radius)
        {
            Normalize(p0, heading0Rad, p1, heading1Rad, radius, out double d, out double a, out double b);

            var list = new System.Collections.Generic.List<DubinsResult>();
            void Add(bool ok, double t, double p, double q, DubinsType ty)
            {
                list.Add(new DubinsResult
                {
                    valid = ok,
                    type = ty,
                    t = (float)t,
                    p = (float)p,
                    q = (float)q,
                    radius = radius
                });
            }
            Add(Lsl(d, a, b, out var t1, out var p1n, out var q1), t1, p1n, q1, DubinsType.LSL);
            Add(Rsr(d, a, b, out var t2, out var p2, out var q2), t2, p2, q2, DubinsType.RSR);
            Add(Lsr(d, a, b, out var t3, out var p3, out var q3), t3, p3, q3, DubinsType.LSR);
            Add(Rsl(d, a, b, out var t4, out var p4, out var q4), t4, p4, q4, DubinsType.RSL);
            Add(Rlr(d, a, b, out var t5, out var p5, out var q5), t5, p5, q5, DubinsType.RLR);
            Add(Lrl(d, a, b, out var t6, out var p6, out var q6), t6, p6, q6, DubinsType.LRL);
            return list.ToArray();
        }

        // =====================================================================
        // 경로 적분 (검증용) — 세 세그먼트를 실제로 따라가 종점 자세를 재구성한다.
        // 여섯 공식 전부를 한꺼번에 검산하는 가장 강한 시험이다.
        // 길이만 맞고 위치가 틀린 결함(LRL 부호 오류)은 이 시험으로만 잡힌다.
        // =====================================================================

        static readonly char[][] Words =
        {
            null,
            new[] { 'L', 'S', 'L' },
            new[] { 'R', 'S', 'R' },
            new[] { 'L', 'S', 'R' },
            new[] { 'R', 'S', 'L' },
            new[] { 'R', 'L', 'R' },
            new[] { 'L', 'R', 'L' },
        };

        static void Step(char seg, double amount, double R,
                         ref double px, ref double py, ref double th)
        {
            if (seg == 'L')
            {
                px += R * (M.Sin(th + amount) - M.Sin(th));
                py += R * (M.Cos(th) - M.Cos(th + amount));
                th += amount;
            }
            else if (seg == 'R')
            {
                px += R * (M.Sin(th) - M.Sin(th - amount));
                py += R * (M.Cos(th - amount) - M.Cos(th));
                th -= amount;
            }
            else // 'S' — amount 는 R 단위로 정규화된 길이
            {
                px += amount * R * M.Cos(th);
                py += amount * R * M.Sin(th);
            }
        }

        /// <summary>경로를 적분해 얻은 종점 위치·기수(수학 규약 rad).</summary>
        public static void EndPose(DubinsResult r, Vector2 start, float heading0Rad,
                                   out Vector2 endPos, out float endHeadingRad)
        {
            endPos = start;
            endHeadingRad = heading0Rad;
            if (!r.valid || r.type == DubinsType.None) return;
            var w = Words[(int)r.type];
            double px = start.x, py = start.y, th = heading0Rad, R = r.radius;
            Step(w[0], r.t, R, ref px, ref py, ref th);
            Step(w[1], r.p, R, ref px, ref py, ref th);
            Step(w[2], r.q, R, ref px, ref py, ref th);
            endPos = new Vector2((float)px, (float)py);
            endHeadingRad = (float)th;
        }

        // =====================================================================
        // [14-d] 세그먼트 분해 — "경로를 한 번 확정하고 추종" 하려면 각 호의 중심·반경·
        // 시작/끝 기수와 직선 구간의 양 끝점이 고정된 상태로 필요하다. EndPose 는 종점만
        // 돌려주고 중간 기하를 버리므로, 같은 Step 적분을 세그먼트마다 멈춰 중간 상태를 남긴다.
        // =====================================================================
        public struct DubinsSegment
        {
            public char kind;                      // 'L' / 'R' / 'S'
            public Vector2 start, end;              // 세그먼트 시작·끝 위치
            public float headingStartRad, headingEndRad; // 수학 규약
            public Vector2 center;                  // L/R 만 의미 있음
            public float radius;                     // L/R 만 의미 있음 (S 는 0)
            public float length;                     // 호 길이 또는 직선 길이 [m]
        }

        /// <summary>길이가 0에 가까운 구간(예: CCC 형에서 t 가 0)은 건너뛴다 — 실제로 안 나는 구간을
        /// 추종 대상에 넣으면 진행도 판정이 그 자리에서 멈춰버린다.</summary>
        const double MinSegmentAmount = 1e-9;

        public static DubinsSegment[] BuildSegments(DubinsResult r, Vector2 start, float heading0Rad)
        {
            if (!r.valid || r.type == DubinsType.None) return System.Array.Empty<DubinsSegment>();
            var w = Words[(int)r.type];
            double[] amounts = { r.t, r.p, r.q };
            var segs = new System.Collections.Generic.List<DubinsSegment>(3);
            double px = start.x, py = start.y, th = heading0Rad, R = r.radius;
            for (int i = 0; i < 3; i++)
            {
                double amount = amounts[i];
                if (amount <= MinSegmentAmount) continue;
                char seg = w[i];
                double px0 = px, py0 = py, th0 = th;
                Vector2 center = Vector2.zero;
                if (seg == 'L') center = new Vector2((float)(px0 - R * M.Sin(th0)), (float)(py0 + R * M.Cos(th0)));
                else if (seg == 'R') center = new Vector2((float)(px0 + R * M.Sin(th0)), (float)(py0 - R * M.Cos(th0)));
                Step(seg, amount, R, ref px, ref py, ref th);
                segs.Add(new DubinsSegment
                {
                    kind = seg,
                    start = new Vector2((float)px0, (float)py0),
                    end = new Vector2((float)px, (float)py),
                    headingStartRad = (float)th0,
                    headingEndRad = (float)th,
                    center = center,
                    radius = seg == 'S' ? 0f : (float)R,
                    length = (float)(amount * R),   // t/q 는 rad(호 길이=각도x R), p 는 이미 길이/R 이므로 둘 다 amount*R.
                });
            }
            return segs.ToArray();
        }

        // =====================================================================
        // 활공 에너지
        // =====================================================================

        /// <summary>
        /// 선회 강하 배율. 상수가 아니라 항력극선에서 유도한 뱅크각의 함수다.
        ///
        ///   같은 속도에서 하중배수 n = 1/cos(phi) 이면 CL_n = n CL_1
        ///   CD_n = CD0 + k CL_n^2 = CD0 + k n^2 CL_1^2
        ///   최적 활공점에서는 유해항력 = 유도항력, 즉 CD0 = k CL_1^2
        ///   따라서 D_n / D_1 = (CD0 + n^2 CD0) / (CD0 + CD0) = (1 + n^2) / 2
        ///   강하율은 w = D V / W 이므로 같은 비율로 커진다.
        ///
        /// phi = 0 -> n = 1 -> 배율 1 로 정확히 수렴한다.
        /// </summary>
        public static float TurnSinkMultiplier(float bankDeg)
        {
            float n = 1f / Mathf.Cos(bankDeg * Mathf.Deg2Rad);
            return (1f + n * n) * 0.5f;
        }

        /// <summary>선회 반경 [m]. R = V^2 / (g tan(phi)).</summary>
        public static float TurnRadius(float speedMps, float bankDeg)
        {
            float t = Mathf.Tan(bankDeg * Mathf.Deg2Rad);
            return t <= 1e-4f ? float.PositiveInfinity : speedMps * speedMps / (9.81f * t);
        }

        /// <summary>Dubins 경로를 활공하는 데 드는 고도 [m].</summary>
        public static float AltitudeCost(DubinsResult path, float bestLD, float bankDeg)
        {
            if (!path.valid) return float.PositiveInfinity;
            float mult = TurnSinkMultiplier(bankDeg);
            return (path.StraightLength + path.TurnLength * mult) / Mathf.Max(0.01f, bestLD);
        }
    }
}
