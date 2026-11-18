using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 기체 바로 아래 지면에 그리는 표식 (원 + 십자).
    /// 격자와 함께 보면 몇 칸 위에 있는지로 고도를 가늠할 수 있고,
    /// 표식이 격자 위를 흐르는 속도가 대지속도 단서가 된다.
    ///
    /// 색은 활공 도달원(초록)과 겹치지 않게 팔레트의 groundMarker 색을 쓴다.
    /// 순수 표시물이다 — 콜라이더 없음, 판정에 관여하지 않음.
    /// </summary>
    public class GroundMarker : MonoBehaviour
    {
        public DitchingAircraft aircraft;
        public TerrainField terrain;
        public int circleSegments = 48;

        LineRenderer circle, crossA, crossB;

        void Awake()
        {
            circle = MakeLine("MarkerCircle", true, circleSegments);
            crossA = MakeLine("MarkerCrossA", false, 2);
            crossB = MakeLine("MarkerCrossB", false, 2);
        }

        LineRenderer MakeLine(string name, bool loop, int count)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = loop;
            lr.positionCount = count;
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
            if (sh != null) lr.material = new Material(sh);
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return lr;
        }

        void LateUpdate()
        {
            bool ok = aircraft != null && aircraft.Rb != null &&
                      terrain != null && terrain.Definition != null;
            if (!ok)
            {
                circle.enabled = crossA.enabled = crossB.enabled = false;
                return;
            }

            var pal = terrain.Definition.palette;
            Vector3 p = aircraft.Rb.worldCenterOfMass;
            Vector2 xz = new Vector2(p.x, p.z);
            // 육지 위에 있으면 압출된 윗면에, 아니면 해면에 얹는다.
            // 표시 높이일 뿐이며 판정과 무관하다.
            float y = terrain.DisplayGroundY(xz) + 1.4f;
            float r = Mathf.Max(10f, pal.groundMarkerRadiusM);

            Apply(circle, pal); Apply(crossA, pal); Apply(crossB, pal);

            for (int i = 0; i < circleSegments; i++)
            {
                float a = i / (float)circleSegments * Mathf.PI * 2f;
                circle.SetPosition(i, new Vector3(p.x + Mathf.Cos(a) * r, y, p.z + Mathf.Sin(a) * r));
            }
            float c = r * 1.7f;
            crossA.SetPosition(0, new Vector3(p.x - c, y, p.z));
            crossA.SetPosition(1, new Vector3(p.x + c, y, p.z));
            crossB.SetPosition(0, new Vector3(p.x, y, p.z - c));
            crossB.SetPosition(1, new Vector3(p.x, y, p.z + c));
        }

        void Apply(LineRenderer lr, TerrainPalette pal)
        {
            lr.enabled = true;
            lr.widthMultiplier = pal.groundMarkerWidth;
            lr.startColor = lr.endColor = pal.groundMarker;
        }
    }
}
