using System;
using System.Collections.Generic;
using System.Diagnostics;
using UnityEngine;

namespace MomsComing.PlanterPrototype.Editor
{
    /// <summary>
    /// Packs the generated ceramic pieces at their original size. Projected convex
    /// hulls stay disjoint, so a successful floor-only layout cannot interpenetrate.
    /// </summary>
    public static class PlanterPlacementLayout
    {
        private const float Gap = 0.004f;
        private const float FloorGap = 0.0015f;
        private const float GridStep = 0.03f;
        private const double SearchSeconds = 2.8;
        // Four-sector pieces start at a diagonal radial angle. The 45-degree
        // family aligns their long tangent edge with the furniture axes.
        private static readonly float[] Yaws = { 45f, 135f, 225f, 315f, 0f, 90f, 180f, 270f, 37f, 127f, 217f, 307f, 53f, 143f, 233f, 323f };

        public static string LastFailure { get; private set; }

        private sealed class Shape
        {
            public Quaternion rotation;
            public Bounds bounds;
            public Vector2[] hull;
            public Vector2[] axes;
            public float area;
        }

        private struct Placed
        {
            public Shape shape;
            public Vector3 position;
            public Bounds bounds;
        }

        /// <param name="volume">World-axis-aligned allowed footprint and floor-to-ceiling clearance, including any desired furniture edge margin.</param>
        public static bool TryCreate(Rigidbody[] shards, Bounds volume, out Pose[] poses)
        {
            poses = null;
            LastFailure = string.Empty;
            if (shards == null || shards.Length < 3 || (shards.Length - 1) % 2 != 0 || volume.size.x <= 0f || volume.size.y <= 0f || volume.size.z <= 0f)
                return Fail("Expected generated side pairs plus a base, and a nonempty placement volume.");

            var clock = Stopwatch.StartNew();
            var shapes = new Shape[shards.Length][];
            float totalArea = 0f;
            int sectors = (shards.Length - 1) / 2;
            for (int i = 0; i < shards.Length; i++)
            {
                Rigidbody shard = shards[i];
                if (shard == null) return Fail("Missing ceramic body.");
                MeshFilter filter = shard.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null || !filter.sharedMesh.isReadable)
                    return Fail("Packing requires the readable generated ceramic mesh.");
                Vector3[] vertices = filter.sharedMesh.vertices;
                if (vertices.Length < 3) return Fail("A ceramic mesh has no usable surface.");
                Vector3 scale = shard.transform.lossyScale;
                for (int v = 0; v < vertices.Length; v++) vertices[v] = Vector3.Scale(vertices[v], scale);

                bool isBase = i == shards.Length - 1;
                float angle = ((i / 2) + 0.5f) * 2f * Mathf.PI / sectors;
                Quaternion flatten = isBase ? Quaternion.identity : Quaternion.FromToRotation(new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)), Vector3.down);
                shapes[i] = new Shape[isBase ? 1 : Yaws.Length];
                for (int r = 0; r < shapes[i].Length; r++)
                    shapes[i][r] = MakeShape(vertices, Quaternion.AngleAxis(Yaws[r], Vector3.up) * flatten);
                totalArea += shapes[i][0].area;
                if (shapes[i][0].bounds.size.y + FloorGap > volume.size.y)
                    return Fail($"Piece {i + 1} needs {shapes[i][0].bounds.size.y + FloorGap:F3} m of underside clearance.");
            }
            if (totalArea > volume.size.x * volume.size.z)
                return Fail($"Projected piece area {totalArea:F3} m2 exceeds the allowed footprint {volume.size.x * volume.size.z:F3} m2.");

            // Different deterministic orders avoid a single unfortunate first placement.
            for (int attempt = 0; attempt < 12; attempt++)
            {
                if (clock.Elapsed.TotalSeconds > SearchSeconds) break;
                int[] order = Order(shapes, attempt / 4);
                bool reverseX = (attempt & 1) != 0;
                bool reverseZ = (attempt & 2) != 0;
                if (TryPack(shapes, order, volume, reverseX, reverseZ, clock, out poses)) return true;
            }
            poses = null;
            return Fail("No disjoint floor layout found within the bounded search; enlarge the safe footprint and retry.");
        }

        private static bool TryPack(Shape[][] shapes, int[] order, Bounds volume, bool reverseX, bool reverseZ, Stopwatch clock, out Pose[] poses)
        {
            poses = new Pose[shapes.Length];
            var placed = new List<Placed>(shapes.Length);
            foreach (int index in order)
            {
                bool found = false;
                Placed best = default(Placed);
                float bestScore = float.PositiveInfinity;
                foreach (Shape shape in shapes[index])
                {
                    if (clock.Elapsed.TotalSeconds > SearchSeconds) return false;
                    Vector3 min = volume.min - shape.bounds.min;
                    Vector3 max = volume.max - shape.bounds.max;
                    float y = volume.min.y - shape.bounds.min.y + FloorGap;
                    if (min.x > max.x || min.z > max.z || y + shape.bounds.max.y > volume.max.y) continue;
                    List<float> xs = Coordinates(min.x, max.x, shape.bounds.min.x, shape.bounds.max.x, placed, true, reverseX);
                    List<float> zs = Coordinates(min.z, max.z, shape.bounds.min.z, shape.bounds.max.z, placed, false, reverseZ);
                    bool orientationFound = false;
                    foreach (float z in zs)
                    {
                        foreach (float x in xs)
                        {
                            Vector3 position = new Vector3(x, y, z);
                            Bounds bounds = new Bounds(position + shape.bounds.center, shape.bounds.size);
                            float zDepth = reverseZ ? volume.max.z - bounds.min.z : bounds.max.z - volume.min.z;
                            float xDepth = reverseX ? volume.max.x - bounds.min.x : bounds.max.x - volume.min.x;
                            float score = zDepth * 1000f + xDepth;
                            if (score >= bestScore) continue;
                            bool clear = true;
                            foreach (Placed other in placed)
                            {
                                if (DisjointBounds(bounds, other.bounds)) continue;
                                if (!Overlap(shape, position, other.shape, other.position)) continue;
                                clear = false;
                                break;
                            }
                            if (!clear) continue;
                            best = new Placed { shape = shape, position = position, bounds = bounds };
                            bestScore = score;
                            found = true;
                            orientationFound = true;
                            break;
                        }
                        if (orientationFound) break;
                    }
                }
                if (!found) return false;
                placed.Add(best);
                poses[index] = new Pose(best.position, best.shape.rotation);
            }
            return true;
        }

        private static bool DisjointBounds(Bounds a, Bounds b)
        {
            return a.max.x + Gap <= b.min.x || b.max.x + Gap <= a.min.x ||
                   a.max.z + Gap <= b.min.z || b.max.z + Gap <= a.min.z;
        }

        private static List<float> Coordinates(float min, float max, float shapeMin, float shapeMax, List<Placed> placed, bool xAxis, bool reverse)
        {
            var values = new List<float> { min, max };
            for (float value = min + GridStep; value < max; value += GridStep) values.Add(value);
            foreach (Placed other in placed)
            {
                float otherMin = xAxis ? other.bounds.min.x : other.bounds.min.z;
                float otherMax = xAxis ? other.bounds.max.x : other.bounds.max.z;
                AddCoordinate(values, otherMin - shapeMax - Gap, min, max);
                AddCoordinate(values, otherMax - shapeMin + Gap, min, max);
                AddCoordinate(values, otherMin - shapeMin, min, max);
                AddCoordinate(values, otherMax - shapeMax, min, max);
            }
            values.Sort();
            for (int i = values.Count - 1; i > 0; i--)
                if (values[i] - values[i - 1] < 0.0002f) values.RemoveAt(i);
            if (reverse) values.Reverse();
            return values;
        }

        private static void AddCoordinate(List<float> values, float value, float min, float max)
        {
            if (value >= min && value <= max) values.Add(value);
        }

        private static bool Overlap(Shape a, Vector3 aPosition, Shape b, Vector3 bPosition)
        {
            Vector2 offset = new Vector2(bPosition.x - aPosition.x, bPosition.z - aPosition.z);
            foreach (Vector2 axis in a.axes)
                if (Separated(a.hull, b.hull, offset, axis)) return false;
            foreach (Vector2 axis in b.axes)
                if (Separated(a.hull, b.hull, offset, axis)) return false;
            return true;
        }

        private static bool Separated(Vector2[] a, Vector2[] b, Vector2 offset, Vector2 axis)
        {
            float aMin = float.PositiveInfinity, aMax = float.NegativeInfinity;
            float bMin = float.PositiveInfinity, bMax = float.NegativeInfinity;
            foreach (Vector2 vertex in a)
            {
                float projection = Vector2.Dot(vertex, axis);
                aMin = Mathf.Min(aMin, projection);
                aMax = Mathf.Max(aMax, projection);
            }
            float shift = Vector2.Dot(offset, axis);
            foreach (Vector2 vertex in b)
            {
                float projection = Vector2.Dot(vertex, axis) + shift;
                bMin = Mathf.Min(bMin, projection);
                bMax = Mathf.Max(bMax, projection);
            }
            return aMax + Gap <= bMin || bMax + Gap <= aMin;
        }

        private static Shape MakeShape(Vector3[] vertices, Quaternion rotation)
        {
            Bounds bounds = new Bounds(rotation * vertices[0], Vector3.zero);
            var projected = new List<Vector2>(vertices.Length);
            foreach (Vector3 vertex in vertices)
            {
                Vector3 rotated = rotation * vertex;
                bounds.Encapsulate(rotated);
                projected.Add(new Vector2(rotated.x, rotated.z));
            }
            Vector2[] hull = ConvexHull(projected);
            var axes = new Vector2[hull.Length];
            float twiceArea = 0f;
            for (int i = 0; i < hull.Length; i++)
            {
                Vector2 a = hull[i], b = hull[(i + 1) % hull.Length];
                Vector2 edge = b - a;
                axes[i] = new Vector2(-edge.y, edge.x).normalized;
                twiceArea += a.x * b.y - b.x * a.y;
            }
            return new Shape { rotation = rotation, bounds = bounds, hull = hull, axes = axes, area = Mathf.Abs(twiceArea) * 0.5f };
        }

        private static Vector2[] ConvexHull(List<Vector2> points)
        {
            points.Sort((a, b) => a.x == b.x ? a.y.CompareTo(b.y) : a.x.CompareTo(b.x));
            var unique = new List<Vector2>(points.Count);
            foreach (Vector2 point in points)
                if (unique.Count == 0 || (point - unique[unique.Count - 1]).sqrMagnitude > 0.00000001f) unique.Add(point);
            var hull = new List<Vector2>(unique.Count * 2);
            foreach (Vector2 point in unique)
            {
                while (hull.Count >= 2 && Cross(hull[hull.Count - 1] - hull[hull.Count - 2], point - hull[hull.Count - 1]) <= 0.0000001f)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            int lowerCount = hull.Count;
            for (int i = unique.Count - 2; i >= 0; i--)
            {
                Vector2 point = unique[i];
                while (hull.Count > lowerCount && Cross(hull[hull.Count - 1] - hull[hull.Count - 2], point - hull[hull.Count - 1]) <= 0.0000001f)
                    hull.RemoveAt(hull.Count - 1);
                hull.Add(point);
            }
            if (hull.Count > 1) hull.RemoveAt(hull.Count - 1);
            return hull.ToArray();
        }

        private static float Cross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        private static int[] Order(Shape[][] shapes, int variant)
        {
            var order = new int[shapes.Length];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            if (variant == 2) return order;
            Array.Sort(order, (a, b) =>
            {
                if (a == b) return 0;
                if (variant == 1)
                {
                    if (a == shapes.Length - 1) return -1;
                    if (b == shapes.Length - 1) return 1;
                }
                int comparison = shapes[b][0].area.CompareTo(shapes[a][0].area);
                return comparison != 0 ? comparison : a.CompareTo(b);
            });
            return order;
        }

        private static bool Fail(string reason)
        {
            LastFailure = reason;
            return false;
        }
    }
}
