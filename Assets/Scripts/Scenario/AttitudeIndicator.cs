using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 표준 자세계(artificial horizon).
    ///
    /// 형태는 실제 계기를 따른다. 새로 발명하지 않았다:
    ///   - 원형 계기 안에 하늘/땅을 가르는 수평선
    ///   - 수평선이 롤에 따라 회전하고 피치에 따라 위아래로 움직인다
    ///   - 중앙에 고정된 기체 심볼
    ///   - 10도 간격 피치 사다리 (숫자 표기)
    ///   - 상단 롤 눈금(10/20/30/45/60)과 현재 뱅크를 가리키는 삼각형 포인터
    ///
    /// 그리기는 IMGUI 하나로만 한다. 경로를 둘로 나누지 않는다.
    ///
    /// 기하는 전부 Geometry 구조체가 계산하고 그리기는 그 값만 소비한다.
    /// 검증 T36 이 이 구조체를 삼각함수로 독립 검산한다.
    ///
    /// 부호 규약 (DitchingAircraft 와 일치):
    ///   pitchDeg > 0 = 기수 상승   -> 수평선이 화면에서 아래로 내려간다
    ///   rollDeg  > 0 = 우측 뱅크   -> 수평선 오른쪽 끝이 위로 올라간다
    /// 화면 좌표는 GUI 규약 (x 오른쪽, y 아래).
    /// </summary>
    public class AttitudeIndicator : MonoBehaviour
    {
        public DitchingAircraft aircraft;

        [Header("배치")]
        [Tooltip("계기 반지름 [px].")]
        // 기본 80 px 의 근거 : 피치 사다리 숫자가 계기 안에 들어가야 한다.
        //   사다리 반폭 hw = 0.42 R, 숫자 라벨은 사다리 끝에서 바깥으로 32 px 에 놓인다.
        //   라벨 왼쪽 끝이 계기 안에 있으려면  R - 0.42R - 32 >= 0  ->  R >= 55.2 px.
        //   세로도 확인 : 20 deg 눈금이 중심에서 20 x 3.2 = 64 px, 라벨 반높이 9 px
        //   -> 73 px < 80 px 이므로 들어간다.
        //   글꼴은 11 px 고정이라 가독성은 R 이 아니라 글꼴이 정한다. R 은 자리만 내주면 된다.
        //   55.2 px 하한에 45 % 여유를 둔 80 px 를 기본값으로 잡았다.
        public float radiusPx = 80f;
        [Tooltip("화면 우하단 모서리에서 띄울 여백 [px]. x = 오른쪽 가장자리, y = 아래 가장자리.")]
        public Vector2 anchorOffsetPx = new Vector2(24f, 24f);
        [Tooltip("피치 1도당 화면 픽셀. 사다리 간격을 정한다.")]
        public float pixelsPerDegree = 3.2f;

        [Header("색")]
        public Color skyColor = new Color(0.20f, 0.48f, 0.80f);
        public Color groundColor = new Color(0.45f, 0.30f, 0.13f);
        public Color horizonLineColor = Color.white;
        public Color ladderColor = new Color(0.95f, 0.95f, 0.95f);
        public Color symbolColor = new Color(1f, 0.85f, 0.10f);
        public Color bezelColor = new Color(0.08f, 0.09f, 0.11f);
        public Color rollScaleColor = new Color(0.95f, 0.95f, 0.95f);
        public Color pointerColor = new Color(1f, 0.85f, 0.10f);

        [Header("표시")]
        [Tooltip("피치 사다리 눈금 간격 [deg].")]
        public float ladderStepDeg = 10f;
        [Tooltip("사다리 가로 길이 (반지름 대비).")]
        public float ladderHalfWidthFrac = 0.42f;
        [Tooltip("숫자 라벨을 그릴 것인가.")]
        public bool showLabels = true;

        /// <summary>롤 눈금이 찍히는 각도들 [deg]. 표준 계기를 따른다.</summary>
        public static readonly float[] RollTicksDeg = { 10f, 20f, 30f, 45f, 60f };

        /// <summary>진단용 : OnGUI Repaint 에서 계기를 실제로 그린 횟수.</summary>
        public int DrawCalls { get; private set; }

        // =====================================================================
        // 기하 — 그리기와 검증이 공유하는 단일 출처
        // =====================================================================
        public struct Geometry
        {
            public Vector2 center;
            public float radiusPx;
            public float pixelsPerDegree;
            public float pitchDeg, rollDeg;

            /// <summary>GUI 회전에 넘길 각도 [deg]. GUI 는 시계방향이 양수다.</summary>
            public float horizonRotationDeg;
            /// <summary>수평선 방향 단위벡터 (GUI 좌표).</summary>
            public Vector2 horizonDir;
            /// <summary>수평선이 계기 중심 수직선과 만나는 점.</summary>
            public Vector2 horizonMid;
            /// <summary>수평선에 수직인 '아래' 방향 단위벡터.</summary>
            public Vector2 downDir;

            public Vector2 rollPointer;

            /// <summary>피치 사다리 눈금 psi 도의 중심점.</summary>
            public Vector2 RungCenter(float rungDeg)
                => center + downDir * ((pitchDeg - rungDeg) * pixelsPerDegree);

            /// <summary>상단 롤 눈금 tau 도의 위치. tau 부호는 우측(+)/좌측(-).</summary>
            public Vector2 RollTick(float tauDeg, float radiusFrac = 1f)
            {
                float r = tauDeg * Mathf.Deg2Rad;
                return center + new Vector2(Mathf.Sin(r), -Mathf.Cos(r)) * (radiusPx * radiusFrac);
            }

            /// <summary>중심에서 수평선까지의 부호 있는 거리. 양수면 수평선이 중심보다 아래.</summary>
            public float HorizonOffsetPx => pitchDeg * pixelsPerDegree;
        }

        /// <summary>
        /// 계기 기하를 계산한다. 순수 함수 — 기체도 GUI 상태도 필요 없다.
        ///
        ///   수평선 방향 = (cos phi, -sin phi)      우측 뱅크에서 오른쪽 끝이 올라간다
        ///   아래 방향   = (sin phi,  cos phi)      수평선에 수직
        ///   수평선 중점 = center + (theta * px/deg) * 아래방향
        /// </summary>
        public static Geometry ComputeGeometry(float pitchDeg, float rollDeg,
                                               Vector2 center, float radiusPx, float pixelsPerDegree)
        {
            float phi = rollDeg * Mathf.Deg2Rad;
            var g = new Geometry
            {
                center = center,
                radiusPx = radiusPx,
                pixelsPerDegree = pixelsPerDegree,
                pitchDeg = pitchDeg,
                rollDeg = rollDeg,
                horizonRotationDeg = -rollDeg,
                horizonDir = new Vector2(Mathf.Cos(phi), -Mathf.Sin(phi)),
                downDir = new Vector2(Mathf.Sin(phi), Mathf.Cos(phi)),
            };
            g.horizonMid = center + g.downDir * (pitchDeg * pixelsPerDegree);
            g.rollPointer = g.RollTick(rollDeg, 0.86f);
            return g;
        }

        public Geometry CurrentGeometry() => GeometryFor(Screen.width, Screen.height);

        public Geometry GeometryFor(int screenW, int screenH)
        {
            float p = aircraft != null ? aircraft.PitchDeg() : 0f;
            float r = aircraft != null ? aircraft.RollDeg() : 0f;
            return ComputeGeometry(p, r, CenterFor(screenW, screenH), radiusPx, pixelsPerDegree);
        }

        /// <summary>
        /// 계기 중심. 화면 우하단 모서리 기준이다.
        ///
        /// 하단 중앙은 브리핑 패널과 겹쳐 글자를 가렸다. 나머지 모서리는 이미 쓰이고 있다 —
        /// 좌상단 비행 HUD, 우상단 시나리오 HUD, 좌하단 조작키 목록. 우하단이 유일하게 비어 있다.
        /// 겹치지 않는지는 검증 T38 이 픽셀로 확인한다.
        /// </summary>
        public Vector2 CenterFor(int screenW, int screenH)
            => new Vector2(screenW - anchorOffsetPx.x - radiusPx,
                           screenH - anchorOffsetPx.y - radiusPx);

        public Vector2 ScreenCenter() => CenterFor(Screen.width, Screen.height);

        // =====================================================================
        // 그리기 (IMGUI 단일 경로)
        // =====================================================================
        Texture2D white, ring;
        GUIStyle numStyle, readStyle;

        void EnsureAssets()
        {
            if (white == null)
            {
                white = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
                white.SetPixel(0, 0, Color.white);
                white.Apply();
            }
            if (ring == null) ring = BuildRingMask(256);
            if (numStyle == null)
            {
                numStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, alignment = TextAnchor.MiddleCenter };
                readStyle = new GUIStyle(GUI.skin.label) { fontSize = 13, alignment = TextAnchor.MiddleCenter };
                readStyle.normal.textColor = Color.white;
            }
        }

        /// <summary>원 바깥은 불투명, 안쪽은 투명. 사각 클립의 모서리를 잘라 원형으로 만든다.</summary>
        static Texture2D BuildRingMask(int size)
        {
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false)
            { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            float c = (size - 1) * 0.5f, rad = c - 0.5f;
            var px = new Color[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    px[y * size + x] = new Color(1f, 1f, 1f, Mathf.Clamp01((d - rad) / 1.5f + 0.5f));
                }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        void Fill(Rect r, Color c)
        {
            var prev = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, white);
            GUI.color = prev;
        }

        void Line(Vector2 a, Vector2 b, Color col, float width)
        {
            Vector2 d = b - a;
            float len = d.magnitude;
            if (len < 0.01f) return;
            Matrix4x4 saved = GUI.matrix;
            GUIUtility.RotateAroundPivot(Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg, a);
            Fill(new Rect(a.x, a.y - width * 0.5f, len, width), col);
            GUI.matrix = saved;
        }

        void OnGUI()
        {
            if (aircraft == null || aircraft.Rb == null) return;
            EnsureAssets();

            var g = CurrentGeometry();
            float R = g.radiusPx;
            var box = new Rect(g.center.x - R, g.center.y - R, R * 2f, R * 2f);

            // --- 계기 내부 : 사각 클립 안에서 회전·이동, 그 뒤 원형 마스크로 모서리 제거 ---
            GUI.BeginGroup(box);
            {
                Vector2 c = new Vector2(R, R);                  // 그룹 로컬 중심
                Matrix4x4 saved = GUI.matrix;
                GUIUtility.RotateAroundPivot(g.horizonRotationDeg, c);

                float hy = c.y + g.HorizonOffsetPx;
                float span = R * 3f;

                Fill(new Rect(c.x - span, hy - span * 2f, span * 2f, span * 2f), skyColor);
                Fill(new Rect(c.x - span, hy, span * 2f, span * 2f), groundColor);
                Fill(new Rect(c.x - span, hy - 1f, span * 2f, 2f), horizonLineColor);

                float hw = R * ladderHalfWidthFrac;
                float step = Mathf.Max(1f, ladderStepDeg);
                for (float psi = -90f; psi <= 90f + 0.01f; psi += step)
                {
                    if (Mathf.Abs(psi) < 0.01f) continue;        // 0도는 수평선이 대신한다
                    float y = c.y + (g.pitchDeg - psi) * g.pixelsPerDegree;
                    if (y < 4f || y > R * 2f - 4f) continue;
                    float w = (Mathf.Abs(psi) % (step * 2f) < 0.01f) ? hw : hw * 0.55f;
                    Fill(new Rect(c.x - w, y - 1f, w * 2f, 2f), ladderColor);
                    if (showLabels && Mathf.Abs(psi) % (step * 2f) < 0.01f)
                    {
                        numStyle.normal.textColor = ladderColor;
                        string s = Mathf.RoundToInt(psi).ToString();
                        GUI.Label(new Rect(c.x - w - 32f, y - 9f, 30f, 18f), s, numStyle);
                        GUI.Label(new Rect(c.x + w + 2f, y - 9f, 30f, 18f), s, numStyle);
                    }
                }

                GUI.matrix = saved;
            }
            GUI.EndGroup();

            // 원형 마스크 (베젤 색으로 모서리를 덮는다)
            var pc = GUI.color;
            GUI.color = bezelColor;
            GUI.DrawTexture(box, ring);
            GUI.color = pc;

            // --- 롤 눈금 (고정) ---
            foreach (float t in RollTicksDeg)
                foreach (float s in new[] { -1f, 1f })
                {
                    float inner = (Mathf.Approximately(t, 30f) || Mathf.Approximately(t, 60f)) ? 0.86f : 0.90f;
                    Line(g.RollTick(t * s, 1.0f), g.RollTick(t * s, inner), rollScaleColor, 2f);
                }
            Line(g.RollTick(0f, 1.0f), g.RollTick(0f, 0.84f), rollScaleColor, 3f);

            // --- 롤 포인터 (삼각형, 가로줄 쌓기로 근사) ---
            {
                Vector2 tip = g.rollPointer;
                Matrix4x4 saved = GUI.matrix;
                GUIUtility.RotateAroundPivot(g.rollDeg, tip);
                for (int i = 0; i < 12; i++)
                {
                    float w = 13f * (i / 12f);
                    Fill(new Rect(tip.x - w * 0.5f, tip.y + i, Mathf.Max(1f, w), 1f), pointerColor);
                }
                GUI.matrix = saved;
            }

            // --- 고정 기체 심볼 ---
            float sw = R * 0.34f;
            Fill(new Rect(g.center.x - sw - 10f, g.center.y - 2f, sw, 4f), symbolColor);
            Fill(new Rect(g.center.x + 10f, g.center.y - 2f, sw, 4f), symbolColor);
            Fill(new Rect(g.center.x - 3f, g.center.y - 3f, 6f, 6f), symbolColor);

            // --- 수치 ---
            if (showLabels)
                GUI.Label(new Rect(g.center.x - 90f, g.center.y + R + 6f, 180f, 18f),
                    $"피치 {g.pitchDeg,6:F1}°    뱅크 {g.rollDeg,6:F1}°", readStyle);

            if (Event.current != null && Event.current.type == EventType.Repaint) DrawCalls++;
        }
    }
}
