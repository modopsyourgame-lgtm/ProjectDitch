using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 접지 지점이 어느 폴리곤 안인지로 결과를 가른다.
    /// 판정은 TerrainKind 만 보고, 시나리오 이름은 표시용으로만 흐른다.
    ///
    ///   Water  -> 기존 착수 물리 그대로. 등급도 기존 그대로.
    ///   Runway -> 지금은 Water 와 같은 물리. 결과 화면에 활주로 이름만 표시.
    ///             (지상 착륙 물리는 이번 범위 밖이다.)
    ///   Land   -> 즉시 실패. 등급 F. 별도 물리 없음.
    /// </summary>
    [RequireComponent(typeof(DitchingAircraft))]
    public class LandingJudge : MonoBehaviour
    {
        public TerrainField terrain;

        public bool Resolved { get; private set; }
        public TerrainKind TouchKind { get; private set; }
        public string TouchSiteName { get; private set; } = "-";
        public Vector3 TouchPosition { get; private set; }
        public float TouchTime { get; private set; }
        public bool LandCrash { get; private set; }

        /// <summary>가장 가까웠던 후보지와 그 부족 거리 (도달 실패 보고용).</summary>
        public string NearestSiteName { get; private set; } = "-";
        public float NearestSiteShortfallM { get; private set; }

        DitchingAircraft ac;

        void Awake() { ac = GetComponent<DitchingAircraft>(); }

        void LateUpdate()
        {
            if (terrain == null || terrain.Definition == null) return;
            if (Resolved) return;
            if (!ac.HasTouched) return;

            Resolved = true;
            TouchPosition = ac.Rb.worldCenterOfMass;
            TouchTime = ac.SimTime;
            TouchKind = terrain.Classify(TouchPosition, out string site);
            TouchSiteName = site;

            // 접지 지점에서 가장 가까운 후보지와 부족 거리
            float best = float.MaxValue;
            foreach (var s in terrain.Definition.LandingSites)
            {
                float d = TerrainField.DistanceToSite(TouchPosition, s);
                if (d < best) { best = d; NearestSiteName = s.displayName; }
            }
            NearestSiteShortfallM = best;

            if (TouchKind == TerrainKind.Land)
            {
                LandCrash = true;
                // 육지 충돌은 즉시 종료한다. 지상 물리를 만들지 않는다.
                ac.Rb.isKinematic = true;
                ac.enabled = false;
                Debug.Log($"[Landing] 육지 충돌 — {TouchSiteName} @ {TouchPosition}. 즉시 실패 (등급 F).");
            }
            else
            {
                Debug.Log($"[Landing] {TouchSiteName} ({TouchKind}) 접지 @ {TouchPosition}, t = {TouchTime:F1} s");
            }
        }

        /// <summary>힘 계산 등급 위에 지형 판정을 덮어쓴 최종 등급.</summary>
        public string FinalGrade() => LandCrash ? "F" : ac.Grade();

        public string FinalGradeDescription()
            => LandCrash ? "F  육지 충돌" : ac.GradeDescription();

        public void ResetJudge()
        {
            Resolved = false; LandCrash = false;
            TouchSiteName = "-"; NearestSiteName = "-";
            TouchKind = TerrainKind.Water; TouchTime = 0f; NearestSiteShortfallM = 0f;
        }
    }
}
