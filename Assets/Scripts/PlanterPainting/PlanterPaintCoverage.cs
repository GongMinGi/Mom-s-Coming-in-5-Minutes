using System.Collections.Generic;
using MomsComing.PlanterPrototype;
using UnityEngine;

namespace MomsComing.PlanterPainting
{
    /// <summary>
    /// 표시 색상과 무관하게 화분 비교에 사용할 물감 종류를 구분하는 열거형
    /// </summary>
    public enum PaintPigment : byte
    {
        Unpainted, Red, Brown, Yellow, Green, Blue, Purple
    }

    /// <summary>
    /// 화분별 붓자국과 각 물감이 차지하는 도자기 겉면 면적을 보관하는 클래스
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(BreakablePlanter))]
    public sealed class PlanterPaintCoverage : MonoBehaviour
    {
        private readonly Dictionary<Transform, CeramicPaintTexture> paintedParts = new();
        private readonly Dictionary<Transform, double[]> triangleAreas = new();
        private readonly double[] areas = new double[(int)PaintPigment.Purple + 1];
        private BreakablePlanter planter;
        private double totalArea;

        /// <summary>
        /// 화분을 초기화할 때 붓자국과 색별 면적을 함께 지우도록 연결하는 메서드
        /// </summary>
        private void Awake()
        {
            planter = GetComponent<BreakablePlanter>();
            planter.Resetting += ClearPaint;
        }

        /// <summary>
        /// 전체 도색 가능 면적을 기준으로 지정한 색의 현재 비율을 0에서 100까지 반환하는 메서드
        /// </summary>
        public float GetPercentage(PaintPigment pigment)
        {
            if (totalArea <= 0.0)
            {
                return pigment == PaintPigment.Unpainted ? 100f : 0f;
            }
            return Mathf.Clamp((float)(100.0 * areas[(int)pigment] / totalArea), 0f, 100f);
        }

        /// <summary>
        /// 첫 붓질 때 모든 조각의 겉면 면적을 한 번 계산하는 메서드
        /// </summary>
        private void MeasureExterior()
        {
            foreach (Rigidbody part in planter.ceramicShards)
            {
                Mesh mesh = part.GetComponent<MeshFilter>().sharedMesh;
                Vector3[] vertices = mesh.vertices;
                int[] indices = mesh.GetTriangles(0);
                double[] weights = new double[indices.Length / 3];
                Matrix4x4 matrix = part.transform.localToWorldMatrix;
                for (int i = 0; i < indices.Length; i += 3)
                {
                    Vector3 a = vertices[indices[i]];
                    Vector3 ab = matrix.MultiplyVector(vertices[indices[i + 1]] - a);
                    Vector3 ac = matrix.MultiplyVector(vertices[indices[i + 2]] - a);
                    double area = Vector3.Cross(ab, ac).magnitude * 0.5;
                    // 조각마다 삼각형 크기가 달라 픽셀 수를 실제 겉면 면적으로 환산함
                    weights[i / 3] = area;
                    totalArea += area;
                }
                triangleAreas.Add(part.transform, weights);
            }
            areas[(int)PaintPigment.Unpainted] = totalArea;
        }

        /// <summary>
        /// 해당 조각에 물감색을 쓰면서 바뀐 면적을 같은 작업에서 집계하는 메서드
        /// </summary>
        internal void Stamp(Transform part, int a, int b, int c, List<Vector3> polygon, PaintJar jar)
        {
            if (triangleAreas.Count == 0)
            {
                MeasureExterior();
            }
            if (paintedParts.TryGetValue(part, out CeramicPaintTexture texture) == false)
            {
                texture = new CeramicPaintTexture(part, triangleAreas[part], this);
                paintedParts.Add(part, texture);
            }
            texture.Stamp(a, b, c, polygon, jar.PaintColor, jar.Pigment);
        }

        /// <summary>
        /// 덧칠된 면적을 이전 색에서 빼고 새 색에 더하는 메서드
        /// </summary>
        internal void TransferArea(PaintPigment previous, PaintPigment next, double area)
        {
            areas[(int)previous] -= area;
            areas[(int)next] += area;
        }

        /// <summary>
        /// 변경된 조각의 도색 텍스처를 화면에 반영하는 메서드
        /// </summary>
        internal void Flush()
        {
            foreach (CeramicPaintTexture part in paintedParts.Values)
            {
                part.Flush();
            }
        }

        /// <summary>
        /// 화분의 원래 외형을 복구하고 색별 면적 집계를 초기화하는 메서드
        /// </summary>
        private void ClearPaint()
        {
            foreach (CeramicPaintTexture part in paintedParts.Values)
            {
                part.Dispose();
            }
            paintedParts.Clear();
            triangleAreas.Clear();
            System.Array.Clear(areas, 0, areas.Length);
            totalArea = 0.0;
        }

        /// <summary>
        /// 화분이 제거될 때 붓자국과 초기화 구독을 정리하는 메서드
        /// </summary>
        private void OnDestroy()
        {
            if (planter != null)
            {
                planter.Resetting -= ClearPaint;
            }
            ClearPaint();
        }
    }
}
