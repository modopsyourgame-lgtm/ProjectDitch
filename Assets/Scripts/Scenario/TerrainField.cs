using System;
using System.Collections.Generic;
using UnityEngine;

namespace Ditching.Scenario
{
    [Serializable]
    internal sealed class TerrainScenery
    {
        public Vector2 mapMin;
        public Vector2 mapMax;
        public Vector2[] vertices;
        public int[] triangles;

        public Vector2 MapUV(Vector2 xz) => new Vector2(
            Mathf.InverseLerp(mapMin.x, mapMax.x, xz.x),
            Mathf.InverseLerp(mapMin.y, mapMax.y, xz.y));

        public Mesh MakeLandMesh()
        {
            var positions = new Vector3[vertices.Length];
            for (int i = 0; i < positions.Length; i++)
                positions[i] = new Vector3(vertices[i].x, 0f, vertices[i].y);
            var mesh = new Mesh { name = "Coastline land" };
            if (positions.Length > ushort.MaxValue) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = positions;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }

    /// <summary>
    /// 시나리오 폴리곤의 판정 API 와 단색 렌더링.
    /// 텍스처·건물·나무 없음. 판정용 형상과 색만 있다.
    ///
    /// ############################################################################
    /// # 표현 계층 규칙
    /// #  - 육지는 보기 위해 위로 압출하지만 그것은 순수한 표시다.
    /// #    콜라이더를 절대 붙이지 않는다. 기체는 압출된 덩어리를 통과한다.
    /// #  - 판정(Classify)은 예나 지금이나 y = 0 평면의 점-폴리곤 검사다.
    /// #    압출 높이는 전파고도와 표시에만 사용한다.
    /// ############################################################################
    /// </summary>
    public class TerrainField : MonoBehaviour
    {
        public ScenarioDefinition Definition { get; private set; }
        internal TerrainScenery Scenery { get; private set; }
        readonly List<GameObject> meshObjects = new List<GameObject>();

        Shader unlit;
        Shader Unlit => unlit != null ? unlit
            : (unlit = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));

        TerrainPalette Pal => Definition != null ? Definition.palette : new TerrainPalette();

        public void Build(ScenarioDefinition def, Material sharedTemplate = null, TextAsset coastlineAsset = null)
        {
            Definition = def;
            Scenery = coastlineAsset != null ? JsonUtility.FromJson<TerrainScenery>(coastlineAsset.text) : null;
            foreach (var go in meshObjects) if (go != null) Destroy(go);
            meshObjects.Clear();

            var pal = def.palette;
            Bounds2(def, out Vector2 lo, out Vector2 hi);

            if (Scenery != null)
            {
                BuildCoastline(def, pal, lo, hi);
                return;
            }

            // 1) 열린 수면 — 어느 폴리곤에도 속하지 않는 바다.
            //    강과 색조를 달리해 강 경계가 읽히게 한다. 지형 전체 범위보다 넉넉히 크게.
            Vector2 pad = new Vector2(12000f, 12000f);
            AddMesh("Terrain_열린수면",
                    QuadMesh(lo - pad, hi + pad),
                    pal.openWater, -1f);

            // 2) 폴리곤 본체
            foreach (var poly in def.polygons)
            {
                Color c = def.ColorFor(poly);

                if (poly.kind == TerrainKind.Land && pal.landHeightM > 0.01f)
                {
                    // 육지는 입체 덩어리로 세운다. 윗면과 옆면을 분리해 명도를 달리한다
                    // (Unlit 셰이더라 한 메시로는 면마다 밝기를 줄 수 없다).
                    AddMesh("Terrain_" + poly.displayName + "_top",
                            CapMesh(poly.pointsXZ), pal.landTop, pal.landHeightM + poly.renderY);
                    AddMesh("Terrain_" + poly.displayName + "_side",
                            SideMesh(poly.pointsXZ, pal.landHeightM + poly.renderY), pal.landSide, 0f);
                }
                else
                {
                    float y = poly.kind == TerrainKind.Runway
                        ? pal.landHeightM + pal.runwayLiftM + poly.renderY   // 활주로는 육지 위에 있다
                        : poly.renderY;
                    AddMesh("Terrain_" + poly.displayName, CapMesh(poly.pointsXZ), c, y);
                }

                // 3) 테두리 — 모든 폴리곤. 경계를 또렷하게 한다.
                AddOutline(poly, pal);
            }

            // 4) 지면 격자
            if (pal.showGrid) BuildGrid(lo, hi, pal);
        }

        void BuildCoastline(ScenarioDefinition def, TerrainPalette pal, Vector2 lo, Vector2 hi)
        {
            var horizon = Vector2.one * pal.cameraFarClipM;
            AddMesh("Terrain_Water", QuadMesh(lo - horizon, hi + horizon), pal.water, -0.2f);
            AddMesh("Terrain_Coastline", Scenery.MakeLandMesh(), pal.landTop, 0f);

            // 판정 활주로의 위치는 공유하고 해안선 표시에 맞춰 높이만 낮춘다.
            foreach (var runway in def.polygons)
                if (runway.kind == TerrainKind.Runway)
                    AddMesh("Terrain_" + runway.displayName, CapMesh(runway.pointsXZ),
                        def.ColorFor(runway), pal.runwayLiftM + runway.renderY);
        }

        /// <summary>
        /// 표시용 지면 높이 [m]. 육지 폴리곤 위면 압출 윗면, 아니면 해면.
        /// 표식·격자를 어디에 그릴지 정하는 데만 쓴다. 판정과 무관하다.
        /// </summary>
        public float DisplayGroundY(Vector2 xz)
        {
            if (Definition == null) return 0f;
            foreach (var poly in Definition.polygons)
                if (poly.kind == TerrainKind.Land && poly.Contains(xz))
                    return Definition.palette.landHeightM + poly.renderY;
            return 0f;
        }

        /// <summary>기체 바로 아래 폴리곤의 표면까지 수직거리. 착지 판정의 지형 우선순위를 따른다.</summary>
        public float RadioAltitudeM(Vector3 worldPosition)
        {
            float groundY = 0f;
            if (Definition != null && Classify(worldPosition, out _) != TerrainKind.Water)
                groundY = DisplayGroundY(new Vector2(worldPosition.x, worldPosition.z));
            return Mathf.Max(0f, worldPosition.y - groundY);
        }

        // =====================================================================
        // 렌더링 조립
        // =====================================================================

        GameObject AddMesh(string name, Mesh mesh, Color color, float y)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(0f, y, 0f);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            if (Unlit != null) mr.sharedMaterial = new Material(Unlit) { color = color };
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // 콜라이더 없음 — 착수 물리는 PhysX 충돌이 아니라 힘으로 처리하고,
            // 압출된 육지는 순수 표시물이므로 절대 충돌체가 되어서는 안 된다.
            meshObjects.Add(go);
            return go;
        }

        void AddOutline(TerrainPolygon poly, TerrainPalette pal)
        {
            if (poly.pointsXZ == null || poly.pointsXZ.Length < 3) return;
            float y = poly.kind == TerrainKind.Land ? pal.landHeightM + poly.renderY + 0.6f
                    : poly.kind == TerrainKind.Runway ? pal.landHeightM + pal.runwayLiftM + poly.renderY + 0.4f
                    : poly.renderY + 0.4f;

            var go = new GameObject("Outline_" + poly.displayName);
            go.transform.SetParent(transform, false);
            var lr = go.AddComponent<LineRenderer>();
            lr.useWorldSpace = true;
            lr.loop = true;
            lr.positionCount = poly.pointsXZ.Length;
            lr.widthMultiplier = pal.outlineWidth;
            if (Unlit != null) lr.material = new Material(Unlit);
            lr.startColor = lr.endColor = pal.outline;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            for (int i = 0; i < poly.pointsXZ.Length; i++)
                lr.SetPosition(i, new Vector3(poly.pointsXZ[i].x, y, poly.pointsXZ[i].y));
            meshObjects.Add(go);
        }

        /// <summary>
        /// 지면 격자. 해면에 한 겹, 육지 윗면 높이에 한 겹을 같은 간격으로 깐다.
        /// 두 겹이 평면상으로는 정확히 겹치므로 축척은 어디서나 같게 읽히고,
        /// 육지 경계에서 격자가 한 칸 솟아 보여 높이 단서가 하나 더 생긴다.
        /// </summary>
        void BuildGrid(Vector2 lo, Vector2 hi, TerrainPalette pal)
        {
            float s = Mathf.Max(50f, pal.gridSpacingM);
            int major = Mathf.Max(1, pal.gridMajorEvery);
            Vector2 pad = new Vector2(3000f, 3000f);
            lo -= pad; hi += pad;

            int x0 = Mathf.FloorToInt(lo.x / s), x1 = Mathf.CeilToInt(hi.x / s);
            int z0 = Mathf.FloorToInt(lo.y / s), z1 = Mathf.CeilToInt(hi.y / s);

            var minor = new List<Vector3>();
            var majorL = new List<Vector3>();

            for (int i = x0; i <= x1; i++)
            {
                float x = i * s;
                var list = (i % major == 0) ? majorL : minor;
                list.Add(new Vector3(x, 0f, lo.y));
                list.Add(new Vector3(x, 0f, hi.y));
            }
            for (int j = z0; j <= z1; j++)
            {
                float z = j * s;
                var list = (j % major == 0) ? majorL : minor;
                list.Add(new Vector3(lo.x, 0f, z));
                list.Add(new Vector3(hi.x, 0f, z));
            }

            float b = Mathf.Clamp01(pal.gridOnLandBrightness);
            // 해면 격자
            AddLineMesh("Grid_해면_minor", minor, pal.gridMinor, pal.gridMinorWidth, 0.6f);
            AddLineMesh("Grid_해면_major", majorL, pal.gridMajor, pal.gridMajorWidth, 0.7f);
            // 육지 윗면 격자 (같은 좌표, 높이만 다름)
            if (pal.landHeightM > 0.01f)
            {
                AddLineMesh("Grid_육지_minor", minor, pal.gridMinor * b, pal.gridMinorWidth,
                            pal.landHeightM + 0.9f);
                AddLineMesh("Grid_육지_major", majorL, pal.gridMajor * b, pal.gridMajorWidth,
                            pal.landHeightM + 1.0f);
            }
        }

        /// <summary>
        /// 선 다발을 얇은 사각형 띠 메시로 만든다.
        /// LineRenderer 를 선 하나마다 만들면 오브젝트가 130개 넘게 생기므로 메시 하나로 합친다.
        /// </summary>
        void AddLineMesh(string name, List<Vector3> segs, Color color, float width, float y)
        {
            if (segs.Count < 2) return;
            int n = segs.Count / 2;
            var verts = new Vector3[n * 4];
            var tris = new int[n * 6];
            float h = Mathf.Max(0.5f, width) * 0.5f;

            for (int i = 0; i < n; i++)
            {
                Vector3 a = segs[i * 2], b = segs[i * 2 + 1];
                Vector3 dir = (b - a).normalized;
                Vector3 nrm = new Vector3(-dir.z, 0f, dir.x) * h;
                verts[i * 4 + 0] = a - nrm;
                verts[i * 4 + 1] = b - nrm;
                verts[i * 4 + 2] = b + nrm;
                verts[i * 4 + 3] = a + nrm;
                // 아래 순서는 (x,z) 기준 CCW 라 법선이 -Y 가 된다. 위를 향하도록 뒤집어 적는다.
                tris[i * 6 + 0] = i * 4 + 2; tris[i * 6 + 1] = i * 4 + 1; tris[i * 6 + 2] = i * 4 + 0;
                tris[i * 6 + 3] = i * 4 + 3; tris[i * 6 + 4] = i * 4 + 2; tris[i * 6 + 5] = i * 4 + 0;
            }

            var mesh = new Mesh { name = name };
            mesh.indexFormat = verts.Length > 60000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AddMesh(name, mesh, color, y);
        }

        static void Bounds2(ScenarioDefinition def, out Vector2 lo, out Vector2 hi)
        {
            lo = new Vector2(float.MaxValue, float.MaxValue);
            hi = new Vector2(float.MinValue, float.MinValue);
            foreach (var p in def.polygons)
                foreach (var v in p.pointsXZ)
                {
                    lo = Vector2.Min(lo, v);
                    hi = Vector2.Max(hi, v);
                }
            if (lo.x > hi.x) { lo = new Vector2(-1000f, -1000f); hi = new Vector2(1000f, 1000f); }
        }

        // =====================================================================
        // 판정 — 압출과 무관하게 y = 0 평면의 점-폴리곤 검사 그대로다
        // =====================================================================

        /// <summary>
        /// 한 지점이 어느 지형인지. 우선순위 Runway > Water > Land.
        /// 활주로는 육지 폴리곤 안에 놓이므로 먼저 검사해야 한다.
        /// 어떤 폴리곤에도 속하지 않으면 Water 로 본다(열린 수면).
        /// </summary>
        public TerrainKind Classify(Vector3 worldPos, out string siteName)
        {
            var p = new Vector2(worldPos.x, worldPos.z);
            siteName = null;

            for (int pass = 0; pass < 3; pass++)
            {
                TerrainKind want = pass == 0 ? TerrainKind.Runway
                                 : pass == 1 ? TerrainKind.Water
                                 : TerrainKind.Land;
                foreach (var poly in Definition.polygons)
                {
                    if (poly.kind != want) continue;
                    if (!poly.Contains(p)) continue;
                    siteName = poly.displayName;
                    return want;
                }
            }

            siteName = "열린 수면";
            return TerrainKind.Water;
        }

        /// <summary>후보지까지의 수평 직선거리 [m]. 폴리곤 위 최근접점 기준.</summary>
        public static float DistanceToSite(Vector3 worldPos, TerrainPolygon site)
            => site.DistanceTo(new Vector2(worldPos.x, worldPos.z));

        /// <summary>후보지에 닿는 데 필요한 활공비. 고도가 0 이하면 무한대.</summary>
        public static float RequiredGlideRatio(Vector3 worldPos, float altitude, TerrainPolygon site)
        {
            if (altitude <= 0.1f) return float.PositiveInfinity;
            return DistanceToSite(worldPos, site) / altitude;
        }

        // =====================================================================
        // 메시 만들기
        // =====================================================================

        // =====================================================================
        // 감기 방향 규약
        //
        // Unity 는 '앞에서 봤을 때 시계방향' 을 앞면으로 본다.
        // XZ 평면 삼각형을 (x,z) 셰이레이스 기준 반시계(CCW)로 감으면
        //   법선 = Cross(B-A, C-A) = (0, -1, 0)
        // 이 되어 위에서 볼 때 후면 컬링된다.
        //
        // 실측 검산 : A=(0,0,0) B=(1,0,0) C=(0,0,1) 은 CCW(면적 +0.5) 인데
        //   Cross((1,0,0),(0,0,1)) = (0*1-0*0, 0*0-1*1, 1*0-0*0) = (0,-1,0)
        //
        // Triangulate() 는 ear clipping 의 볼록성 판정 때문에 내부적으로 CCW 를
        // 유지해야 하므로, 메시로 내보낼 때 삼각형을 뒤집는다.
        // QuadMesh 는 인덱스를 직접 CW 로 적어 두어 이미 +Y 다.
        //
        // 이 결함으로 수평면 13개가 전부 보이지 않았고, 감기가 우연히 맞았던
        // 열린 수면 하나만 화면의 99.72 % 를 채우고 있었다(검증 T34 적색 상태).
        // =====================================================================

        /// <summary>삼각형 트리플의 감기를 뒤집어 +Y 를 향하게 한다.</summary>
        static int[] FlipWinding(int[] tris)
        {
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int t = tris[i];
                tris[i] = tris[i + 2];
                tris[i + 2] = t;
            }
            return tris;
        }

        static Mesh QuadMesh(Vector2 lo, Vector2 hi)
        {
            var mesh = new Mesh { name = "Quad" };
            mesh.vertices = new[]
            {
                new Vector3(lo.x, 0f, lo.y), new Vector3(hi.x, 0f, lo.y),
                new Vector3(hi.x, 0f, hi.y), new Vector3(lo.x, 0f, hi.y)
            };
            // 이미 CW 라 법선이 +Y 다. 뒤집지 않는다.
            mesh.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>수평 뚜껑면 (기존 평면 메시와 동일).</summary>
        static Mesh CapMesh(Vector2[] pts)
        {
            var mesh = new Mesh { name = "TerrainPoly" };
            if (pts == null || pts.Length < 3) return mesh;

            var verts = new Vector3[pts.Length];
            for (int i = 0; i < pts.Length; i++) verts[i] = new Vector3(pts[i].x, 0f, pts[i].y);
            mesh.indexFormat = pts.Length > 60000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = verts;
            // Triangulate 는 CCW 를 내놓는다 -> 위를 향하도록 뒤집는다 (위 규약 주석 참조)
            mesh.triangles = FlipWinding(Triangulate(pts));
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>
        /// 옆면. 해면(y=0)에서 높이 h 까지 각 변을 수직으로 세운다.
        /// 양면으로 만들어 안쪽에서 봐도 사라지지 않게 한다(오목 폴리곤·강 건너편 시야).
        /// </summary>
        static Mesh SideMesh(Vector2[] pts, float h)
        {
            var mesh = new Mesh { name = "TerrainSide" };
            if (pts == null || pts.Length < 3) return mesh;

            int n = pts.Length;
            var verts = new Vector3[n * 4];
            var tris = new int[n * 12];

            for (int i = 0; i < n; i++)
            {
                Vector2 a = pts[i], b = pts[(i + 1) % n];
                int v = i * 4;
                verts[v + 0] = new Vector3(a.x, 0f, a.y);
                verts[v + 1] = new Vector3(b.x, 0f, b.y);
                verts[v + 2] = new Vector3(b.x, h, b.y);
                verts[v + 3] = new Vector3(a.x, h, a.y);
                int t = i * 12;
                tris[t + 0] = v + 0; tris[t + 1] = v + 2; tris[t + 2] = v + 1;
                tris[t + 3] = v + 0; tris[t + 4] = v + 3; tris[t + 5] = v + 2;
                tris[t + 6] = v + 0; tris[t + 7] = v + 1; tris[t + 8] = v + 2;   // 뒷면
                tris[t + 9] = v + 0; tris[t + 10] = v + 2; tris[t + 11] = v + 3;
            }

            mesh.indexFormat = verts.Length > 60000
                ? UnityEngine.Rendering.IndexFormat.UInt32
                : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.vertices = verts;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        // =====================================================================
        // 삼각분할 (ear clipping) — 오목 폴리곤도 처리한다
        // =====================================================================

        static int[] Triangulate(Vector2[] pts)
        {
            int n = pts.Length;
            var idx = new List<int>(n);
            bool ccw = SignedArea(pts) > 0f;
            for (int i = 0; i < n; i++) idx.Add(ccw ? i : n - 1 - i);

            var tris = new List<int>((n - 2) * 3);
            int guard = 0;
            while (idx.Count > 3 && guard++ < n * n)
            {
                bool clipped = false;
                for (int i = 0; i < idx.Count; i++)
                {
                    int i0 = idx[(i - 1 + idx.Count) % idx.Count];
                    int i1 = idx[i];
                    int i2 = idx[(i + 1) % idx.Count];
                    Vector2 a = pts[i0], b = pts[i1], c = pts[i2];

                    if (Cross(b - a, c - b) <= 0f) continue;   // 볼록 정점이 아니다

                    bool hasInside = false;
                    foreach (int k in idx)
                    {
                        if (k == i0 || k == i1 || k == i2) continue;
                        if (PointInTriangle(pts[k], a, b, c)) { hasInside = true; break; }
                    }
                    if (hasInside) continue;

                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    idx.RemoveAt(i);
                    clipped = true;
                    break;
                }
                if (!clipped) break;   // 자기교차 등 — 남은 것을 팬으로 처리
            }
            for (int i = 1; i + 1 < idx.Count; i++)
            {
                tris.Add(idx[0]); tris.Add(idx[i]); tris.Add(idx[i + 1]);
            }
            return tris.ToArray();
        }

        static float SignedArea(Vector2[] p)
        {
            float a = 0f;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                a += p[j].x * p[i].y - p[i].x * p[j].y;
            return a * 0.5f;
        }

        static float Cross(Vector2 u, Vector2 v) => u.x * v.y - u.y * v.x;

        static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
        {
            float d1 = Cross(b - a, p - a);
            float d2 = Cross(c - b, p - b);
            float d3 = Cross(a - c, p - c);
            bool neg = d1 < 0 || d2 < 0 || d3 < 0;
            bool pos = d1 > 0 || d2 > 0 || d3 > 0;
            return !(neg && pos);
        }
    }
}
