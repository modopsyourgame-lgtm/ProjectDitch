using UnityEngine;

namespace Ditching
{
    /// <summary>
    /// 활공 도달원 2중.
    ///   원 1 (기존) : 최근 3초 평균 활공비 x 현재 고도 = 반지름. 지금 이대로 날았을 때의 도달 범위.
    ///   원 2 (추가) : 최적 활공속도로 날았을 때의 도달 범위 (L/D_best x 고도).
    /// 색은 기존 색을 기준으로 명도만 바꾼다 (색상 자체는 유지).
    /// </summary>
    [RequireComponent(typeof(LineRenderer))]
    public class GlideRing : MonoBehaviour
    {
        public DitchingAircraft aircraft;
        public int segments = 96;
        public float lineWidth = 6f;

        [Header("색 (기존 색 기준, 명도만 다르게)")]
        public Color ringColor = new Color(0.2f, 1f, 0.4f, 1f);
        [Tooltip("최적 활공 도달원의 명도 배율. 색상은 같고 밝기만 다르다.")]
        public float bestRingBrightness = 0.45f;

        LineRenderer lr;        // 현재 활공비 기준
        LineRenderer lrBest;    // 최적 활공속도 기준

        void Awake()
        {
            lr = GetComponent<LineRenderer>();
            Setup(lr, ringColor, lineWidth);

            var bestGo = new GameObject("GlideRingBest");
            bestGo.transform.SetParent(transform, false);
            lrBest = bestGo.AddComponent<LineRenderer>();
            Setup(lrBest, ringColor * bestRingBrightness, lineWidth);
        }

        void Setup(LineRenderer r, Color c, float width)
        {
            r.useWorldSpace = true;
            r.loop = true;
            r.positionCount = segments;
            r.widthMultiplier = width;
            var sh = Shader.Find("Sprites/Default");
            if (sh != null) r.material = new Material(sh);
            c.a = 1f;
            r.startColor = r.endColor = c;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        void LateUpdate()
        {
            if (aircraft == null || aircraft.Rb == null)
            {
                lr.enabled = false;
                if (lrBest != null) lrBest.enabled = false;
                return;
            }

            Vector3 c = aircraft.Rb.worldCenterOfMass;
            c.y = aircraft.waterLevelY + 0.5f;

            float energyReach = BestGlideReachEnergy(aircraft);
            if (aircraft.HasAmbientWind)
            {
                float bestSpeed = aircraft.BestGlideSpeed();
                var currentAir = aircraft.AirVelocityWorld;
                float horizontalAir = new Vector2(currentAir.x, currentAir.z).magnitude;
                float currentAirReach = aircraft.GroundSpeed > 0f
                    ? Mathf.Min(aircraft.AverageGlideRatio3s * Mathf.Max(0f, aircraft.Altitude) *
                        (horizontalAir / aircraft.GroundSpeed), energyReach) : 0f;
                Draw(lr, DriftCenter(currentAirReach), currentAirReach);
                Draw(lrBest, DriftCenter(energyReach), energyReach);
                return;

                Vector3 DriftCenter(float airReach)
                    => c + aircraft.AmbientWindWorld * (airReach / bestSpeed);
            }

            // 현재 활공비 원은 실측 활공비를 그대로 쓴다(에너지 보정을 또 하면 이중 계산).
            // 다만 에너지가 허용하는 최대 도달거리를 넘을 수는 없으므로 그 값으로 자른다.
            // 푸고이드 상승 국면에서는 3초 창의 고도 손실이 0 에 가까워져
            // 활공비 = 거리/미세손실 이 발산한다(실측 1580 km 까지 튀었다).
            float currentReach = Mathf.Min(aircraft.AverageGlideRatio3s * Mathf.Max(0f, aircraft.Altitude),
                                           energyReach);

            Draw(lr, c, currentReach);
            Draw(lrBest, c, energyReach);
        }

        /// <summary>
        /// 최적 활공 도달 반경 [m]. 기하 고도가 아니라 '에너지 고도' 기준이다.
        ///
        ///   반지름 = L/D_best x ( h + (V^2 - V_best^2) / (2g) )
        ///
        /// 최적 활공속도보다 빠르면 남는 속도를 당겨 올려 거리로 바꿀 수 있고,
        /// 느리면 그만큼 고도를 더 써야 한다. 기하 고도만 쓰면 푸고이드 상승 국면에서
        /// 고도가 올라가는 동안 원이 커지는데, 실제 도달 능력은 그때도 계속 줄고 있다.
        /// 고도계 자체는 실제 계기대로 두고 이 원만 진실을 말한다.
        /// </summary>
        public static float BestGlideReachEnergy(DitchingAircraft ac)
        {
            ac.EnsureGlidePolar();
            float vBest = ac.BestGlideSpeed();
            float v = ac.Airspeed;
            float excess = (v * v - vBest * vBest) / (2f * 9.81f);
            return ac.BestGlideLD * Mathf.Max(0f, ac.Altitude + excess);
        }

        void Draw(LineRenderer r, Vector3 center, float radius)
        {
            if (radius < 1f || aircraft.HasTouched) { r.enabled = false; return; }
            r.enabled = true;
            for (int i = 0; i < segments; i++)
            {
                float a = (i / (float)segments) * Mathf.PI * 2f;
                r.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
            }
        }
    }
}
