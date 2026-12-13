using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 기존 DitchingHud 는 그대로 두고 오른쪽에 시나리오 정보를 더한다.
    /// OnGUI 텍스트만. UI 에셋 없음.
    /// </summary>
    public class ScenarioHud : MonoBehaviour
    {
        public DitchingAircraft aircraft;
        public TerrainField terrain;
        public LandingJudge judge;
        [Tooltip("Dubins 여유 계산기. 없으면 표에 '계산중' 만 나온다.")]
        public DubinsMarginTracker margins;
        public ScenarioFlightAlerts flightAlerts;
        public Texture2D overviewMap;
        internal ScenarioRunner runner;

        [Header("지연 예산 (브리핑·결과 화면 전용, 상시 HUD 아님)")]
        [Tooltip("완벽하게 조종했을 때의 기하학적 상한. 검증 T25 실측값이며 " +
                 "조종 기량이나 자동조종 성능이 아니다. 상시 표시하면 " +
                 "'남은 시간' 카운트다운으로 오해되므로 브리핑/결과 화면에만 쓴다.")]
        public bool showDelayBudgetOnResult = true;

        [Header("조작키 안내")]
        [Tooltip("시작 후 이 시간 동안은 화면 가운데에 크게 띄운다. 그 뒤에는 하단에 상시 표시.")]
        public float keyHintBigSeconds = 8f;
        [Tooltip("큰 안내가 사라지기 시작하는 데 걸리는 시간 [s].")]
        public float keyHintFadeSeconds = 1.5f;

        // 실제 바인딩과 일치해야 한다.
        //   W/S, A/D, Q/E : PilotInput.Update()
        //   R, P          : ScenarioRunner.LateUpdate()
        // T(자동테스트)는 SceneBootstrap 에만 있고 시나리오 씬에는 없으므로 넣지 않는다.
        const string KeyLine = "W 기수↓   S 기수↑   A/D 선회   Q/E 요   G 기어   F 플랩   R 리셋   휠 줌   우클릭+드래그 시점";

        GUIStyle style, warn, big, hint, hintBig, alertWarning, alertCaution, alertStatus, alertList;
        GUIStyle windLabel, windSpeed, mapLabel;
        readonly Dictionary<string, Vector2> overviewSites = new Dictionary<string, Vector2>();

        void Start()
        {
            if (overviewMap == null || terrain?.Scenery == null) return;
            foreach (var site in terrain.Definition.LandingSites)
                overviewSites.TryAdd(ScenarioDefinition.GroupOf(site), site.Centroid());
        }

        void EnsureStyles()
        {
            if (style != null) return;
            style = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            style.normal.textColor = Color.white;
            warn = new GUIStyle(style);
            warn.normal.textColor = new Color(1f, 0.45f, 0.35f);
            big = new GUIStyle(style) { fontSize = 20, fontStyle = FontStyle.Bold };
            hint = new GUIStyle(style) { fontSize = 17 };
            hint.normal.textColor = new Color(0.92f, 0.96f, 1f);
            hintBig = new GUIStyle(GUI.skin.label)
            { fontSize = 30, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            alertWarning = new GUIStyle(big);
            alertWarning.normal.textColor = warn.normal.textColor;
            alertCaution = new GUIStyle(big);
            alertStatus = new GUIStyle(style) { alignment = TextAnchor.MiddleRight };
            alertList = new GUIStyle(style) { wordWrap = true };
            windLabel = new GUIStyle(style) { fontSize = 14, alignment = TextAnchor.MiddleCenter };
            windSpeed = new GUIStyle(big) { alignment = TextAnchor.MiddleCenter };
            mapLabel = new GUIStyle(windLabel) { fontSize = 12 };
        }

        /// <summary>명령과 실제 상태가 같으면 "UP"/"DOWN" 만 보인다. 다를 때와 항력 옵션을 켠 때만 덧붙인다.</summary>
        static string GearText(DitchingAircraft ac)
        {
            bool allUp = ac.GearState.IsAll(GearLegState.UpLocked);
            string text = ac.GearCommandDown ? "DOWN" : "UP";
            if (!(ac.GearCommandDown ? ac.GearDownAndLocked : allUp))
                text += allUp ? "(실제 UP)" : ac.GearDownAndLocked ? "(실제 DOWN)" : "(일부 미잠금)";
            if (ac.airborneGearDrag && !allUp)
                text += ac.GearDragDataMissing ? "·항력 자료 없음" : "·항력 추정";
            return text;
        }

        void OnGUI()
        {
            if (aircraft == null || aircraft.Rb == null || terrain == null || terrain.Definition == null) return;
            EnsureStyles();

            var def = terrain.Definition;
            Vector3 pos = aircraft.Rb.worldCenterOfMass;
            float alt = aircraft.Altitude;
            float bestLD = aircraft.BestGlideLD;

            float x = Screen.width - 430f;
            GUI.Box(new Rect(x - 8f, 8f, 424f, 150f), GUIContent.none);
            float y = 14f;
            GUI.Label(new Rect(x, y, 420f, 24), def.displayName, big);
            y += 26;
            // 도달반경은 에너지 고도 기준이다 (GlideRing 과 같은 식). 기하 고도를 쓰면
            // 푸고이드 상승 중 반경이 커지는데 실제 도달 능력은 줄고 있다.
            float reach = GlideRing.BestGlideReachEnergy(aircraft);
            GUI.Label(new Rect(x, y, 420, 22),
                string.Format(aircraft.HasAmbientWind
                    ? "최적 L/D {0:F2}   공기 기준 {1:F2} km   경과 {2:F0} s"
                    : "최적 L/D {0:F2}   도달반경 {1:F2} km (에너지)   경과 {2:F0} s",
                    bestLD, reach / 1000f, aircraft.SimTime), style); y += 24;

            // 후보지 표는 Dubins 여유 기준이다.
            //
            // 이전의 '필요 L/D' 는 목표를 이미 향하고 있다고 가정해 선회 비용을 빼먹었다.
            // 실측 : 라과디아까지 직선거리로는 여유가 있어 보이지만, 선회를 포함한
            // Dubins 최단 경로로 계산하면 04/22 는 -492 m 로 도달 불가다.
            //
            // 표기 규칙 :
            //   음수 -> "불가" 로 단정한다. Dubins 는 최단 경로이므로
            //           음수는 기량과 무관하게 참인 강한 결론이다.
            //   양수 -> "도달 가능" 이라고 쓰지 않는다. 도달은 되지만 착륙대 안에
            //           세울 수 있는지는 이 모델이 말하지 않는다(잉여 고도 소진 문제).
            //           그래서 "도달권" 이라고만 쓰고 여유 수치를 함께 보인다.
            GUI.Label(new Rect(x, y, 420, 22),
                string.Format("{0,-14} {1,9} {2,9} {3,7}", "착륙 후보지", "거리", "Dubins여유", "판정"), style);
            y += 22;

            if (margins != null && margins.HasData)
            {
                foreach (var g in margins.Groups)
                {
                    if (!margins.GroupMargin.ContainsKey(g)) continue;
                    float m = margins.GroupMargin[g];
                    float d = GroupDistance(def, pos, g);
                    bool impossible = m < 0f;
                    GUI.Label(new Rect(x, y, 420, 22),
                        string.Format("{0,-14} {1,7:F2} km {2,8} m {3,7}",
                            g, d / 1000f, $"{m:+0;-0}", impossible ? "불가" : "도달권"),
                        impossible ? warn : style);
                    y += 22;
                }
            }
            else
            {
                foreach (var site in def.LandingSites)
                {
                    float d = TerrainField.DistanceToSite(pos, site);
                    GUI.Label(new Rect(x, y, 420, 22),
                        string.Format("{0,-14} {1,7:F2} km {2,8} {3,7}",
                            site.displayName, d / 1000f, "계산중", "-"), style);
                    y += 22;
                }
            }

            // 현재 기체 바로 아래의 지형
            var below = new Vector3(pos.x, 0f, pos.z);
            var kind = terrain.Classify(below, out string belowName);
            GUI.Label(new Rect(x, y, 420, 22), $"판정 지형 · {belowName} ({KindName(kind)})", style);
            if (flightAlerts != null && !aircraft.HasTouched) DrawFlightAlerts(x, y + 24f, def.palette);

            DrawWindIndicator(def);
            DrawKeyHints();
            DrawOverviewMap(def, pos);

            if (judge != null && judge.Resolved) DrawResult(def);
        }

        void DrawOverviewMap(ScenarioDefinition def, Vector3 position)
        {
            var scenery = terrain.Scenery;
            if (overviewMap == null || scenery == null || aircraft.HasTouched) return;
            float size = OverviewSize();
            var panel = new Rect(8f, Screen.height - 42f - size, size, size);
            GUI.Box(panel, GUIContent.none);
            var map = new Rect(panel.x + 4f, panel.y + 4f, size - 8f, size - 8f);
            GUI.DrawTexture(map, overviewMap);

            Vector2 Pixel(Vector2 xz)
            {
                Vector2 uv = scenery.MapUV(xz);
                return new Vector2(map.x + uv.x * map.width, map.yMax - uv.y * map.height);
            }

            GUI.Label(new Rect(map.xMax - 21f, map.y, 20f, 19f), "N", mapLabel);
            foreach (var site in overviewSites)
            {
                Vector2 point = Pixel(site.Value);
                float labelWidth = mapLabel.CalcSize(new GUIContent(site.Key)).x;
                float labelX = Mathf.Clamp(point.x - labelWidth * 0.5f, map.x, map.xMax - labelWidth);
                GUI.Label(new Rect(labelX, point.y + 1f, labelWidth, 19f), site.Key, mapLabel);
                Color previous = GUI.color;
                GUI.color *= def.palette.outline;
                GUI.DrawTexture(new Rect(point.x - 2f, point.y - 2f, 4f, 4f), Texture2D.whiteTexture);
                GUI.color = previous;
            }

            var xz = new Vector2(position.x, position.z);
            if (xz.x < scenery.mapMin.x || xz.x > scenery.mapMax.x || xz.y < scenery.mapMin.y || xz.y > scenery.mapMax.y)
                return;
            Vector3 forward = aircraft.transform.forward;
            DrawArrow(Pixel(xz), Mathf.Atan2(forward.x, forward.z) * Mathf.Rad2Deg, 15f, def.palette.groundMarker);
        }

        static float OverviewSize() => Mathf.Clamp(Screen.height * 0.35f, 104f,
            Mathf.Clamp(Screen.height - 292f, 104f, 220f));

        void DrawWindIndicator(ScenarioDefinition def)
        {
            const float width = 112f;
            float y = Screen.width >= 1000 ? 8f : 256f;
            var panel = new Rect((Screen.width - width) * 0.5f, y, width, 68f);
            GUI.Box(panel, GUIContent.none);

            Vector3 wind = aircraft.AmbientWindWorld;
            var horizontalWind = new Vector2(wind.x, wind.z);
            bool windy = horizontalWind.sqrMagnitude > 0f;
            string label = windy ? "바람" : "무풍";
            if (def.weather.HasWind(WindMode.Primary)) label = "B · " + label;
            GUI.Label(new Rect(panel.x, y + 1f, width, 20f), label, windLabel);
            if (windy)
            {
                float heading = Mathf.Atan2(aircraft.transform.forward.x, aircraft.transform.forward.z);
                float bearing = Mathf.Atan2(wind.x, wind.z);
                // 화살촉은 공기가 불어가는 방향이다. 기수 방위를 화면 위쪽으로 둔다.
                DrawArrow(new Vector2(panel.center.x, y + 32f), (bearing - heading) * Mathf.Rad2Deg,
                    25f, def.palette.groundMarker);
            }
            float knots = horizontalWind.magnitude * (3600f / 1852f);
            GUI.Label(new Rect(panel.x, y + 45f, width, 22f), $"{knots:0.#} kt", windSpeed);
        }

        static void DrawArrow(Vector2 center, float clockwiseDeg, float length, Color color)
        {
            if (Event.current.type != EventType.Repaint) return;
            Matrix4x4 savedMatrix = GUI.matrix;
            Color savedColor = GUI.color;
            GUI.color *= color;

            float radians = clockwiseDeg * Mathf.Deg2Rad;
            var forward = new Vector2(Mathf.Sin(radians), -Mathf.Cos(radians));
            var side = new Vector2(-forward.y, forward.x);
            Vector2 tip = center + forward * (length * 0.5f);
            Vector2 barb = tip - forward * (length * 0.4f);
            Stroke(center - forward * (length * 0.5f), tip);
            Stroke(tip, barb + side * (length * 0.28f));
            Stroke(tip, barb - side * (length * 0.28f));
            GUI.color = savedColor;

            void Stroke(Vector2 start, Vector2 end)
            {
                Vector2 delta = end - start;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg, start);
                GUI.DrawTexture(new Rect(start.x, start.y - 1.5f, delta.magnitude, 3f), Texture2D.whiteTexture);
                GUI.matrix = savedMatrix;
            }
        }

        void DrawFlightAlerts(float x, float y, TerrainPalette palette)
        {
            const float width = 410f;
            const float labelWidth = 86f;
            const float listWidth = width - labelWidth;
            const float baseHeight = 55f;
            var state = flightAlerts.State;
            var playing = flightAlerts.PlayingAlert;
            var primary = playing != FlightAlert.None ? playing : state.Selected;
            int primaryFeet = playing != FlightAlert.None ? flightAlerts.PlayingCalloutFeet : state.CalloutFeet;
            var otherAlerts = state.Active;
            if (primary != FlightAlert.AltitudeCallout || primaryFeet == state.CalloutFeet)
                otherAlerts &= ~primary;

            var list = new StringBuilder();
            var listContent = new GUIContent();
            string line = "";
            for (var next = FlightAlertLogic.HighestPriority(otherAlerts); next != FlightAlert.None;
                 next = FlightAlertLogic.HighestPriority(otherAlerts))
            {
                string label = AlertText(next, state.CalloutFeet, state.StickShaker);
                listContent.text = line.Length == 0 ? label : line + " · " + label;
                if (line.Length > 0 && style.CalcSize(listContent).x > listWidth)
                {
                    list.AppendLine(line);
                    line = label;
                }
                else line = listContent.text;
                otherAlerts &= ~next;
            }
            listContent.text = list.Append(line).ToString();
            float listHeight = list.Length == 0 ? 0f : alertList.CalcHeight(listContent, listWidth);

            GUI.Box(new Rect(x - 8f, y, 424f, baseHeight + listHeight), GUIContent.none);
            string gear = GearText(aircraft);
            string flaps = flightAlerts.LandingFlaps ? "LANDING" : "UP";
            GUI.Label(new Rect(x, y + 3f, width, 22),
                $"전파고도 {flightAlerts.RadioAltitudeFeet:F0} ft   기어 {gear}   플랩 {flaps}", style);

            if (primary != FlightAlert.None)
            {
                alertCaution.normal.textColor = palette.groundMarker;
                GUIStyle primaryStyle = primary switch
                {
                    FlightAlert.Stall or FlightAlert.PullUp => alertWarning,
                    FlightAlert.AltitudeCallout => big,
                    _ => alertCaution
                };
                string prefix = playing != FlightAlert.None ? "재생 중" : "우선";
                GUI.Label(new Rect(x, y + 25f, width, 25),
                    $"{prefix} · {AlertText(primary, primaryFeet, state.StickShaker)}", primaryStyle);
            }
            else if (flightAlerts.LastCalloutFeet > 0)
            {
                GUI.Label(new Rect(x, y + 25f, width, 25), $"최근 콜아웃 {flightAlerts.LastCalloutFeet} ft", style);
            }

            var clipAlert = primary;
            int clipFeet = primaryFeet;
            if (clipAlert == FlightAlert.None && flightAlerts.LastCalloutFeet > 0)
            {
                clipAlert = FlightAlert.AltitudeCallout;
                clipFeet = flightAlerts.LastCalloutFeet;
            }
            if (playing == FlightAlert.None && clipAlert != FlightAlert.None &&
                !flightAlerts.HasClip(clipAlert, clipFeet, state.StickShaker))
                GUI.Label(new Rect(x, y + 3f, width, 22), "음성 클립 없음", alertStatus);

            if (listHeight > 0f)
            {
                GUI.Label(new Rect(x, y + 50f, labelWidth, 22), "동시 발동", style);
                GUI.Label(new Rect(x + labelWidth, y + 50f, listWidth, listHeight), listContent, alertList);
            }
        }

        static string AlertText(FlightAlert alert, int calloutFeet, bool stickShaker)
            => alert switch
            {
                FlightAlert.Stall => stickShaker ? "STALL · STICK SHAKER" : "STALL",
                FlightAlert.PullUp => "PULL UP",
                FlightAlert.TooLowTerrain => "TOO LOW TERRAIN",
                FlightAlert.TooLowGear => "TOO LOW GEAR",
                FlightAlert.TooLowFlaps => "TOO LOW FLAPS",
                FlightAlert.SinkRate => "SINK RATE",
                FlightAlert.BankAngle => "BANK ANGLE",
                FlightAlert.AltitudeCallout => $"고도 {calloutFeet} ft",
                _ => ""
            };

        /// <summary>
        /// 조작키 안내. 하단에는 항상 띄우고, 시작 직후 몇 초는 화면 가운데에 크게 겹쳐 띄운다.
        /// 큰 안내는 서서히 사라지므로 처음 플레이하는 사람이 놓치기 어렵고,
        /// 익숙해진 뒤에는 시야를 가리지 않는다.
        /// </summary>
        void DrawKeyHints()
        {
            // 하단 상시 표시
            string keyLine = runner == null ? KeyLine : KeyLine + "   P 자동 접근";
            if (!string.IsNullOrEmpty(runner?.AutomaticApproachMessage))
                keyLine += $"   {runner.AutomaticApproachMessage}";
            float hintWidth = hint.CalcSize(new GUIContent(keyLine)).x;
            GUI.Box(new Rect(4f, Screen.height - 32f, hintWidth + 16f, 28f), GUIContent.none);
            GUI.Label(new Rect(12f, Screen.height - 28f, hintWidth, 22f), keyLine, hint);

            // 시작 직후 큰 안내
            float t = aircraft != null ? aircraft.SimTime : 0f;
            if (t >= keyHintBigSeconds) return;

            float fade = Mathf.Clamp01((keyHintBigSeconds - t) / Mathf.Max(0.01f, keyHintFadeSeconds));
            var prev = GUI.color;

            float w = 660f, h = 126f;
            if (overviewMap != null) w = Mathf.Min(w, Screen.width - 2f * (OverviewSize() + 16f));
            float bx = (Screen.width - w) * 0.5f;
            float by = Screen.height * 0.62f;

            GUI.color = new Color(1f, 1f, 1f, 0.75f * fade);
            GUI.Box(new Rect(bx, by, w, h), GUIContent.none);

            GUI.color = new Color(1f, 1f, 1f, fade);
            hintBig.normal.textColor = new Color(1f, 0.55f, 0.35f, 1f);
            GUI.Label(new Rect(bx, by + 8f, w, 36f), "양쪽 엔진 정지", hintBig);

            var brief = new GUIStyle(hintBig) { fontSize = 17 };
            brief.normal.textColor = Color.white;
            var def0 = terrain != null ? terrain.Definition : null;
            // HUD 표와 같은 집계를 쓴다 (공항/착륙대 단위). 세는 코드를 두 벌 두지 않는다.
            int siteCount = def0 != null ? def0.LandingGroupNames().Count : 0;
            GUI.Label(new Rect(bx, by + 46f, w, 22f),
                $"고도 {aircraft.Altitude:F0} m · 속도 {aircraft.Airspeed:F0} m/s · 추력 없음", brief);
            GUI.Label(new Rect(bx, by + 68f, w, 22f),
                $"착륙 후보지 {siteCount} 곳. 화면 오른쪽 표에서 여유가 양수인 곳만 닿을 수 있다.", brief);

            var sub = new GUIStyle(hintBig) { fontSize = 15 };
            sub.normal.textColor = new Color(0.85f, 0.9f, 1f);
            string tip = overviewMap != null ? "왼쪽 지도에서 강과 착륙 후보지를 확인" : "우하단 자세계로 기울기를 확인";
            GUI.Label(new Rect(bx, by + 96f, w, 24f), tip, sub);

            GUI.color = prev;
        }

        /// <summary>같은 그룹(공항)에 속한 폴리곤들 중 가장 가까운 거리 [m].</summary>
        static float GroupDistance(ScenarioDefinition def, Vector3 pos, string group)
        {
            float best = float.MaxValue;
            foreach (var s in def.LandingSites)
                if (ScenarioDefinition.GroupOf(s) == group)
                    best = Mathf.Min(best, TerrainField.DistanceToSite(pos, s));
            return best == float.MaxValue ? 0f : best;
        }

        /// <summary>
        /// 현재 호출부가 없는 예전 지연 예산 표다. 아래 라과디아 18.0초는 당시 RWY 13 값이다.
        /// 현행 T25의 RWY 22 무풍·클린 6.23초도 낙관적이다. BL-010의 CONF 2 구간 민감도는 1.67–3.20초다.
        /// </summary>
        void DrawDelayBudget(ScenarioDefinition def, float bx, float by, float w)
        {
            var lines = new[]
            {
                "무조작 허용 시한 (완벽하게 조종했을 때의 기하학적 상한)",
                "   허드슨강   70 초 이상",
                "   라과디아   18.0 초  (활주로 13 으로만)",
                "   테터보로   0 초에도 불가",
                "* 조종 기량과 무관한 상한이다. 실제로는 이보다 짧다.",
            };
            float h = 20f * lines.Length + 14f;
            GUI.Box(new Rect(bx - 8f, by, w + 16f, h), GUIContent.none);
            float yy = by + 6f;
            for (int i = 0; i < lines.Length; i++)
            {
                GUI.Label(new Rect(bx, yy, w, 20), lines[i], i == 0 ? big : style);
                yy += 20f;
            }
        }

        static string KindName(TerrainKind k)
            => k == TerrainKind.Water ? "수면" : k == TerrainKind.Runway ? "활주로" : "육지";

        void DrawResult(ScenarioDefinition def)
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 시나리오 결과 ===");
            sb.AppendLine($"착지 지점 : {judge.TouchSiteName} ({KindName(judge.TouchKind)})");
            sb.AppendLine($"접수까지 걸린 시간 : {judge.TouchTime:F1} s");
            sb.AppendLine(aircraft.FirstControlInputTime < 0f
                ? "엔진 정지 후 첫 조종 입력 : 없음 (무조작)"
                : $"엔진 정지 후 첫 조종 입력 : {aircraft.FirstControlInputTime:F1} s");

            if (judge.LandCrash)
            {
                sb.AppendLine("육지 충돌 — 즉시 실패 (지상 착륙 물리는 이번 범위 밖)");
                sb.AppendLine($"가장 가까운 후보지 : {judge.NearestSiteName} 까지 {judge.NearestSiteShortfallM:F0} m 부족");
            }
            else if (judge.TouchKind == TerrainKind.Runway)
            {
                sb.AppendLine("활주로 접지 — 지금은 착수와 같은 물리로 처리한다 (지상 착륙 물리는 이번 범위 밖)");
            }
            else if (judge.NearestSiteShortfallM > 1f)
            {
                sb.AppendLine($"후보지 밖 수면. 가장 가까운 후보지 : {judge.NearestSiteName} 까지 {judge.NearestSiteShortfallM:F0} m 부족");
            }
            sb.AppendLine($"최종 등급 : {judge.FinalGradeDescription()}");
            sb.AppendLine($"최대 감속 : {aircraft.MaxDecelG:F2} G");
            sb.AppendLine($"접수 조건 : 피치 {aircraft.ImpactPitchDeg:F2}° · 롤 {aircraft.ImpactRollDeg:F2}° · " +
                          $"강하율 {aircraft.ImpactSinkRate:F2} m/s · 속도 {aircraft.ImpactAirspeed:F1} m/s");
            if (aircraft.HasAmbientWind)
                sb.AppendLine($"접지 TAS {aircraft.ImpactAirspeed:F1} m/s · GS {aircraft.ImpactGroundSpeed:F1} m/s");
            sb.AppendLine(aircraft.HasStopped
                ? "정지 완료 — R 을 눌러 다시 시작"
                : "감속 중... (5 m/s 미만에서 등급 확정) — R 을 눌러 다시 시작");

            string[] lines = sb.ToString().Split('\n');
            float h = 22f * lines.Length + 16f;
            float bx = Screen.width - 430f;
            GUI.Box(new Rect(bx - 8f, 170f, 424f, h), GUIContent.none);
            float y = 176f;
            for (int i = 0; i < lines.Length; i++)
            {
                GUI.Label(new Rect(bx, y, 420, 22), lines[i], i == 0 ? big : style);
                y += 22f;
            }
        }
    }
}
