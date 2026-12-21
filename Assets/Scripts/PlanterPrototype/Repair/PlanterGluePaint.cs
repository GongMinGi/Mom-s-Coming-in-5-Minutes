using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MomsComing.PlanterPrototype
{
    /// <summary>
    /// 붓이 닿은 도자기 표면을 찾아 물감색을 적용하거나 본드 접착 길이를 계산하는 클래스
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PlanterGluePaint : MonoBehaviour
    {
        private const float WeldPrecision = 10000f;
        private const float SampleSpacing = .004f;
        private const float SurfaceOffset = .0008f;
        private const int CircleSides = 20;
        private const int ChunkVertexLimit = 58000;

        private readonly List<Surface> surfaces = new();
        private readonly List<SeamSample> samples = new();
        private readonly List<Vector3> clipA = new(32);
        private readonly List<Vector3> clipB = new(32);
        private Camera viewCamera;
        private Transform assemblyRoot;
        private Material glueMaterial;
        private float totalLength, coveredLength;
        private Vector2 previousPointer;
        private float previousRadius;
        private bool hasPreviousPointer, hasPreviousStamp;
        private Surface previousStampSurface;
        private Vector3 previousStampLocal;
        private float previousStampRadius;

        public float Coverage01 => totalLength > 0f ? Mathf.Clamp01(coveredLength / totalLength) : 0f;
        public int SampleCount => samples.Count;
        public bool HasPaint => surfaces.Exists(surface => surface.chunks.Count > 0);

        /// <summary>Owns painted geometry after the minigame ends; the planter disposes it on reset or break.</summary>
        public sealed class RetainedMarks : IDisposable
        {
            private GameObject[] objects;
            private Mesh[] meshes;
            private Material material;

            internal RetainedMarks(GameObject[] retainedObjects, Mesh[] retainedMeshes, Material retainedMaterial)
            {
                objects = retainedObjects;
                meshes = retainedMeshes;
                material = retainedMaterial;
            }

            public int ChunkCount => objects == null ? 0 : objects.Length;

            public void Dispose()
            {
                if (objects != null)
                    foreach (GameObject obj in objects)
                        if (obj) { obj.SetActive(false); UnityEngine.Object.Destroy(obj); }
                if (meshes != null)
                    foreach (Mesh mesh in meshes)
                        if (mesh) UnityEngine.Object.Destroy(mesh);
                if (material) UnityEngine.Object.Destroy(material);
                objects = null;
                meshes = null;
                material = null;
            }
        }

        private readonly struct EdgeKey : IEquatable<EdgeKey>
        {
            public readonly Vector3Int a, b;
            public EdgeKey(Vector3 first, Vector3 second)
            {
                Vector3Int x = Quantize(first), y = Quantize(second);
                if (Compare(x, y) <= 0) { a = x; b = y; }
                else { a = y; b = x; }
            }
            public bool Equals(EdgeKey other) => a == other.a && b == other.b;
            public override bool Equals(object obj) => obj is EdgeKey other && Equals(other);
            public override int GetHashCode() => unchecked(a.GetHashCode() * 397 ^ b.GetHashCode());
            private static Vector3Int Quantize(Vector3 v) => new(
                Mathf.RoundToInt(v.x * WeldPrecision), Mathf.RoundToInt(v.y * WeldPrecision), Mathf.RoundToInt(v.z * WeldPrecision));
            private static int Compare(Vector3Int x, Vector3Int y)
            {
                int value = x.x.CompareTo(y.x);
                if (value == 0) value = x.y.CompareTo(y.y);
                return value == 0 ? x.z.CompareTo(y.z) : value;
            }
        }

        private sealed class Boundary
        {
            public Vector3 a, b, normal;
            public int count;
        }

        private sealed class SharedBoundary
        {
            public Vector3 a, b, normal;
            public int owners;
        }

        private sealed class SeamSample
        {
            public Vector3 position, normal;
            public float length;
            public bool covered;
        }

        private readonly struct Triangle
        {
            public readonly int a, b, c;
            public readonly bool exterior;
            public readonly Vector3 normal;
            public Triangle(int first, int second, int third, bool isExterior, Vector3[] vertices)
            {
                a = first; b = second; c = third; exterior = isExterior;
                normal = Vector3.Cross(vertices[b] - vertices[a], vertices[c] - vertices[a]).normalized;
            }
        }

        private sealed class Surface
        {
            public Transform transform;
            public Vector3[] vertices;
            public readonly List<Triangle> triangles = new();
            public readonly List<PaintChunk> chunks = new();
        }

        private sealed class PaintChunk
        {
            public GameObject gameObject;
            public Mesh mesh;
            public readonly List<Vector3> vertices = new();
            public readonly List<int> indices = new();
            public bool dirty;
        }

        private struct SurfaceHit
        {
            public Surface surface;
            public Vector3 point, normal;
            public float distance;
            public bool exterior;
        }

        /// <summary>
        /// 조립된 도자기 조각에서 본드를 칠할 겉면과 접합선을 찾는 메서드
        /// </summary>
        public void Begin(PlanterRepairAssembly assembly, Camera camera)
        {
            Clear();
            if (assembly == null || camera == null)
            {
                return;
            }
            if (InitializeBrush(assembly.AssemblyRoot, camera, new Color(1f, .995f, .97f, 1f)) == false)
            {
                return;
            }

            Dictionary<EdgeKey, SharedBoundary> shared = new Dictionary<EdgeKey, SharedBoundary>();
            foreach (PlanterRepairPiece piece in assembly.Pieces)
            {
                if (piece == null || piece.IsSnapped == false)
                {
                    continue;
                }
                Surface surface = AddSurface(piece.transform);
                if (surface != null)
                {
                    AddBoundaries(surface, shared);
                }
            }

            // 두 조각이 공유하는 모서리만 접합선으로 세어 화분 입구와 바닥 테두리를 제외함
            foreach (SharedBoundary edge in shared.Values)
            {
                if (edge.owners < 2)
                {
                    continue;
                }
                float length = Vector3.Distance(assemblyRoot.TransformPoint(edge.a), assemblyRoot.TransformPoint(edge.b));
                if (length <= .00001f)
                {
                    continue;
                }
                int count = Mathf.Max(1, Mathf.CeilToInt(length / SampleSpacing));
                for (int i = 0; i < count; i++)
                {
                    samples.Add(new SeamSample
                    {
                        position = Vector3.Lerp(edge.a, edge.b, (i + .5f) / count),
                        normal = edge.normal.normalized,
                        length = length / count
                    });
                }
                totalLength += length;
            }
            if (samples.Count == 0)
            {
                Debug.LogWarning("No shared exterior fracture edges were found for glue coverage.", this);
            }
        }

        /// <summary>
        /// 온전한 화분의 도자기 겉면을 물감 붓질 대상으로 등록하는 메서드
        /// </summary>
        public bool BeginColor(BreakablePlanter planter, Camera camera, Action<Transform, int, int, int, List<Vector3>> applyPigment)
        {
            Clear();
            assemblyRoot = planter.transform;
            viewCamera = camera;
            colorWriter = applyPigment;
            foreach (Rigidbody shard in planter.ceramicShards)
            {
                AddSurface(shard.transform);
            }
            return surfaces.Count > 0;
        }

        private Action<Transform, int, int, int, List<Vector3>> colorWriter;

        /// <summary>
        /// 본드 표시에 쓰는 투영 재질과 카메라를 준비하는 메서드
        /// </summary>
        private bool InitializeBrush(Transform root, Camera camera, Color color)
        {
            Shader shader = Resources.Load<Shader>("PlanterRepairLine");
            if (shader == null)
            {
                Debug.LogError("도색 셰이더를 불러올 수 없음", this);
                return false;
            }
            assemblyRoot = root;
            viewCamera = camera;
            glueMaterial = new Material(shader) { name = "Ceramic brush marks", renderQueue = 3050 };
            glueMaterial.SetColor("_Color", color);
            glueMaterial.SetFloat("_ZTest", (float)CompareFunction.LessEqual);
            return true;
        }

        /// <summary>
        /// 실제 메시의 삼각형을 읽고 바깥 도자기 면과 절단면을 구분하는 메서드
        /// </summary>
        private Surface AddSurface(Transform part)
        {
            Mesh mesh = part.GetComponent<MeshFilter>()?.sharedMesh;
            if (mesh == null || mesh.isReadable == false)
            {
                return null;
            }
            Surface surface = new Surface { transform = part, vertices = mesh.vertices };
            var mask = mesh.uv;
            for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
            {
                int[] indices = mesh.GetTriangles(submesh);
                for (int i = 0; i + 2 < indices.Length; i += 3)
                {
                    surface.triangles.Add(new Triangle(indices[i], indices[i + 1], indices[i + 2], PlanterRepairOutline.Exterior(mask, indices[i], submesh), surface.vertices));
                }
            }
            surfaces.Add(surface);
            return surface;
        }

        private void AddBoundaries(Surface surface, Dictionary<EdgeKey, SharedBoundary> shared)
        {
            var edges = new Dictionary<EdgeKey, Boundary>();
            Matrix4x4 normalMatrix = surface.transform.localToWorldMatrix.inverse.transpose;
            foreach (Triangle triangle in surface.triangles)
            {
                if (!triangle.exterior) continue;
                Vector3 a = assemblyRoot.InverseTransformPoint(surface.transform.TransformPoint(surface.vertices[triangle.a]));
                Vector3 b = assemblyRoot.InverseTransformPoint(surface.transform.TransformPoint(surface.vertices[triangle.b]));
                Vector3 c = assemblyRoot.InverseTransformPoint(surface.transform.TransformPoint(surface.vertices[triangle.c]));
                Vector3 normal = assemblyRoot.localToWorldMatrix.transpose.MultiplyVector(normalMatrix.MultiplyVector(triangle.normal)).normalized;
                CountEdge(a, b, normal, edges);
                CountEdge(b, c, normal, edges);
                CountEdge(c, a, normal, edges);
            }
            foreach (var pair in edges)
            {
                Boundary boundary = pair.Value;
                if (boundary.count != 1) continue;
                if (!shared.TryGetValue(pair.Key, out SharedBoundary edge))
                {
                    edge = new SharedBoundary { a = boundary.a, b = boundary.b };
                    shared.Add(pair.Key, edge);
                }
                edge.normal += boundary.normal;
                edge.owners++;
            }
        }

        private static void CountEdge(Vector3 a, Vector3 b, Vector3 normal, Dictionary<EdgeKey, Boundary> edges)
        {
            var key = new EdgeKey(a, b);
            if (key.a == key.b) return;
            if (!edges.TryGetValue(key, out Boundary edge))
            {
                edge = new Boundary { a = a, b = b, normal = normal };
                edges.Add(key, edge);
            }
            edge.count++;
        }

        /// <summary>
        /// 마우스가 빠르게 움직여도 획이 이어지도록 이전 위치와 현재 위치 사이를 나누어 칠하는 메서드
        /// </summary>
        public void Paint(Vector2 screenPointer, float radius)
        {
            if (viewCamera == null || assemblyRoot == null || (glueMaterial == null && colorWriter == null) || radius <= 0f)
            {
                return;
            }
            float pixelSpacing = 2f;
            if (TryRaycast(viewCamera.ScreenPointToRay(screenPointer), out SurfaceHit endHit) == true)
            {
                Vector3 edge = viewCamera.WorldToScreenPoint(endHit.point + viewCamera.transform.right * radius);
                pixelSpacing = Mathf.Clamp(Vector2.Distance(screenPointer, new Vector2(edge.x, edge.y)) * .4f, 1f, 24f);
            }
            int steps = hasPreviousPointer == true ? Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(previousPointer, screenPointer) / pixelSpacing), 1, 512) : 1;
            Vector2 start = hasPreviousPointer == true ? previousPointer : screenPointer;
            float startRadius = hasPreviousPointer == true ? previousRadius : radius;
            for (int i = 1; i <= steps; i++)
            {
                float t = i / (float)steps;
                Stamp(Vector2.Lerp(start, screenPointer, t), Mathf.Lerp(startRadius, radius, t));
            }
            previousPointer = screenPointer;
            previousRadius = radius;
            hasPreviousPointer = true;
            UploadDirtyChunks();
        }

        public void BreakStroke()
        {
            hasPreviousPointer = false;
            hasPreviousStamp = false;
            previousStampSurface = null;
        }

        private void Stamp(Vector2 pointer, float radius)
        {
            Ray ray = viewCamera.ScreenPointToRay(pointer);
            if (!TryRaycast(ray, out SurfaceHit hit) || !hit.exterior || Vector3.Dot(hit.normal, -ray.direction) <= .001f)
            {
                hasPreviousStamp = false;
                return;
            }
            // Holding still does not accumulate an unbounded pile of identical geometry.
            if (hasPreviousStamp && previousStampSurface == hit.surface)
            {
                Vector3 previousWorld = hit.surface.transform.TransformPoint(previousStampLocal);
                if (Vector3.Distance(previousWorld, hit.point) < Mathf.Min(radius, previousStampRadius) * .22f && radius <= previousStampRadius * 1.05f)
                    return;
            }

            Vector3 tangent = Vector3.Cross(hit.normal, viewCamera.transform.forward).normalized;
            if (tangent.sqrMagnitude < .5f) tangent = Vector3.Cross(hit.normal, viewCamera.transform.up).normalized;
            Vector3 bitangent = Vector3.Cross(hit.normal, tangent).normalized;
            PaintSurface(hit, radius, tangent, bitangent);
            CoverSamples(hit, radius, tangent, bitangent);
            previousStampSurface = hit.surface;
            previousStampLocal = hit.surface.transform.InverseTransformPoint(hit.point);
            previousStampRadius = radius;
            hasPreviousStamp = true;
        }

        /// <summary>
        /// 붓 범위를 도자기 겉면의 삼각형에 맞춰 잘라 해당 영역에만 물감이나 본드를 적용하는 메서드
        /// </summary>
        private void PaintSurface(SurfaceHit hit, float radius, Vector3 tangent, Vector3 bitangent)
        {
            float limit = radius * Mathf.Cos(Mathf.PI / CircleSides);
            foreach (Surface surface in surfaces)
            {
                Matrix4x4 matrix = surface.transform.localToWorldMatrix;
                Matrix4x4 normalMatrix = matrix.inverse.transpose;
                foreach (Triangle triangle in surface.triangles)
                {
                    if (triangle.exterior == false)
                    {
                        continue;
                    }
                    Vector3 normal = normalMatrix.MultiplyVector(triangle.normal).normalized;
                    if (Vector3.Dot(normal, hit.normal) < .2f)
                    {
                        continue;
                    }
                    Vector3 a = matrix.MultiplyPoint3x4(surface.vertices[triangle.a]);
                    Vector3 b = matrix.MultiplyPoint3x4(surface.vertices[triangle.b]);
                    Vector3 c = matrix.MultiplyPoint3x4(surface.vertices[triangle.c]);
                    Vector3 cameraDirection = viewCamera.orthographic == true ? -viewCamera.transform.forward : (viewCamera.transform.position - a).normalized;
                    if (Vector3.Dot(normal, cameraDirection) <= .001f)
                    {
                        continue;
                    }
                    Bounds bounds = new Bounds(a, Vector3.zero);
                    bounds.Encapsulate(b); bounds.Encapsulate(c);
                    if (bounds.SqrDistance(hit.point) > radius * radius * 1.36f)
                    {
                        continue;
                    }
                    // 붓 뒤쪽에 가까이 붙은 면까지 물감이 번지지 않도록 표면 깊이를 확인함
                    if (Mathf.Abs(Vector3.Dot(hit.point - a, normal)) > radius * .65f)
                    {
                        continue;
                    }
                    clipA.Clear(); clipB.Clear();
                    clipA.Add(a); clipA.Add(b); clipA.Add(c);
                    List<Vector3> input = clipA, output = clipB;
                    for (int side = 0; side < CircleSides && input.Count >= 3; side++)
                    {
                        float angle = (side + .5f) * Mathf.PI * 2f / CircleSides;
                        Vector3 outward = tangent * Mathf.Cos(angle) + bitangent * Mathf.Sin(angle);
                        ClipPolygon(input, output, hit.point, outward, limit);
                        List<Vector3> swap = input; input = output; output = swap;
                    }
                    if (input.Count < 3)
                    {
                        continue;
                    }
                    // 같은 붓 범위를 사용하되 물감은 표면 색을 바꾸고 본드는 두께가 있는 자국을 남김
                    if (colorWriter != null)
                    {
                        colorWriter(surface.transform, triangle.a, triangle.b, triangle.c, input);
                    }
                    else
                    {
                        AddPolygon(surface, input, normal);
                    }
                }
            }
        }

        private static void ClipPolygon(List<Vector3> input, List<Vector3> output, Vector3 center, Vector3 normal, float limit)
        {
            output.Clear();
            Vector3 previous = input[input.Count - 1];
            float previousDistance = Vector3.Dot(previous - center, normal) - limit;
            foreach (Vector3 current in input)
            {
                float distance = Vector3.Dot(current - center, normal) - limit;
                if ((distance <= 0f) != (previousDistance <= 0f))
                    output.Add(Vector3.LerpUnclamped(previous, current, previousDistance / (previousDistance - distance)));
                if (distance <= 0f) output.Add(current);
                previous = current;
                previousDistance = distance;
            }
        }

        private void AddPolygon(Surface surface, List<Vector3> polygon, Vector3 normal)
        {
            PaintChunk chunk = surface.chunks.Count > 0 ? surface.chunks[surface.chunks.Count - 1] : null;
            if (chunk == null || chunk.vertices.Count + polygon.Count >= ChunkVertexLimit)
            {
                var obj = new GameObject("White glue marks", typeof(MeshFilter), typeof(MeshRenderer));
                obj.transform.SetParent(surface.transform, false);
                chunk = new PaintChunk { gameObject = obj, mesh = new Mesh { name = "Glue surface stamps (runtime)" } };
                chunk.mesh.MarkDynamic();
                obj.GetComponent<MeshFilter>().sharedMesh = chunk.mesh;
                var renderer = obj.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = glueMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                surface.chunks.Add(chunk);
            }
            int first = chunk.vertices.Count;
            foreach (Vector3 point in polygon)
                chunk.vertices.Add(surface.transform.InverseTransformPoint(point + normal * SurfaceOffset));
            for (int i = 1; i + 1 < polygon.Count; i++)
            {
                chunk.indices.Add(first); chunk.indices.Add(first + i); chunk.indices.Add(first + i + 1);
            }
            chunk.dirty = true;
        }

        private void CoverSamples(SurfaceHit hit, float radius, Vector3 tangent, Vector3 bitangent)
        {
            Matrix4x4 normalMatrix = assemblyRoot.localToWorldMatrix.inverse.transpose;
            float radiusSquared = radius * radius;
            foreach (SeamSample sample in samples)
            {
                if (sample.covered) continue;
                Vector3 point = assemblyRoot.TransformPoint(sample.position);
                Vector3 delta = point - hit.point;
                if (delta.sqrMagnitude > radiusSquared * 1.36f || Mathf.Abs(Vector3.Dot(delta, hit.normal)) > radius * .65f) continue;
                float x = Vector3.Dot(delta, tangent), y = Vector3.Dot(delta, bitangent);
                if (x * x + y * y > radiusSquared * .975f) continue;
                Vector3 normal = normalMatrix.MultiplyVector(sample.normal).normalized;
                Ray sampleRay = viewCamera.ScreenPointToRay(viewCamera.WorldToScreenPoint(point));
                if (Vector3.Dot(normal, -sampleRay.direction) <= .001f) continue;
                // A broad brush cannot award credit to a seam behind the visible pot surface.
                if (!TryRaycast(sampleRay, out SurfaceHit visible) || !visible.exterior ||
                    Vector3.Distance(visible.point, point) > .0025f) continue;
                sample.covered = true;
                coveredLength += sample.length;
            }
            if (coveredLength >= totalLength - .00001f) coveredLength = totalLength;
        }

        private bool TryRaycast(Ray ray, out SurfaceHit hit)
        {
            hit = new SurfaceHit { distance = float.PositiveInfinity };
            foreach (Surface surface in surfaces)
            {
                if (!surface.transform || !surface.transform.gameObject.activeInHierarchy) continue;
                Matrix4x4 inverse = surface.transform.worldToLocalMatrix;
                Vector3 origin = inverse.MultiplyPoint3x4(ray.origin);
                Vector3 direction = inverse.MultiplyVector(ray.direction);
                foreach (Triangle triangle in surface.triangles)
                {
                    if (!IntersectTriangle(origin, direction, surface.vertices[triangle.a], surface.vertices[triangle.b], surface.vertices[triangle.c], out float distance)) continue;
                    // Exterior and cut triangles share the exact seam. Float intersection
                    // noise there must not let the cut face hide an otherwise paintable crack.
                    const float seamDepthTolerance = .00002f;
                    if (distance > hit.distance + seamDepthTolerance ||
                        (distance >= hit.distance - seamDepthTolerance && hit.exterior && !triangle.exterior)) continue;
                    hit.surface = surface;
                    hit.distance = distance;
                    hit.point = ray.GetPoint(distance);
                    hit.normal = surface.transform.localToWorldMatrix.inverse.transpose.MultiplyVector(triangle.normal).normalized;
                    hit.exterior = triangle.exterior;
                }
            }
            return hit.surface != null;
        }

        private static bool IntersectTriangle(Vector3 origin, Vector3 direction, Vector3 a, Vector3 b, Vector3 c, out float distance)
        {
            distance = 0f;
            Vector3 edge1 = b - a, edge2 = c - a;
            Vector3 p = Vector3.Cross(direction, edge2);
            float determinant = Vector3.Dot(edge1, p);
            if (Mathf.Abs(determinant) < .00000001f) return false;
            float inverse = 1f / determinant;
            Vector3 t = origin - a;
            float u = Vector3.Dot(t, p) * inverse;
            if (u < -.000001f || u > 1.000001f) return false;
            Vector3 q = Vector3.Cross(t, edge1);
            float v = Vector3.Dot(direction, q) * inverse;
            if (v < -.000001f || u + v > 1.000001f) return false;
            distance = Vector3.Dot(edge2, q) * inverse;
            return distance >= 0f;
        }

        private void UploadDirtyChunks()
        {
            foreach (Surface surface in surfaces)
            foreach (PaintChunk chunk in surface.chunks)
            {
                if (!chunk.dirty) continue;
                chunk.mesh.SetVertices(chunk.vertices);
                chunk.mesh.SetTriangles(chunk.indices, 0);
                chunk.mesh.RecalculateBounds();
                chunk.dirty = false;
            }
        }

        /// <summary>
        /// Transfers paint ownership without moving the marks from their real ceramic shards.
        /// Call SetRepairGlue on the planter after CompleteRepair, or dispose if completion fails.
        /// </summary>
        public RetainedMarks TakeMarks()
        {
            UploadDirtyChunks();
            var retainedObjects = new List<GameObject>();
            var retainedMeshes = new List<Mesh>();
            foreach (Surface surface in surfaces)
            {
                foreach (PaintChunk chunk in surface.chunks)
                {
                    retainedObjects.Add(chunk.gameObject);
                    retainedMeshes.Add(chunk.mesh);
                }
                surface.chunks.Clear();
            }
            if (retainedObjects.Count == 0) return null;
            var marks = new RetainedMarks(retainedObjects.ToArray(), retainedMeshes.ToArray(), glueMaterial);
            glueMaterial = null;
            BreakStroke();
            return marks;
        }

        /// <summary>
        /// 생성한 접착 메시와 붓질 정보를 정리해 다음 작업을 준비하는 메서드
        /// </summary>
        public void Clear()
        {
            foreach (Surface surface in surfaces)
            {
                foreach (PaintChunk chunk in surface.chunks)
                {
                    if (chunk.gameObject != null)
                    {
                        chunk.gameObject.SetActive(false);
                        Destroy(chunk.gameObject);
                    }
                    if (chunk.mesh != null)
                    {
                        Destroy(chunk.mesh);
                    }
                }
            }
            surfaces.Clear();
            samples.Clear();
            if (glueMaterial != null)
            {
                Destroy(glueMaterial);
            }
            glueMaterial = null;
            colorWriter = null;
            assemblyRoot = null; viewCamera = null;
            totalLength = coveredLength = 0f;
            BreakStroke();
        }

        private void OnDisable() => Clear();
    }
}
