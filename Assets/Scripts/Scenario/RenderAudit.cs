using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace Ditching.Scenario
{
    /// <summary>
    /// 화면을 실제로 렌더해 픽셀을 세는 검증.
    ///
    /// 왜 필요한가 :
    ///   표현 계층 결함을 두 번 놓쳤다. 코드·데이터는 맞는데 화면에 안 나오는 종류였고,
    ///   사람 눈에만 의존했기 때문에 잡히지 않았다.
    ///   여기서는 카메라를 RenderTexture 로 렌더하고 팔레트 색이 화면에 몇 퍼센트
    ///   나타나는지 세어, 사람 없이 같은 결함을 잡는다.
    ///
    /// 실행 조건 : -nographics 없이 돌려야 실제로 렌더된다.
    /// </summary>
    public static class RenderAudit
    {
        public struct Bucket
        {
            public string name;
            public Color color;
            public int count;
            public float Percent(int total) => total > 0 ? count * 100f / total : 0f;
        }

        public struct Shot
        {
            public string label;
            public string pngPath;
            public int width, height, totalPixels;
            public List<Bucket> buckets;
            public List<KeyValuePair<Color32, int>> topColors;
            public float LandTopPercent;
        }

        /// <summary>팔레트 색 분류 허용 오차 (RGB 유클리드, 0~1 스케일).</summary>
        public const float Tolerance = 0.10f;

        static readonly string[] Names =
        {
            "육지 윗면", "육지 옆면", "강(수면)", "활주로", "열린 수면",
            "테두리", "격자 굵은선", "격자 가는선", "카메라 배경"
        };

        static List<Bucket> MakeBuckets(TerrainPalette pal, Color background)
        {
            return new List<Bucket>
            {
                new Bucket { name = Names[0], color = pal.landTop },
                new Bucket { name = Names[1], color = pal.landSide },
                new Bucket { name = Names[2], color = pal.water },
                new Bucket { name = Names[3], color = pal.runway },
                new Bucket { name = Names[4], color = pal.openWater },
                new Bucket { name = Names[5], color = pal.outline },
                new Bucket { name = Names[6], color = pal.gridMajor },
                new Bucket { name = Names[7], color = pal.gridMinor },
                new Bucket { name = Names[8], color = background },
            };
        }

        /// <summary>카메라 하나를 렌더해 PNG 로 저장하고 색 히스토그램을 만든다.</summary>
        public static Shot Capture(Camera cam, TerrainPalette pal, Color background,
                                   string label, string fileName, int w = 640, int h = 360)
        {
            var shot = new Shot { label = label, width = w, height = h, totalPixels = w * h };

            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32,
                                       RenderTextureReadWrite.sRGB);
            rt.Create();
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;

            cam.targetTexture = rt;
            cam.Render();

            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();

            cam.targetTexture = prevTarget;
            RenderTexture.active = prevActive;

            // PNG 저장
            string dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Logs"));
            Directory.CreateDirectory(dir);
            shot.pngPath = Path.Combine(dir, fileName);
            File.WriteAllBytes(shot.pngPath, tex.EncodeToPNG());

            // 히스토그램
            var buckets = MakeBuckets(pal, background);
            var quant = new Dictionary<Color32, int>();
            var px = tex.GetPixels();
            foreach (var c in px)
            {
                // 팔레트 분류
                int bestIdx = -1;
                float bestD = Tolerance;
                for (int i = 0; i < buckets.Count; i++)
                {
                    Color b = buckets[i].color;
                    float d = Mathf.Sqrt((c.r - b.r) * (c.r - b.r) +
                                         (c.g - b.g) * (c.g - b.g) +
                                         (c.b - b.b) * (c.b - b.b));
                    if (d < bestD) { bestD = d; bestIdx = i; }
                }
                if (bestIdx >= 0)
                {
                    var bk = buckets[bestIdx];
                    bk.count++;
                    buckets[bestIdx] = bk;
                }

                // 실제 색 상위 목록 (5비트 양자화)
                var q = new Color32((byte)(Mathf.RoundToInt(c.r * 31f) * 8),
                                    (byte)(Mathf.RoundToInt(c.g * 31f) * 8),
                                    (byte)(Mathf.RoundToInt(c.b * 31f) * 8), 255);
                quant.TryGetValue(q, out int n);
                quant[q] = n + 1;
            }

            var top = new List<KeyValuePair<Color32, int>>(quant);
            top.Sort((a, b) => b.Value.CompareTo(a.Value));
            if (top.Count > 12) top.RemoveRange(12, top.Count - 12);

            shot.buckets = buckets;
            shot.topColors = top;
            shot.LandTopPercent = buckets[0].Percent(shot.totalPixels);

            Object.DestroyImmediate(tex);
            rt.Release();
            Object.DestroyImmediate(rt);
            return shot;
        }

        public static string Format(Shot s)
        {
            var sb = new StringBuilder();
            sb.AppendLine($"  --- {s.label} ({s.width}x{s.height}, {s.totalPixels} px) ---");
            sb.AppendLine($"    PNG : {s.pngPath}");
            sb.AppendLine(string.Format("    {0,-12} {1,-22} {2,10} {3,9}", "분류", "기대 색(RGB)", "픽셀수", "비율"));
            sb.AppendLine("    " + new string('-', 56));
            foreach (var b in s.buckets)
                sb.AppendLine(string.Format("    {0,-12} {1,-22} {2,10} {3,8:F2}%",
                    b.name,
                    $"({b.color.r:F2},{b.color.g:F2},{b.color.b:F2})",
                    b.count, b.Percent(s.totalPixels)));

            int classified = 0;
            foreach (var b in s.buckets) classified += b.count;
            sb.AppendLine(string.Format("    {0,-12} {1,-22} {2,10} {3,8:F2}%",
                "미분류", "-", s.totalPixels - classified,
                (s.totalPixels - classified) * 100f / Mathf.Max(1, s.totalPixels)));

            sb.AppendLine("    실제 화면 상위 색 (5비트 양자화):");
            foreach (var kv in s.topColors)
                sb.AppendLine(string.Format("      #{0:X2}{1:X2}{2:X2}  ({3:F2},{4:F2},{5:F2})  {6,8} px  {7,6:F2}%",
                    kv.Key.r, kv.Key.g, kv.Key.b,
                    kv.Key.r / 255f, kv.Key.g / 255f, kv.Key.b / 255f,
                    kv.Value, kv.Value * 100f / s.totalPixels));
            return sb.ToString();
        }

        /// <summary>지형을 내려다보는 직교 카메라. 프레이밍이 고정이라 수치가 재현된다.</summary>
        public static Camera MakeOverheadCamera(Color background, out GameObject host)
        {
            host = new GameObject("AuditOverheadCamera");
            var cam = host.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = background;
            cam.orthographic = true;
            cam.orthographicSize = 9000f;      // 세로 18 km 를 덮는다
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 60000f;
            // 육지·강·활주로·열린 수면이 한 화면에 들어오는 지점
            host.transform.position = new Vector3(-5000f, 20000f, 2500f);
            host.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // 수직 하방
            cam.enabled = false;               // 수동 Render() 만 쓴다
            return cam;
        }
    }
}
