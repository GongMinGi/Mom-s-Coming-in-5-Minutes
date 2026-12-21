using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace MomsComing.PlanterPrototype
{
    /// <summary>Draws the welded boundary of the ceramic exterior, without triangle diagonals.</summary>
    [DisallowMultipleComponent]
    public sealed class PlanterRepairOutline : MonoBehaviour
    {
        private const string OutlineName = "RepairBoundaryLines";
        private readonly List<LineRenderer> lines = new();
        private Material lineMaterial;

        private readonly struct Edge : IEquatable<Edge>
        {
            public readonly int a, b;
            public Edge(int first, int second) { a = Mathf.Min(first, second); b = Mathf.Max(first, second); }
            public bool Equals(Edge other) => a == other.a && b == other.b;
            public override bool Equals(object obj) => obj is Edge other && Equals(other);
            public override int GetHashCode() => unchecked(a * 397 ^ b);
        }

        public static PlanterRepairOutline GetOrCreate(Transform meshTransform)
        {
            var outline = meshTransform.GetComponent<PlanterRepairOutline>();
            if (outline) return outline;
            outline = meshTransform.gameObject.AddComponent<PlanterRepairOutline>();
            outline.Build(meshTransform.GetComponent<MeshFilter>()?.sharedMesh);
            return outline;
        }

        /// <summary>Disables immediately; deferred Destroy cannot leave visible lines or picking helpers.</summary>
        public static void RemoveFrom(Transform target)
        {
            if (!target) return;
            var outline = target.GetComponent<PlanterRepairOutline>();
            if (!outline) return;
            outline.SetVisible(false);
            Destroy(outline);
        }

        public void SetVisible(bool value)
        {
            foreach (var line in lines) if (line) line.gameObject.SetActive(value);
        }

        public void SetStyle(Color color, float width, bool showThrough)
        {
            if (lineMaterial)
            {
                lineMaterial.SetColor("_Color", color);
                lineMaterial.SetFloat("_ZTest", (float)(showThrough ? CompareFunction.Always : CompareFunction.LessEqual));
                lineMaterial.renderQueue = showThrough ? 3100 : 3000;
            }
            foreach (var line in lines)
            {
                if (!line) continue;
                line.widthMultiplier = width;
                line.gameObject.SetActive(true);
            }
        }

        // House FBXs use UV0 (exterior flag, -2) per face so a coloured glaze
        // band does not split the outline. The prototype uses submesh zero.
        internal static bool Exterior(Vector2[] mask, int vertex, int submesh)
            => mask.Length > vertex && mask[vertex].y == -2f ? mask[vertex].x > .5f : submesh == 0;

        private void Build(Mesh mesh)
        {
            if (!mesh || !mesh.isReadable) return;
            Shader shader = Resources.Load<Shader>("PlanterRepairLine");
            if (!shader) shader = Shader.Find("MomsComing/PlanterRepairLine");
            if (!shader) { Debug.LogError("Repair outline shader is missing.", this); return; }
            lineMaterial = new Material(shader) { name = "Repair boundary (runtime)" };

            var points = new List<Vector3>();
            var welded = new Dictionary<Vector3Int, int>();
            Vector3[] vertices = mesh.vertices;
            var vertexIndices = new int[vertices.Length];
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 v = vertices[i];
                var key = new Vector3Int(Mathf.RoundToInt(v.x * 100000f), Mathf.RoundToInt(v.y * 100000f), Mathf.RoundToInt(v.z * 100000f));
                if (!welded.TryGetValue(key, out int index)) { index = points.Count; welded.Add(key, index); points.Add(v); }
                vertexIndices[i] = index;
            }

            var mask = mesh.uv;
            var counts = new Dictionary<Edge, int>();
            for (int sub = 0; sub < mesh.subMeshCount; sub++)
            {
                int[] triangles = mesh.GetTriangles(sub);
                for (int i = 0; i + 2 < triangles.Length; i += 3)
                {
                    if (!Exterior(mask, triangles[i], sub)) continue;
                    Count(new Edge(vertexIndices[triangles[i]], vertexIndices[triangles[i + 1]]), counts);
                    Count(new Edge(vertexIndices[triangles[i + 1]], vertexIndices[triangles[i + 2]]), counts);
                    Count(new Edge(vertexIndices[triangles[i + 2]], vertexIndices[triangles[i]]), counts);
                }
            }
            var neighbours = new Dictionary<int, List<int>>();
            foreach (var pair in counts)
            {
                if (pair.Value != 1) continue;
                Link(pair.Key.a, pair.Key.b, neighbours);
                Link(pair.Key.b, pair.Key.a, neighbours);
            }
            var visited = new HashSet<Edge>();
            foreach (var pair in counts)
            {
                if (pair.Value != 1 || visited.Contains(pair.Key)) continue;
                int start = pair.Key.a, current = pair.Key.b;
                var path = new List<Vector3> { points[start], points[current] };
                visited.Add(pair.Key);
                while (current != start && neighbours.TryGetValue(current, out var nextPoints))
                {
                    int next = -1;
                    foreach (int candidate in nextPoints)
                    {
                        if (visited.Contains(new Edge(current, candidate))) continue;
                        next = candidate;
                        break;
                    }
                    if (next < 0) break;
                    visited.Add(new Edge(current, next));
                    current = next;
                    path.Add(points[current]);
                }
                bool closed = current == start;
                if (closed) path.RemoveAt(path.Count - 1);
                AddLine(path, closed);
            }
        }

        private static void Count(Edge edge, Dictionary<Edge, int> counts)
        {
            if (edge.a == edge.b) return;
            counts.TryGetValue(edge, out int count);
            counts[edge] = count + 1;
        }

        private static void Link(int from, int to, Dictionary<int, List<int>> neighbours)
        {
            if (!neighbours.TryGetValue(from, out var adjacent)) { adjacent = new List<int>(); neighbours.Add(from, adjacent); }
            adjacent.Add(to);
        }

        private void AddLine(List<Vector3> path, bool loop)
        {
            if (path.Count < 2) return;
            var obj = new GameObject(OutlineName);
            obj.transform.SetParent(transform, false);
            var line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = false;
            line.loop = loop;
            line.positionCount = path.Count;
            line.SetPositions(path.ToArray());
            line.sharedMaterial = lineMaterial;
            line.startColor = line.endColor = Color.white;
            line.widthMultiplier = .002f;
            line.numCornerVertices = 2;
            line.numCapVertices = 2;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            lines.Add(line);
        }

        private void OnDestroy()
        {
            foreach (var line in lines) if (line) Destroy(line.gameObject);
            if (lineMaterial) Destroy(lineMaterial);
        }
    }
}
