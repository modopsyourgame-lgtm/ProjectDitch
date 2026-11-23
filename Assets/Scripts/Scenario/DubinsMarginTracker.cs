using System.Collections.Generic;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// HUD 가 쓸 Dubins 여유를 주기적으로 갱신한다.
    ///
    /// 왜 매 프레임이 아닌가:
    ///   후보 10개 x 뱅크 7단계이고, 수면 후보는 폴리곤 내부를 격자로 훑으므로
    ///   한 번 계산에 수만 회의 Dubins 해가 필요하다. 프레임 예산(60 fps = 16.7 ms)을
    ///   훨씬 넘는다. 실측값과 그에 따라 정한 주기는 검증 T30 에 기록한다.
    ///
    /// 갱신 주기를 낮춰도 정보가 상하지 않는 이유:
    ///   여유는 에너지 고도에서 나오고, 에너지 고도의 변화율은 실측 4.6~11 m/s 다.
    ///   0.5 s 주기면 표시값이 최대 5 m 뒤처지는데, 이는 여유 수백 m 규모에 비해 작다.
    ///
    /// 이 컴포넌트는 표시 전용이다. 판정에 관여하지 않는다.
    /// </summary>
    public class DubinsMarginTracker : MonoBehaviour
    {
        public DitchingAircraft aircraft;
        public TerrainField terrain;

        [Header("갱신")]
        [Tooltip("전체 재계산 주기 [s]. 0 이면 매 프레임(권장하지 않음).")]
        public float updateIntervalSec = 0.5f;
        [Tooltip("수면 후보의 목표점 격자 간격 [m]. 검증에서 쓰는 값은 250 m 다. " +
                 "크게 하면 싸지지만 최적 진입점을 덜 촘촘히 찾는다.")]
        public float waterGridStepM = 500f;
        [Tooltip("훑을 뱅크각 [deg].")]
        public float[] banks = { 20f, 25f, 30f, 35f, 40f, 45f, 50f };

        /// <summary>공항/착륙대 이름 -> 가장 유리한 착륙 방향의 여유 [m].</summary>
        public readonly Dictionary<string, float> GroupMargin = new Dictionary<string, float>();
        /// <summary>공항/착륙대 이름 -> 그 여유를 낸 방향 표시.</summary>
        public readonly Dictionary<string, string> GroupDir = new Dictionary<string, string>();
        /// <summary>표시 순서를 고정하기 위한 그룹 이름 목록.</summary>
        public readonly List<string> Groups = new List<string>();

        public bool HasData { get; private set; }
        public float LastComputeMs { get; private set; }
        public float LastUpdateTime { get; private set; }

        float nextUpdate;

        internal void Invalidate()
        {
            HasData = false;
            nextUpdate = 0f;
        }

        void LateUpdate()
        {
            if (aircraft == null || aircraft.Rb == null || terrain == null || terrain.Definition == null) return;
            if (aircraft.HasTouched) return;
            if (Time.time < nextUpdate) return;
            nextUpdate = Time.time + Mathf.Max(0f, updateIntervalSec);
            Recompute();
        }

        public void Recompute()
        {
            var def = terrain.Definition;
            aircraft.EnsureGlidePolar();
            float bestLD = aircraft.BestGlideLD;
            float bestSpeed = aircraft.BestGlideSpeed();

            Vector3 p = aircraft.Rb.worldCenterOfMass;
            Vector3 v = aircraft.HasAmbientWind ? aircraft.AirVelocityWorld : aircraft.Rb.linearVelocity;
            Vector2 xz = new Vector2(p.x, p.z);
            // 바람 적용 때에는 선회 시작점의 공기 기준 항적을 쓰고 저속에서는 기수 방위를 쓴다.
            float track = v.sqrMagnitude > 1f
                ? Mathf.Atan2(v.x, v.z) * Mathf.Rad2Deg
                : Mathf.Atan2(aircraft.transform.forward.x, aircraft.transform.forward.z) * Mathf.Rad2Deg;
            float he = DubinsReachability.EnergyHeight(aircraft.Altitude, aircraft.Airspeed, bestSpeed);

            var sw = System.Diagnostics.Stopwatch.StartNew();

            GroupMargin.Clear();
            GroupDir.Clear();
            Groups.Clear();
            // 표시 순서와 개수는 시나리오가 정한다. 브리핑도 같은 목록을 쓴다.
            Groups.AddRange(def.LandingGroupNames());

            foreach (var site in def.LandingSites)
            {
                foreach (float b in banks)
                {
                    var all = DubinsReachability.EvaluateSite(def, site, xz, track,
                        he, bestLD, bestSpeed, b, -1f, waterGridStepM);
                    foreach (var m in all)
                    {
                        if (!m.valid) continue;
                        string g = m.group;
                        if (!GroupMargin.ContainsKey(g))
                        {
                            GroupMargin[g] = m.marginM;
                            GroupDir[g] = m.dirLabel;
                        }
                        else if (m.marginM > GroupMargin[g])
                        {
                            GroupMargin[g] = m.marginM;
                            GroupDir[g] = m.dirLabel;
                        }
                    }
                }
            }

            sw.Stop();
            LastComputeMs = (float)sw.Elapsed.TotalMilliseconds;
            LastUpdateTime = Time.time;
            HasData = true;
        }
    }
}
