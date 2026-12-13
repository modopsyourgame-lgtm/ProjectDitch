using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 지형 종류. 판정 코드는 오직 이 값만 본다.
    /// 시나리오 이름("허드슨강" 등)은 표시용 문자열로만 흐르며 판정에 관여하지 않는다.
    /// </summary>
    public enum TerrainKind
    {
        Water,      // 착수 물리 적용
        Runway,     // 지금은 Water 와 동일한 물리. 지상 착륙 물리는 이번 범위 밖.
        Land        // 즉시 실패 (육지 충돌)
    }

    public enum FailureKind
    {
        BothEnginesOut
    }

    [Serializable]
    public class FailureEvent
    {
        public FailureKind kind = FailureKind.BothEnginesOut;
        [Tooltip("시나리오 시작으로부터의 경과 시간 [s]. 0 = 시작과 동시에.")]
        public float timeSeconds;
    }

    public enum WindMode { Off, Primary, Secondary }

    /// <summary>회차에 적용할 수 있는 일정 수평풍 두 관측과 기존 난류 입력.</summary>
    [Serializable]
    public class WeatherData
    {
        [Tooltip("월드 평균 수평풍 [m/s]. X = 동, Z = 북.")]
        public Vector3 windMps = Vector3.zero;
        public Vector3 secondaryWindMps;
        public string windLabel;
        public string secondaryWindLabel;
        public string windUnavailableReason;
        [Tooltip("해면 기온 [C]. 현재 공기밀도 모델은 이 값을 쓰지 않는다.")]
        public float seaLevelTempC = 15f;
        [Tooltip("해면 기압 [hPa]. 현재 공기밀도 모델은 이 값을 쓰지 않는다.")]
        public float seaLevelPressureHpa = 1013.25f;
        [Tooltip("난류 강도 [m/s]. DitchingAircraft.turbulence.intensity 로 전달된다.")]
        public float turbulenceMps = 0f;

        public Vector3 WindFor(WindMode mode)
        {
            Vector3 wind = mode switch
            {
                WindMode.Primary => windMps,
                WindMode.Secondary => secondaryWindMps,
                _ => Vector3.zero
            };
            return new Vector3(wind.x, 0f, wind.z);
        }

        public bool HasWind(WindMode mode) => WindKinematics.Present(WindKinematics.Horizontal(WindFor(mode)));

        public string WindLabel(WindMode mode) => mode switch
        {
            WindMode.Primary => windLabel ?? "관측 1",
            WindMode.Secondary => secondaryWindLabel ?? "관측 2",
            _ => "꺼짐"
        };

        public static Vector3 FromTrueWind(float fromDegrees, float knots)
            => -ScenarioDefinition.HeadingToDir(fromDegrees) * (knots * (1852f / 3600f));
    }

    /// <summary>
    /// 지형 종류별 표시 색. 전부 표현 계층 전용이며 판정에 일절 관여하지 않는다.
    /// 지형 판정은 여전히 y = 0 평면의 점-폴리곤 검사다.
    /// </summary>
    [Serializable]
    public class TerrainPalette
    {
        [Header("색 (종류별)")]
        [Tooltip("강·후보 수면. 파랑 계열.")]
        public Color water = new Color(0.07f, 0.28f, 0.50f);
        [Tooltip("어느 폴리곤에도 속하지 않는 열린 수면. 강과 구분되도록 색조를 다르게 둔다.")]
        public Color openWater = new Color(0.10f, 0.16f, 0.26f);
        [Tooltip("육지 윗면. 파랑이 아닌 어두운 회녹색.")]
        public Color landTop = new Color(0.24f, 0.30f, 0.20f);
        [Tooltip("육지 옆면. 윗면보다 어둡게 해 입체감과 시차 단서를 만든다.")]
        public Color landSide = new Color(0.13f, 0.17f, 0.11f);
        [Tooltip("활주로. 육지와 확실히 대비되는 밝은 회색.")]
        public Color runway = new Color(0.78f, 0.79f, 0.82f);

        [Header("테두리")]
        public Color outline = new Color(0.95f, 0.95f, 0.85f, 1f);
        public float outlineWidth = 14f;

        [Header("육지 압출 (표시 전용)")]
        [Tooltip("육지 폴리곤을 해면에서 위로 밀어 올리는 높이 [m]. 표시 전용이며 콜라이더를 만들지 않는다.")]
        public float landHeightM = 60f;
        [Tooltip("활주로를 육지 윗면 위로 띄우는 간격 [m]. z-fighting 방지.")]
        public float runwayLiftM = 1.5f;

        [Header("카메라 (표시 전용)")]
        [Tooltip("추격 카메라 farClipPlane [m]. 시나리오 규모에 따라 정한다 : 시작점에서 가장 먼 지형 정점까지의 거리 " +
                 "+ TerrainField 의 열린 수면 패드(12 km) 에 여유를 더한 값. " +
                 "허드슨(약 30 km 규모)은 80 km, 김리(약 150 km 규모)는 250 km. 판정에는 관여하지 않는다.")]
        public float cameraFarClipM = 80000f;

        [Header("지면 격자")]
        public bool showGrid = true;
        [Tooltip("격자 간격 [m]. 시나리오 규모에 맞춘다 : 장면 폭의 약 1/30 (허드슨 30 km -> 1 km, 김리 150 km -> 5 km).")]
        public float gridSpacingM = 1000f;
        [Tooltip("몇 칸마다 굵은 선을 그릴 것인가.")]
        public int gridMajorEvery = 5;
        public Color gridMinor = new Color(0.55f, 0.70f, 0.80f, 1f);
        public Color gridMajor = new Color(0.85f, 0.93f, 1.0f, 1f);
        public float gridMinorWidth = 3f;
        public float gridMajorWidth = 9f;
        [Tooltip("육지 윗면 위에 겹쳐 그리는 격자의 명도 배율.")]
        public float gridOnLandBrightness = 0.55f;

        [Header("기체 직하 표식")]
        [Tooltip("활공 도달원(초록)과 겹치지 않게 다른 색조를 쓴다.")]
        public Color groundMarker = new Color(1f, 0.72f, 0.15f, 1f);
        public float groundMarkerRadiusM = 180f;
        public float groundMarkerWidth = 10f;

        public Color For(TerrainKind k)
            => k == TerrainKind.Water ? water
             : k == TerrainKind.Runway ? runway
             : landTop;
    }

    /// <summary>
    /// 판정·표시용 지형 폴리곤. XZ 평면(미터), 지형 고도는 전부 해면(y=0).
    /// </summary>
    [Serializable]
    public class TerrainPolygon
    {
        public string displayName;
        public TerrainKind kind = TerrainKind.Water;
        [Tooltip("true 면 착륙 후보지로 HUD 에 거리/필요 활공비가 표시된다.")]
        public bool isLandingSite;
        [Tooltip("같은 공항의 활주로들을 묶는 이름. 도달성 보고에서 대표값을 뽑을 단위다. " +
                 "비워 두면 displayName 이 곧 그룹이다. 판정에는 쓰지 않는다(표시·집계 전용).")]
        public string siteGroup = "";
        [Tooltip("반시계 방향 정점 목록 [m].")]
        public Vector2[] pointsXZ = Array.Empty<Vector2>();
        [Tooltip("권장 접근 방위 [deg]. 강은 축 방향, 활주로는 활주로 방위. " +
                 "폴리곤에 진입한 뒤 이 방위로 정렬해 남은 고도를 소진한다. " +
                 "현재 진행 방향과 180도 이상 어긋나면 반대 방향을 쓴다.")]
        public float preferredHeadingDeg;
        [Tooltip("이 후보지 전용 FAF 거리 [m]. 0 이면 ScenarioDefinition.finalApproachFixDistanceM 을 쓴다.")]
        public float fafDistanceOverrideM = 0f;
        [Tooltip("검증 자동조종에서 Dubins 경로를 마친 뒤 활주로 중심선을 추종한다.")]
        public bool trackFinalCenterline;
        [Tooltip("true 면 아래 color 를 쓰고, false 면 ScenarioDefinition.palette 의 종류별 색을 쓴다.")]
        public bool overrideColor = false;
        public Color color = Color.gray;
        [Tooltip("렌더링 y 오프셋 [m]. 겹치는 폴리곤의 z-fighting 방지용.")]
        public float renderY;

        [Tooltip("[BL-005] 활주로(Runway) 전용, 선택 사항. 두 진입단의 실제 공식 명칭(예: \"04\",\"22\")과 그 진방위 [deg] — " +
                 "채워 두면 Dubins 판정 코드가 진방위에서 라벨을 역산(활주로 번호는 통상 자기방위 x 10 인데 진방위로 역산하면 " +
                 "자기편차만큼 어긋난다)하지 않고 이 실제 명칭을 그대로 쓴다. 비워 두면(null) 기존처럼 진방위에서 역산한다 " +
                 "(1549 전용 분기가 아니다 — 실제 명칭을 아는 어떤 활주로에도 같은 방식으로 채울 수 있다).")]
        public string[] runwayIdentOverride;
        [Tooltip("runwayIdentOverride 와 같은 순서의 실측 진방위 [deg]. 라벨을 고를 때 이 방위에 가장 가까운 쪽을 쓴다.")]
        public float[] runwayIdentHeadingDeg;
        [Tooltip("[BL-005 후속] 활주로 전용, 선택 사항. runwayIdentOverride 와 같은 순서의 이설 착륙대(displaced threshold) 오프셋 [m] — " +
                 "그 진입단에서 활주로 안쪽(반대쪽 끝 방향)으로 이만큼 들어간 지점을 판정용 임계점으로 쓴다. 비워 두거나(null) 0 이면 " +
                 "물리적 끝점을 그대로 쓴다. 폴리곤 기하(pointsXZ, 렌더링)는 바꾸지 않는다 — 판정(EvaluateSite)에서만 쓴다.")]
        public float[] runwayDisplacedThresholdM;

        /// <summary>hdg 방향 진입단의 이설 착륙대 오프셋 [m]. runwayIdentOverride/runwayIdentHeadingDeg 와 같은 방식(최근접 진방위)으로 매칭한다. 없으면 0.</summary>
        public float DisplacedThresholdM(float hdg)
        {
            if (runwayIdentHeadingDeg == null || runwayDisplacedThresholdM == null ||
                runwayIdentHeadingDeg.Length != runwayDisplacedThresholdM.Length || runwayIdentHeadingDeg.Length == 0)
                return 0f;
            int best = 0;
            float bestDelta = float.MaxValue;
            for (int i = 0; i < runwayIdentHeadingDeg.Length; i++)
            {
                float delta = Mathf.Abs(Mathf.DeltaAngle(hdg, runwayIdentHeadingDeg[i]));
                if (delta < bestDelta) { bestDelta = delta; best = i; }
            }
            return runwayDisplacedThresholdM[best];
        }

        // ---------- 기하 ----------

        public bool Contains(Vector2 p)
        {
            var v = pointsXZ;
            if (v == null || v.Length < 3) return false;
            bool inside = false;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            {
                if ((v[i].y > p.y) != (v[j].y > p.y) &&
                    p.x < (v[j].x - v[i].x) * (p.y - v[i].y) / (v[j].y - v[i].y) + v[i].x)
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>폴리곤 경계까지의 최단 거리 [m]. 내부면 0.</summary>
        public float DistanceTo(Vector2 p)
        {
            if (Contains(p)) return 0f;
            float best = float.MaxValue;
            var v = pointsXZ;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
                best = Mathf.Min(best, DistancePointSegment(p, v[j], v[i]));
            return best;
        }

        /// <summary>폴리곤 위의 최근접점.</summary>
        public Vector2 ClosestPoint(Vector2 p)
        {
            if (Contains(p)) return p;
            float best = float.MaxValue;
            Vector2 bestPt = pointsXZ.Length > 0 ? pointsXZ[0] : Vector2.zero;
            var v = pointsXZ;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            {
                Vector2 c = ClosestOnSegment(p, v[j], v[i]);
                float d = (c - p).sqrMagnitude;
                if (d < best) { best = d; bestPt = c; }
            }
            return bestPt;
        }

        public Vector2 Centroid()
        {
            if (pointsXZ == null || pointsXZ.Length == 0) return Vector2.zero;
            Vector2 sum = Vector2.zero;
            foreach (var p in pointsXZ) sum += p;
            return sum / pointsXZ.Length;
        }

        /// <summary>
        /// 최종 접근 기하. 종류(kind)에만 반응하고 표시 이름은 절대 보지 않는다.
        ///
        ///   threshold  : 착륙 진입단
        ///   landingDir : 진입단을 지나 착륙해 나아가는 방향 (단위벡터)
        ///   faf        : 진입단에서 landingDir 반대로 fafDistanceM 만큼 뒤
        ///
        /// Runway : 활주로 사각형을 축에 투영해 양 끝을 뽑고, 접근하는 쪽에 가까운 끝이 진입단이다.
        ///          착륙 방향은 활주로 축에 구속되므로 landingDir 은 활주로 방위가 된다.
        /// 그 외   : 강 같은 넓은 착륙대는 진입단이 없고 어느 방향으로도 들어갈 수 있다.
        ///          경계 최근접점을 진입단으로, 접근 기수 방향을 착륙 방향으로 본다.
        /// </summary>
        public bool TryGetApproach(Vector2 from, float fafDistanceM,
                                   out Vector2 threshold, out Vector2 faf,
                                   out Vector2 landingDir, out float effectiveLengthM)
        {
            threshold = faf = Vector2.zero;
            landingDir = Vector2.up;
            effectiveLengthM = 0f;
            if (pointsXZ == null || pointsXZ.Length < 3) return false;

            if (kind == TerrainKind.Runway)
            {
                // 축 투영으로 양 끝을 뽑는다. 정점 순서·winding·정점 개수에 의존하지 않는다.
                float r = preferredHeadingDeg * Mathf.Deg2Rad;
                Vector2 axis = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
                Vector2 c = Centroid();
                float smin = float.MaxValue, smax = float.MinValue;
                foreach (var v in pointsXZ)
                {
                    float s = Vector2.Dot(v - c, axis);
                    if (s < smin) smin = s;
                    if (s > smax) smax = s;
                }
                Vector2 endA = c + axis * smin;
                Vector2 endB = c + axis * smax;
                bool aNear = (endA - from).sqrMagnitude <= (endB - from).sqrMagnitude;
                threshold = aNear ? endA : endB;
                Vector2 far = aNear ? endB : endA;
                Vector2 d = far - threshold;
                if (d.sqrMagnitude < 1e-6f) return false;
                landingDir = d.normalized;
                effectiveLengthM = smax - smin;
            }
            else
            {
                threshold = ClosestPoint(from);
                Vector2 d = threshold - from;
                if (d.sqrMagnitude < 1e-6f) return false;
                landingDir = d.normalized;
                // 착륙 방향으로 폴리곤이 얼마나 긴가 (land-long 예산)
                float smin = float.MaxValue, smax = float.MinValue;
                foreach (var v in pointsXZ)
                {
                    float s = Vector2.Dot(v, landingDir);
                    if (s < smin) smin = s;
                    if (s > smax) smax = s;
                }
                effectiveLengthM = smax - smin;
            }

            faf = threshold - landingDir * fafDistanceM;
            return true;
        }

        /// <summary>
        /// 활주로 양 끝. 활주로 하나에 진입단은 둘이고, 착륙 방향도 둘이다.
        /// TryGetApproach 는 접근하는 쪽에 가까운 끝 하나만 고르므로
        /// 두 방향을 모두 후보로 평가하려면 이쪽을 쓴다.
        /// 축 투영이라 정점 순서·winding·정점 개수에 의존하지 않는다.
        /// </summary>
        public bool TryGetRunwayEnds(out Vector2 endA, out Vector2 endB, out float lengthM)
        {
            endA = endB = Vector2.zero;
            lengthM = 0f;
            if (kind != TerrainKind.Runway || pointsXZ == null || pointsXZ.Length < 3) return false;

            float r = preferredHeadingDeg * Mathf.Deg2Rad;
            Vector2 axis = new Vector2(Mathf.Sin(r), Mathf.Cos(r));
            Vector2 c = Centroid();
            float smin = float.MaxValue, smax = float.MinValue;
            foreach (var v in pointsXZ)
            {
                float s = Vector2.Dot(v - c, axis);
                if (s < smin) smin = s;
                if (s > smax) smax = s;
            }
            endA = c + axis * smin;   // preferredHeading 반대쪽 끝 = 'preferredHeading 으로 착륙'하는 진입단
            endB = c + axis * smax;
            lengthM = smax - smin;
            return lengthM > 1f;
        }

        /// <summary>
        /// 내부의 한 점에서 진방위 방향으로 폴리곤 경계까지의 거리 [m].
        /// 잉여 고도를 소진할 수 있는 '남은 활주 거리' 를 재는 데 쓴다.
        /// 볼록하지 않은 폴리곤에서도 가장 가까운 교점을 쓰므로 보수적이다.
        /// </summary>
        public float DistanceToBoundaryAlong(Vector2 from, float headingDeg)
        {
            var v = pointsXZ;
            if (v == null || v.Length < 3) return 0f;
            float r = headingDeg * Mathf.Deg2Rad;
            Vector2 d = new Vector2(Mathf.Sin(r), Mathf.Cos(r));

            float best = float.MaxValue;
            for (int i = 0, j = v.Length - 1; i < v.Length; j = i++)
            {
                Vector2 a = v[j], b = v[i];
                Vector2 e = b - a;
                float denom = d.x * e.y - d.y * e.x;
                if (Mathf.Abs(denom) < 1e-9f) continue;      // 평행
                Vector2 w = a - from;
                float t = (w.x * e.y - w.y * e.x) / denom;   // from + t*d
                float u = (w.x * d.y - w.y * d.x) / denom;   // a + u*e
                if (t > 1e-4f && u >= 0f && u <= 1f) best = Mathf.Min(best, t);
            }
            return best == float.MaxValue ? 0f : best;
        }

        /// <summary>
        /// 목표점에서 착륙 방향으로 '수로를 따라' 남은 거리 [m].
        ///
        /// 직선 광선(DistanceToBoundaryAlong)은 굽은 띠에서 옆으로 빠져나가 크게 과소평가한다.
        /// 실측 : 허드슨 북단에서 방위 198 deg 로 쏘면 8,418 m 만에 경계를 만나는데
        /// 실제 수로 길이는 17.6 km 다. 그래서 중심선을 따라 잰다.
        /// 띠 폴리곤이 아니면 직선 광선으로 물러난다.
        /// </summary>
        public float DistanceAlongChannel(Vector2 from, float headingDeg)
        {
            if (!TryGetStripCenterline(out Vector2[] cl) || cl.Length < 2)
                return DistanceToBoundaryAlong(from, headingDeg);

            float r = headingDeg * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Sin(r), Mathf.Cos(r));

            // from 을 중심선 꺾은선에 투영
            int seg = -1; float tt = 0f, bestD = float.MaxValue;
            for (int i = 0; i + 1 < cl.Length; i++)
            {
                Vector2 a = cl[i], ab = cl[i + 1] - cl[i];
                float len2 = ab.sqrMagnitude;
                float t = len2 < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(from - a, ab) / len2);
                float d = (a + ab * t - from).sqrMagnitude;
                if (d < bestD) { bestD = d; seg = i; tt = t; }
            }
            if (seg < 0) return 0f;

            Vector2 cur = Vector2.Lerp(cl[seg], cl[seg + 1], tt);
            bool forward = Vector2.Dot((cl[seg + 1] - cl[seg]).normalized, dir) >= 0f;

            float total;
            if (forward)
            {
                total = Vector2.Distance(cur, cl[seg + 1]);
                for (int i = seg + 1; i + 1 < cl.Length; i++) total += Vector2.Distance(cl[i], cl[i + 1]);
            }
            else
            {
                total = Vector2.Distance(cur, cl[seg]);
                for (int i = seg; i > 0; i--) total += Vector2.Distance(cl[i], cl[i - 1]);
            }
            return total;
        }

        /// <summary>
        /// PolygonBuilder.Strip 으로 만든 띠 폴리곤의 중심선을 되돌린다.
        /// Strip 은 right[0..n-1] 다음에 left[n-1..0] 을 넣으므로
        /// 마주보는 정점쌍의 중점이 곧 중심선이다.
        /// </summary>
        public bool TryGetStripCenterline(out Vector2[] centerline)
        {
            centerline = null;
            var v = pointsXZ;
            if (v == null || v.Length < 6 || (v.Length & 1) != 0) return false;
            int n = v.Length / 2;
            centerline = new Vector2[n];
            for (int i = 0; i < n; i++) centerline[i] = (v[i] + v[v.Length - 1 - i]) * 0.5f;
            return true;
        }

        static Vector2 ClosestOnSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float len2 = ab.sqrMagnitude;
            if (len2 < 1e-6f) return a;
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2);
            return a + ab * t;
        }

        static float DistancePointSegment(Vector2 p, Vector2 a, Vector2 b)
            => Vector2.Distance(p, ClosestOnSegment(p, a, b));
    }

    /// <summary>
    /// 시나리오 한 건. 게임 코드는 이 데이터만 읽는다.
    /// 1549 는 이 데이터를 손으로 채운 한 건일 뿐이며, 전용 분기는 어디에도 없다.
    /// </summary>
    [Serializable]
    public class ScenarioDefinition
    {
        public string displayName = "이름 없는 시나리오";
        [TextArea(2, 6)] public string notes;

        [Header("시작 상태")]
        [Tooltip("XZ 평면 위치 [m]. X = 동, Z = 북.")]
        public Vector2 startPositionXZ;
        public float startAltitudeM = 850f;
        public float startAirspeedMps = 113f;
        [Tooltip("진방위 [deg]. 0 = 북(+Z), 90 = 동(+X).")]
        public float startHeadingDeg;
        public float startPitchDeg;
        public float startRollDeg;
        [Tooltip("사건 발생 시각 (표시용). 예: 15:27:11")]
        public string startClockTime = "";

        [Header("고장")]
        public List<FailureEvent> failures = new List<FailureEvent>();

        [Header("지형 (판정 + 표시)")]
        public List<TerrainPolygon> polygons = new List<TerrainPolygon>();

        [Header("최종 접근")]
        [Tooltip("FAF 거리 [m]. 착륙 진입단에서 접근 방향으로 뒤로 이만큼 떨어진 점이 최종 접근점이다. " +
                 "규칙 : FSF ALAR Briefing Note 7.1 의 안정화 접근 게이트 1000 ft(304.8 m) x 그 시나리오 기체의 정적 최적 L/D, 10 m 반올림. " +
                 "시나리오 팩토리(HudsonScenario.FafDistanceM 5330 = 304.8 x 17.49, GimliScenario.FafDistanceM 5080 = 304.8 x 16.67)가 넣는다. " +
                 "이 기본값은 A320 값이다. (2026-09-15 이전 4630 m = 304.8 x 15.23 -> 2.5 NM 반올림, 옛 극선 파생값.) " +
                 "자기일관성 : atan(304/4630) = 3.7566 deg 로 실측 활공각 3.76 deg 와 일치하므로 " +
                 "주의 : atan(304/4630) 이 활공각 3.76 deg 와 같은 것은 D 를 그 비율로 정의했기 때문이며 " +
                 "증명이 아니다(순환논증). D 는 근거 있는 선택값일 뿐이므로 결과의 민감도를 따로 측정해야 한다. " +
                 "VMC 게이트 500 ft(2321 m)를 쓰지 않는 이유: 500 ft 완화의 근거는 그 고도까지 복행이 " +
                 "가능하다는 것인데 무동력에는 복행이 없다. 또 2321 m 는 25 deg 선회반경 1994 m 와 거의 같아 " +
                 "횡방향 오프셋을 회수할 여유가 없다.")]
        public float finalApproachFixDistanceM = 5330f;

        [Tooltip("최종 접근 요격각 [deg]. 활주로 연장 중심선을 이 각도로 가로질러 접근한다. " +
                 "기본 30 deg 근거: ICAO Doc 8168 (PANS-OPS) 및 FAA JO 7110.65 의 벡터링 규정이 " +
                 "최종 접근 코스 요격각을 30 deg 이내로 제한한다. 각이 작을수록 정렬은 쉽지만 " +
                 "횡방향 오프셋을 지우는 데 필요한 종방향 거리가 |cross|/tan(angle) 로 늘어난다.")]
        [Range(10f, 80f)] public float finalApproachInterceptAngleDeg = 30f;

        [Tooltip("중심선 포착 허용 횡방향 오차 [m]. 이 안에 들어오면 요격을 끝내고 활주로 방위로 정렬한다. " +
                 "활주로 폭(45 m)보다 넓게 잡는 이유는 이것이 접지 정밀도가 아니라 '정렬 시작' 판정이기 때문이다.")]
        public float centerlineCaptureToleranceM = 200f;

        [Header("기체")]
        [Tooltip("이 시나리오가 쓰는 기체. 비워 두면 A320. 기체 제원은 시나리오가 아니라 AircraftSpec 이 정한다. " +
                 "(접수 속도 touchdownSpeedMps 도 기체 속성이라 spec 으로 옮겼다.)")]
        public AircraftSpec aircraft;
        public AircraftSpec AircraftOrDefault => aircraft ?? (aircraft = A320Spec.Create());

        [Header("랜딩기어")]
        [Tooltip("시작 상태, 내림 명령의 결과, 작동 가용성, 공중 항력 옵션(기본 끔).")]
        public LandingGearData landingGear = new LandingGearData();

        [Header("기상")]
        public WeatherData weather = new WeatherData();
        public WindMode SelectedWind { get; set; }
        public Vector3 ActiveWindWorld => weather?.WindFor(SelectedWind) ?? Vector3.zero;
        internal Vector2 ActiveHorizontalWind => WindKinematics.Horizontal(ActiveWindWorld);
        internal ScenarioDefinition CopyForFlight() => (ScenarioDefinition)MemberwiseClone();

        [Header("비행 경고 가용 조건")]
        public FlightAlertConditions alertConditions = new FlightAlertConditions();

        [Header("표시 (판정에 관여하지 않음)")]
        public TerrainPalette palette = new TerrainPalette();

        /// <summary>이 폴리곤에 실제로 쓸 색.</summary>
        public Color ColorFor(TerrainPolygon p)
            => p.overrideColor ? p.color : palette.For(p.kind);

        /// <summary>이 후보지에 적용할 FAF 거리 [m]. 폴리곤 오버라이드가 있으면 그것을 쓴다.</summary>
        public float FafDistanceFor(TerrainPolygon site)
            => site != null && site.fafDistanceOverrideM > 0f
               ? site.fafDistanceOverrideM : finalApproachFixDistanceM;

        /// <summary>검증 비행 예산. 계획과 최종 접근 거리, 또는 더 긴 활공 거리까지
        /// 기체 제원의 접지 기준 속도로 비행할 시간을 준다.</summary>
        public float ApproachTimeLimitSec(TerrainPolygon site, float planLengthM, bool endsAtFaf,
                                         float referenceSpeedMps, float glideRangeM, float decisionDelaySec)
        {
            float finalLegM = endsAtFaf ? FafDistanceFor(site) : 0f;
            float budgetDistanceM = Mathf.Max(planLengthM + finalLegM, glideRangeM);
            // 속도 여유는 임의 배수가 아니라 기준 활공속도/접지 기준속도다.
            // 접지 속도는 시간 예산에 쓰는 보수적 기준이며 실제 수평속도의 하한은 아니다.
            float budgetSpeed = Mathf.Max(1f, Mathf.Min(referenceSpeedMps, AircraftOrDefault.touchdownSpeedMps));
            return Mathf.Max(0f, decisionDelaySec) + budgetDistanceM / budgetSpeed;
        }

        public Vector3 StartPositionWorld =>
            new Vector3(startPositionXZ.x, startAltitudeM, startPositionXZ.y);

        public Quaternion StartRotation =>
            Quaternion.Euler(-startPitchDeg, startHeadingDeg, -startRollDeg);

        /// <summary>진방위를 수평 단위벡터로. 0 = +Z(북).</summary>
        public static Vector3 HeadingToDir(float headingDeg)
        {
            float r = headingDeg * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(r), 0f, Mathf.Cos(r));
        }

        public Vector3 StartVelocityWorld
        {
            get
            {
                var velocity = StartAirVelocityWorld;
                Vector3 wind = ActiveWindWorld;
                return WindKinematics.Present(WindKinematics.Horizontal(wind)) ? velocity + wind : velocity;
            }
        }

        public Vector3 StartAirVelocityWorld
        {
            get
            {
                // 시작 자세의 기수 방향으로 대기속도를 준다.
                Vector3 fwd = StartRotation * Vector3.forward;
                return fwd.normalized * startAirspeedMps;
            }
        }

        /// <summary>집계 단위 이름. siteGroup 이 비었으면 표시 이름을 그대로 쓴다.</summary>
        public static string GroupOf(TerrainPolygon p)
            => string.IsNullOrEmpty(p.siteGroup) ? p.displayName : p.siteGroup;

        /// <summary>
        /// 착륙 후보를 '공항/착륙대 단위' 로 묶은 이름 목록. 폴리곤 순서를 따른다.
        ///
        /// 플레이어에게 의미 있는 단위는 폴리곤이 아니라 공항이다.
        /// 라과디아는 활주로가 둘이지만 조종사에게는 한 곳이다.
        /// 브리핑과 HUD 표가 반드시 같은 수를 말하도록 집계를 여기 하나로 모았다.
        /// (전에는 브리핑이 폴리곤 5개, 표가 그룹 3개를 세어 어긋났다.)
        /// </summary>
        public List<string> LandingGroupNames()
        {
            var names = new List<string>();
            foreach (var p in LandingSites)
            {
                string g = GroupOf(p);
                if (!names.Contains(g)) names.Add(g);
            }
            return names;
        }

        public IEnumerable<TerrainPolygon> LandingSites
        {
            get { foreach (var p in polygons) if (p.isLandingSite) yield return p; }
        }
    }

    /// <summary>인스펙터에서 편집·교체할 수 있게 하는 래퍼. 순수 데이터는 위 클래스가 전부다.</summary>
    [CreateAssetMenu(menuName = "Ditching/Scenario", fileName = "Scenario")]
    public class ScenarioAsset : ScriptableObject
    {
        public ScenarioDefinition definition = new ScenarioDefinition();
    }

    /// <summary>폴리곤 생성 편의 함수. 데이터 파일이 읽기 쉬운 형태로 값을 적을 수 있게 한다.</summary>
    public static class PolygonBuilder
    {
        /// <summary>중심선을 따라 좌우로 폭 width/2 씩 벌린 띠 폴리곤.</summary>
        public static Vector2[] Strip(Vector2[] centerline, float width)
        {
            int n = centerline.Length;
            var left = new Vector2[n];
            var right = new Vector2[n];
            float h = width * 0.5f;

            for (int i = 0; i < n; i++)
            {
                Vector2 dir;
                if (i == 0) dir = (centerline[1] - centerline[0]).normalized;
                else if (i == n - 1) dir = (centerline[n - 1] - centerline[n - 2]).normalized;
                else dir = (centerline[i + 1] - centerline[i - 1]).normalized;
                Vector2 nrm = new Vector2(-dir.y, dir.x);   // 좌측 법선
                left[i] = centerline[i] + nrm * h;
                right[i] = centerline[i] - nrm * h;
            }

            var poly = new Vector2[n * 2];
            for (int i = 0; i < n; i++) poly[i] = right[i];
            for (int i = 0; i < n; i++) poly[n + i] = left[n - 1 - i];
            return poly;
        }

        /// <summary>축 정렬 사각형. minXZ ~ maxXZ.</summary>
        public static Vector2[] Box(Vector2 minXZ, Vector2 maxXZ)
        {
            return new[]
            {
                new Vector2(minXZ.x, minXZ.y),
                new Vector2(maxXZ.x, minXZ.y),
                new Vector2(maxXZ.x, maxXZ.y),
                new Vector2(minXZ.x, maxXZ.y)
            };
        }

        /// <summary>중심·진방위·길이·폭으로 정의한 사각형(활주로).</summary>
        public static Vector2[] Rect(Vector2 center, float headingDeg, float length, float width)
        {
            float r = headingDeg * Mathf.Deg2Rad;
            Vector2 d = new Vector2(Mathf.Sin(r), Mathf.Cos(r));   // 활주로 방향
            Vector2 n = new Vector2(d.y, -d.x);                     // 수직
            float hl = length * 0.5f, hw = width * 0.5f;
            return new[]
            {
                center - d * hl - n * hw,
                center + d * hl - n * hw,
                center + d * hl + n * hw,
                center - d * hl + n * hw
            };
        }
    }
}
