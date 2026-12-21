using System.Collections.Generic;
using UnityEngine;

namespace MomsComing.PlanterPainting
{
    /// <summary>
    /// 도자기 조각의 원래 조명 재질에 연결한 색상 텍스처에 붓자국을 누적하는 클래스
    /// </summary>
    internal sealed class CeramicPaintTexture : System.IDisposable
    {
        private const int Tile = 64;
        private const int TriangleSpan = Tile - 5;
        private const int TriangleWeight = 4 * TriangleSpan * TriangleSpan;
        private static readonly byte[] texelWeights = BuildTexelWeights();
        private readonly PaintPigment[] pigments;
        private readonly double[] triangleAreas;
        private readonly PlanterPaintCoverage coverage;
        private readonly int width;
        private readonly MeshFilter filter;
        private readonly MeshRenderer renderer;
        private readonly Mesh original;
        private readonly Mesh painted;
        private readonly MaterialPropertyBlock originalProperties = new MaterialPropertyBlock();
        private readonly Texture2D texture;
        private readonly Color32[] pixels;
        private readonly Vector3[] vertices;
        private readonly Vector2[] coordinates;
        private readonly List<Vector2> outline = new List<Vector2>(32);
        private bool dirty;

        /// <summary>
        /// 겉면 삼각형마다 독립된 텍스처 영역을 배정하고 원래 흙빛으로 채우는 생성자
        /// </summary>
        public CeramicPaintTexture(Transform part, double[] triangleAreas, PlanterPaintCoverage coverage)
        {
            this.triangleAreas = triangleAreas;
            this.coverage = coverage;
            filter = part.GetComponent<MeshFilter>();
            renderer = part.GetComponent<MeshRenderer>();
            original = filter.sharedMesh;
            painted = Object.Instantiate(original);
            vertices = original.vertices;
            Vector2[] uv = original.uv;
            coordinates = new Vector2[vertices.Length];
            int[] indices = original.GetTriangles(0);
            int count = indices.Length / 3;
            int columns = Mathf.CeilToInt(Mathf.Sqrt(count));
            width = columns * Tile;
            int height = ((count + columns - 1) / columns) * Tile;
            // 겉면과 절단면의 정점이 분리되어 있어 겉면의 텍스처 좌표만 바꿀 수 있음
            for (int i = 0; i < count; i++)
            {
                Vector2 origin = new Vector2(i % columns * Tile + 2.5f, i / columns * Tile + 2.5f);
                int first = i * 3;
                coordinates[indices[first]] = origin;
                coordinates[indices[first + 1]] = origin + Vector2.right * TriangleSpan;
                coordinates[indices[first + 2]] = origin + Vector2.up * TriangleSpan;
            }
            foreach (int index in indices)
            {
                uv[index] = new Vector2(coordinates[index].x / width, coordinates[index].y / height);
            }
            painted.uv = uv;
            texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Ceramic paint", wrapMode = TextureWrapMode.Clamp
            };
            pixels = new Color32[width * height];
            pigments = new PaintPigment[pixels.Length];
            Color32 clay = renderer.sharedMaterial.GetColor("_BaseColor");
            System.Array.Fill(pixels, clay);
            dirty = true;
            Flush();

            // 칠한 곳에도 같은 빛과 그림자가 맺히도록 원래 재질의 겉면 색상 맵만 교체함
            renderer.GetPropertyBlock(originalProperties, 0);
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            renderer.GetPropertyBlock(properties, 0);
            properties.SetTexture("_BaseMap", texture);
            properties.SetColor("_BaseColor", Color.white);
            filter.sharedMesh = painted;
            renderer.SetPropertyBlock(properties, 0);
        }

        /// <summary>
        /// 도자기 겉면으로 잘린 볼록한 붓 영역을 텍스처 픽셀에 채우는 메서드
        /// </summary>
        public void Stamp(int a, int b, int c, List<Vector3> polygon, Color32 color, PaintPigment pigment)
        {
            Vector3 ab = vertices[b] - vertices[a];
            Vector3 ac = vertices[c] - vertices[a];
            Vector3 axis = Vector3.Cross(ab, ac);
            float areaSquared = axis.sqrMagnitude;
            if (areaSquared <= 1e-16f)
            {
                return;
            }
            // 월드 좌표의 붓 윤곽을 삼각형 기저에 투영해 같은 표면 위치의 픽셀을 찾음
            Vector3 uAxis = Vector3.Cross(ac, axis) / areaSquared;
            Vector3 vAxis = Vector3.Cross(axis, ab) / areaSquared;
            Vector2 origin = coordinates[a];
            Vector2 min = new Vector2(float.MaxValue, float.MaxValue);
            Vector2 max = new Vector2(float.MinValue, float.MinValue);
            outline.Clear();
            foreach (Vector3 world in polygon)
            {
                Vector3 offset = filter.transform.InverseTransformPoint(world) - vertices[a];
                Vector2 pixel = origin + TriangleSpan * new Vector2(Vector3.Dot(uAxis, offset), Vector3.Dot(vAxis, offset));
                outline.Add(pixel);
                min = Vector2.Min(min, pixel);
                max = Vector2.Max(max, pixel);
            }
            int tileX = (int)origin.x / Tile * Tile;
            int tileY = (int)origin.y / Tile * Tile;
            int triangle = (tileY / Tile) * (width / Tile) + tileX / Tile;
            double areaPerUnit = triangleAreas[triangle] / TriangleWeight;
            int xMin = Mathf.Max(tileX, Mathf.FloorToInt(min.x) - 1);
            int yMin = Mathf.Max(tileY, Mathf.FloorToInt(min.y) - 1);
            int xMax = Mathf.Min(tileX + Tile - 1, Mathf.CeilToInt(max.x) + 1);
            int yMax = Mathf.Min(tileY + Tile - 1, Mathf.CeilToInt(max.y) + 1);
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = xMin; x <= xMax; x++)
                {
                    int index = y * width + x;
                    PaintPigment previous = pigments[index];
                    // 같은 색을 다시 칠해도 비율이 늘어나지 않도록 바뀐 픽셀만 이전 색에서 옮김
                    if (previous != pigment && InsideBrush(new Vector2(x + 0.5f, y + 0.5f)) == true)
                    {
                        int weight = texelWeights[(y - tileY) * Tile + x - tileX];
                        coverage.TransferArea(previous, pigment, weight * areaPerUnit);
                        pigments[index] = pigment;
                        pixels[index] = color;
                        dirty = true;
                    }
                }
            }
        }

        /// <summary>
        /// 한 타일에서 각 픽셀이 실제 삼각형과 겹치는 면적을 8분의 1픽셀 단위로 미리 계산하는 메서드
        /// </summary>
        private static byte[] BuildTexelWeights()
        {
            // 필터용 여백은 집계에서 제외하고 변과 꼭짓점의 픽셀은 삼각형 안쪽 면적만 계산함
            byte[] weights = new byte[Tile * Tile];
            for (int v = 0; v <= TriangleSpan; v++)
            {
                for (int u = 0; u + v <= TriangleSpan; u++)
                {
                    byte weight = 8;
                    if (u == TriangleSpan || v == TriangleSpan)
                    {
                        weight = 1;
                    }
                    else if (u == 0 && v == 0)
                    {
                        weight = 2;
                    }
                    else if (u == 0 || v == 0 || u + v == TriangleSpan)
                    {
                        weight = 4;
                    }
                    weights[(v + 2) * Tile + u + 2] = weight;
                }
            }
            return weights;
        }

        /// <summary>
        /// 픽셀 중심이 붓 윤곽 안에 있는지 한 픽셀의 필터 여백을 포함해 검사하는 메서드
        /// </summary>
        private bool InsideBrush(Vector2 point)
        {
            Vector2 previous = outline[outline.Count - 1];
            foreach (Vector2 next in outline)
            {
                Vector2 edge = next - previous;
                Vector2 delta = point - previous;
                if (edge.x * delta.y - edge.y * delta.x < -edge.magnitude)
                {
                    return false;
                }
                previous = next;
            }
            return true;
        }

        /// <summary>
        /// 이번 프레임에 색이 바뀐 조각의 텍스처를 한 번만 업로드하는 메서드
        /// </summary>
        public void Flush()
        {
            if (dirty == true)
            {
                texture.SetPixelData(pixels, 0);
                texture.Apply(false, false);
                dirty = false;
            }
        }

        /// <summary>
        /// 원래 메시와 재질 설정을 복원하고 런타임 복사본을 정리하는 메서드
        /// </summary>
        public void Dispose()
        {
            if (filter != null)
            {
                filter.sharedMesh = original;
            }
            if (renderer != null)
            {
                renderer.SetPropertyBlock(originalProperties, 0);
            }
            Object.Destroy(painted);
            Object.Destroy(texture);
        }
    }
}
