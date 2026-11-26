using UnityEngine;

namespace Ditching
{
    /// <summary>OnGUI 텍스트만. UI 에셋 없음.</summary>
    public class DitchingHud : MonoBehaviour
    {
        public DitchingAircraft aircraft;
        [Tooltip("하단 조작키 안내를 이 HUD 가 그릴 것인가. " +
                 "시나리오 씬은 ScenarioHud 가 그 씬의 실제 바인딩으로 그리므로 여기서는 끈다 " +
                 "(T 자동테스트는 착수 씬에만 있다).")]
        public bool showKeyHints = true;
        GUIStyle style, bigStyle;

        void Awake() { if (aircraft == null) aircraft = GetComponent<DitchingAircraft>(); }

        /// <summary>
        /// 활공비 표시 문자열. 상한은 이 기체의 최적 활공비 L/D_best 다.
        ///
        /// 근거 : 어떤 활공도 L/D_best 를 '지속' 할 수 없다. 그보다 큰 순간값은
        /// 속도(운동에너지)를 고도 대신 쓰고 있는 과도 상태이며, 곧 되갚아야 한다.
        /// 그래서 넘어가면 자르되, 잘렸다는 것을 '+' 로 드러낸다 (예: "15.2+ : 1").
        /// 값을 조용히 자르면 플레이어가 지속 가능한 성능으로 오해한다.
        ///
        /// 상승 중(고도가 늘어 활공비가 음수)이면 숫자 대신 '상승' 을 쓴다.
        /// </summary>
        public static string GlideRatioText(float ratio, float capLD)
        {
            if (float.IsNaN(ratio)) return string.Format("{0,8} : 1", "--");
            if (ratio < 0f) return string.Format("{0,8} : 1", "상승");
            if (float.IsInfinity(ratio) || ratio > capLD)
                return string.Format("{0,7:F1}+ : 1", capLD);
            return string.Format("{0,8:F1} : 1", ratio);
        }

        void OnGUI()
        {
            if (aircraft == null || aircraft.Rb == null) return;

            if (style == null)
            {
                style = new GUIStyle(GUI.skin.label) { fontSize = 16, richText = false };
                style.normal.textColor = Color.white;
                bigStyle = new GUIStyle(style) { fontSize = 20, fontStyle = FontStyle.Bold };
            }

            Vector3 v = aircraft.Rb.linearVelocity;
            float tas = aircraft.Airspeed;
            float kt = tas * 1.94384f;
            float ft = aircraft.Altitude * 3.28084f;
            float fpm = -v.y * 196.850394f;

            GUI.Box(new Rect(8, 8, 360, 234), GUIContent.none);
            float y = 14f;
            string speedLine = aircraft.HasAmbientWind
                ? $"대기 {kt:F1} kt   대지 {aircraft.GroundSpeed * 1.94384f:F1} kt"
                : string.Format("대기속도   {0,8:F1} kt   ({1:F1} m/s)", kt, tas);
            GUI.Label(new Rect(16, y, 320, 22), speedLine, style); y += 22;
            GUI.Label(new Rect(16, y, 320, 22), string.Format("고도       {0,8:F0} ft   ({1:F1} m)", ft, aircraft.Altitude), style); y += 22;
            GUI.Label(new Rect(16, y, 320, 22), string.Format("강하율     {0,8:F0} ft/min", fpm), style); y += 22;
            GUI.Label(new Rect(16, y, 320, 22), string.Format("피치       {0,8:F1} deg", aircraft.PitchDeg()), style); y += 22;
            GUI.Label(new Rect(16, y, 320, 22), string.Format("롤         {0,8:F1} deg", aircraft.RollDeg()), style); y += 22;
            // 활공비는 표시 상한을 건다. 푸고이드 상승 국면에서 3초 창의 고도 손실이 0 에
            // 가까워지면 거리/손실 이 발산해 3530 : 1 같은 값이 나온다(실측).
            // 활공 도달원에는 이미 같은 이유로 상한을 걸어 두었는데 숫자에는 없었다.
            float ldCap = aircraft.BestGlideLD;
            if (aircraft.HasAmbientWind)
            {
                var vAir = aircraft.AirVelocityWorld;
                float horizontalAir = new Vector2(vAir.x, vAir.z).magnitude;
                if (horizontalAir > 0f) ldCap *= aircraft.GroundSpeed / horizontalAir;
            }
            string ratioLabel = aircraft.HasAmbientWind ? "지상활공비 " : "활공비     ";
            GUI.Label(new Rect(16, y, 320, 22), ratioLabel + GlideRatioText(aircraft.CurrentGlideRatio, ldCap), style); y += 22;
            GUI.Label(new Rect(16, y, 320, 22), "3초평균    " + GlideRatioText(aircraft.AverageGlideRatio3s, ldCap), style); y += 22;
            GUI.Label(new Rect(16, y, 320, 22), string.Format("물리스텝   {0,8:F0} Hz{1}", aircraft.StepHz, aircraft.LastSlamScale < 0.999f ? "  [슬래밍 상한]" : ""), style); y += 22;

            // 현재 고도/질량에서의 최적 활공속도와 현재 속도와의 편차
            float vBest = aircraft.BestGlideSpeed();
            float dv = tas - vBest;
            string cue = Mathf.Abs(dv) < 1.5f ? "적정" : (dv > 0f ? "빠름" : "느림");
            GUI.Label(new Rect(16, y, 350, 22),
                string.Format("최적속도   {0,8:F1} kt   ({1:F1} m/s)", vBest * 1.94384f, vBest), style); y += 22;
            GUI.Label(new Rect(16, y, 350, 22),
                string.Format("           {0} {1:+0.0;-0.0;0.0} m/s   최적 L/D {2:F2}", cue, dv, aircraft.BestGlideLD), style);

            if (aircraft.HasTouched)
            {
                string[] lines = aircraft.ResultReport().Split('\n');
                float h = 22f * lines.Length + 16f;
                GUI.Box(new Rect(8, 210, 560, h), GUIContent.none);
                float ry = 216f;
                for (int i = 0; i < lines.Length; i++)
                {
                    GUI.Label(new Rect(16, ry, 560, 22), lines[i], i == 0 ? bigStyle : style);
                    ry += 22f;
                }
                if (!aircraft.HasStopped)
                    GUI.Label(new Rect(16, ry, 560, 22), "(감속 중... 5 m/s 미만에서 확정)", style);
            }

            if (showKeyHints)
                GUI.Label(new Rect(8, Screen.height - 26, 700, 22),
                    "W 기수↓   S 기수↑   A/D 선회   Q/E 요   R 리셋   T 자동테스트", style);
        }
    }
}
