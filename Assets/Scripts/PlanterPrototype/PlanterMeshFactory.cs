using System;
using System.Collections.Generic;
using UnityEngine;

namespace MomsComing.PlanterPrototype
{
    /// <summary>
    /// Small, deterministic low-poly meshes used by the planter demonstration.
    /// Positions are in metres; the planter origin is the centre of its bottom.
    /// The editor builder can save the returned meshes as ordinary mesh assets.
    /// </summary>
    public static class PlanterMeshFactory
    {
        public const float PotHeight = 0.56f;
        public const float SoilHeight = 0.46f;
        private const float WallThickness = 0.035f;
        private const float BodyHeight = 0.52f;

        /// <summary>
        /// An intact shell consists of two bands of eight shards plus a base.
        /// Submesh 0 is the exterior; submesh 1 is the inside and exposed cuts.
        /// Each sector contains two planar facets and has an uneven fracture seam.
        /// </summary>
        public static Mesh CreatePotShard(int sector, int band, int sectors = 8, int facetsPerSector = 2)
        {
            if (sectors < 3) throw new ArgumentOutOfRangeException(nameof(sectors));
            if (sector < 0 || sector >= sectors) throw new ArgumentOutOfRangeException(nameof(sector));
            if (band < 0 || band > 1) throw new ArgumentOutOfRangeException(nameof(band));
            if (facetsPerSector < 1) throw new ArgumentOutOfRangeException(nameof(facetsPerSector));

            var mesh = new MeshWriter(2);
            float angle0 = sector * Mathf.PI * 2f / sectors;
            float angle1 = (sector + 1) * Mathf.PI * 2f / sectors;
            int facets = facetsPerSector;

            for (int facet = 0; facet < facets; facet++)
            {
                float a = Mathf.Lerp(angle0, angle1, facet / (float)facets);
                float b = Mathf.Lerp(angle0, angle1, (facet + 1f) / facets);
                Vector3 outward = Radial((a + b) * 0.5f);
                float seamA = FractureHeight(a);
                float seamB = FractureHeight(b);

                if (band == 0)
                {
                    mesh.Quad(Outer(a, 0f), Outer(b, 0f), Outer(b, seamB), Outer(a, seamA), outward, 0);
                    mesh.Quad(Inner(a, 0f), Inner(a, seamA), Inner(b, seamB), Inner(b, 0f), -outward, 1);
                    mesh.Quad(Outer(a, seamA), Outer(b, seamB), Inner(b, seamB), Inner(a, seamA), Vector3.up, 1);
                    mesh.Quad(Outer(a, 0f), Inner(a, 0f), Inner(b, 0f), Outer(b, 0f), Vector3.down, 1);
                }
                else
                {
                    // The lip is modelled into each upper shard rather than being a separate ring.
                    mesh.Quad(Outer(a, seamA), Outer(b, seamB), Outer(b, 0.49f), Outer(a, 0.49f), outward, 0);
                    mesh.Quad(Outer(a, 0.49f), Outer(b, 0.49f), Lip(b, 0.50f), Lip(a, 0.50f), outward, 0);
                    mesh.Quad(Lip(a, 0.50f), Lip(b, 0.50f), Lip(b, PotHeight), Lip(a, PotHeight), outward, 0);
                    mesh.Quad(Inner(a, seamA), Inner(a, 0.49f), Inner(b, 0.49f), Inner(b, seamB), -outward, 1);
                    mesh.Quad(Inner(a, 0.49f), InsideLip(a, 0.50f), InsideLip(b, 0.50f), Inner(b, 0.49f), -outward, 1);
                    mesh.Quad(InsideLip(a, 0.50f), LipInside(a), LipInside(b), InsideLip(b, 0.50f), -outward, 1);
                    mesh.Quad(Lip(a, PotHeight), Lip(b, PotHeight), LipInside(b), LipInside(a), Vector3.up, 0);
                    mesh.Quad(Outer(a, seamA), Inner(a, seamA), Inner(b, seamB), Outer(b, seamB), Vector3.down, 1);
                }
            }

            AddShardEnd(mesh, angle0, band, -Tangent(angle0));
            AddShardEnd(mesh, angle1, band, Tangent(angle1));
            return mesh.Build($"Pot shard {sector + 1:00} {(band == 0 ? "lower" : "rim")}");
        }

        /// <summary>
        /// Closed convex collision envelope of the whole exterior. The intermediate
        /// lip ring is necessary: a single bottom-to-top frustum would cut through
        /// the lower corner of the projecting lip when the planter is tilted.
        /// </summary>
        public static Mesh CreatePotHull()
        {
            var mesh = new MeshWriter(1);
            const int sides = 16;
            float[] heights = { 0f, 0.50f, PotHeight };
            float[] radii = { 0.22f, 0.354f, 0.36f };
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float b = (i + 1) * Mathf.PI * 2f / sides;
                for (int row = 0; row < heights.Length - 1; row++)
                {
                    mesh.Quad(At(a, radii[row], heights[row]), At(b, radii[row], heights[row]),
                        At(b, radii[row + 1], heights[row + 1]), At(a, radii[row + 1], heights[row + 1]),
                        Radial((a + b) * 0.5f), 0);
                }
                mesh.Triangle(Vector3.zero, At(b, radii[0], 0f), At(a, radii[0], 0f), Vector3.down, 0);
                mesh.Triangle(Vector3.up * PotHeight, At(a, radii[2], PotHeight),
                    At(b, radii[2], PotHeight), Vector3.up, 0);
            }
            return mesh.Build("Convex whole planter hull");
        }

        public static Mesh CreatePotBase()
        {
            var mesh = new MeshWriter(2);
            const int sides = 16;
            // Fits inside the wall without interpenetrating adjacent shard colliders.
            float lowerRadius = BodyRadius(0f) - WallThickness;
            float upperRadius = BodyRadius(0.035f) - WallThickness;
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float b = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 lowerA = At(a, lowerRadius, 0f);
                Vector3 lowerB = At(b, lowerRadius, 0f);
                Vector3 upperA = At(a, upperRadius, 0.035f);
                Vector3 upperB = At(b, upperRadius, 0.035f);
                mesh.Quad(lowerA, lowerB, upperB, upperA, Radial((a + b) * 0.5f), 0);
                mesh.Triangle(Vector3.zero, lowerB, lowerA, Vector3.down, 0);
                mesh.Triangle(Vector3.up * 0.035f, upperA, upperB, Vector3.up, 1);
            }
            return mesh.Build("Pot base");
        }

        public static Mesh CreateSoilVolume()
        {
            var mesh = new MeshWriter(1);
            const int sides = 16;
            const float bottom = 0.04f;
            float lowerRadius = BodyRadius(bottom) - WallThickness - 0.006f;
            float upperRadius = BodyRadius(SoilHeight) - WallThickness - 0.006f;
            Vector3 centreTop = Vector3.up * (SoilHeight + 0.006f);
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float b = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 lowerA = At(a, lowerRadius, bottom);
                Vector3 lowerB = At(b, lowerRadius, bottom);
                Vector3 upperA = At(a, upperRadius, SoilTop(a));
                Vector3 upperB = At(b, upperRadius, SoilTop(b));
                mesh.Quad(lowerA, lowerB, upperB, upperA, Radial((a + b) * 0.5f), 0);
                mesh.Triangle(centreTop, upperA, upperB, Vector3.up, 0);
                mesh.Triangle(Vector3.up * bottom, lowerB, lowerA, Vector3.down, 0);
            }
            return mesh.Build("Soil inside planter");
        }

        /// <summary>Submesh 0: stem and branches. Submesh 1: solid, faceted leaves.</summary>
        public static Mesh CreatePlant()
        {
            var mesh = new MeshWriter(2);
            Vector3[] stem =
            {
                new Vector3(0f, 0.42f, 0f),
                new Vector3(-0.018f, 0.68f, 0.005f),
                new Vector3(0.012f, 0.92f, -0.008f),
                new Vector3(-0.005f, 1.19f, 0.012f)
            };
            for (int i = 0; i < stem.Length - 1; i++)
                AddTube(mesh, stem[i], stem[i + 1], 0.017f - i * 0.003f, 0.014f - i * 0.003f, 5, 0);

            for (int leaf = 0; leaf < 12; leaf++)
            {
                float y = 0.63f + leaf * 0.044f;
                float angle = leaf * 2.399963f + 0.35f;
                Vector3 direction = Radial(angle);
                Vector3 start = StemAt(stem, y);
                float branchLength = 0.065f + (leaf % 3) * 0.012f;
                Vector3 branchEnd = start + direction * branchLength + Vector3.up * 0.028f;
                AddTube(mesh, start, branchEnd, 0.007f, 0.004f, 4, 0);
                float length = 0.245f - leaf * 0.006f;
                float width = 0.120f - leaf * 0.003f;
                Vector3 tip = branchEnd + direction * length + Vector3.up * (leaf > 8 ? 0.075f : -0.018f);
                AddLeaf(mesh, branchEnd, tip, width, 1);
            }

            // A compact pair of young leaves gives the silhouette a clear growing tip.
            AddLeaf(mesh, stem[3] - Vector3.up * 0.07f,
                stem[3] + new Vector3(0.08f, 0.03f, 0.015f), 0.035f, 1);
            return mesh.Build("Broadleaf plant");
        }

        public static Mesh CreateRootBall()
        {
            var mesh = new MeshWriter(1);
            const int sides = 10;
            const int rings = 4;
            Vector3 centre = new Vector3(0f, 0.42f, 0f);
            var ring = new Vector3[rings, sides];
            for (int row = 0; row < rings; row++)
            {
                float latitude = Mathf.Lerp(-1.08f, 1.08f, row / (rings - 1f));
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2f / sides;
                    float bump = 0.93f + 0.07f * Mathf.Sin(i * 5.17f + row * 2.31f);
                    ring[row, i] = centre + new Vector3(
                        Mathf.Cos(angle) * Mathf.Cos(latitude) * 0.16f * bump,
                        Mathf.Sin(latitude) * 0.145f * bump,
                        Mathf.Sin(angle) * Mathf.Cos(latitude) * 0.145f * bump);
                }
            }
            for (int row = 0; row < rings - 1; row++)
            {
                for (int i = 0; i < sides; i++)
                {
                    int next = (i + 1) % sides;
                    Vector3 a = ring[row, i];
                    Vector3 b = ring[row, next];
                    Vector3 c = ring[row + 1, next];
                    Vector3 d = ring[row + 1, i];
                    mesh.Quad(a, b, c, d, (a + b + c + d) * 0.25f - centre, 0);
                }
            }
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                mesh.Triangle(centre + Vector3.down * 0.15f, ring[0, i], ring[0, next], Vector3.down, 0);
                mesh.Triangle(centre + Vector3.up * 0.15f, ring[rings - 1, i], ring[rings - 1, next], Vector3.up, 0);
            }
            return mesh.Build("Root ball");
        }

        /// <summary>A unit-sized angular grain; scale particles to a few millimetres.</summary>
        public static Mesh CreateGrain()
        {
            var mesh = new MeshWriter(1);
            Vector3 top = new Vector3(0.04f, 0.5f, -0.02f);
            Vector3 bottom = new Vector3(-0.06f, -0.43f, 0.035f);
            Vector3[] belt =
            {
                new Vector3(0.47f, 0.035f, 0f),
                new Vector3(0.01f, -0.015f, 0.40f),
                new Vector3(-0.45f, 0.02f, -0.025f),
                new Vector3(0.025f, -0.02f, -0.43f)
            };
            for (int i = 0; i < belt.Length; i++)
            {
                Vector3 a = belt[i];
                Vector3 b = belt[(i + 1) % belt.Length];
                mesh.Triangle(top, a, b, top + a + b, 0);
                mesh.Triangle(bottom, b, a, bottom + a + b, 0);
            }
            return mesh.Build("Angular soil grain");
        }

        /// <summary>A closed irregular unit mound. Scale X/Z for spread and Y for depth.</summary>
        public static Mesh CreateSoilMound(int seed = 1)
        {
            var mesh = new MeshWriter(1);
            var random = new System.Random(seed);
            const int sides = 18;
            const int rows = 3;
            var ring = new Vector3[rows, sides];
            for (int i = 0; i < sides; i++)
            {
                float angle = i * Mathf.PI * 2f / sides;
                float footprint = 0.88f + (float)random.NextDouble() * 0.12f;
                ring[0, i] = At(angle, footprint, 0f);
                ring[1, i] = At(angle, footprint * (0.64f + (float)random.NextDouble() * 0.12f),
                    0.22f + (float)random.NextDouble() * 0.10f);
                ring[2, i] = At(angle, footprint * (0.25f + (float)random.NextDouble() * 0.12f),
                    0.64f + (float)random.NextDouble() * 0.13f);
            }
            Vector3 peak = new Vector3(0.035f, 1f, -0.025f);
            for (int i = 0; i < sides; i++)
            {
                int next = (i + 1) % sides;
                for (int row = 0; row < rows - 1; row++)
                {
                    mesh.Quad(ring[row, i], ring[row, next], ring[row + 1, next], ring[row + 1, i],
                        new Vector3(Mathf.Cos((i + 0.5f) * Mathf.PI * 2f / sides), 1f,
                            Mathf.Sin((i + 0.5f) * Mathf.PI * 2f / sides)), 0);
                }
                mesh.Triangle(peak, ring[rows - 1, i], ring[rows - 1, next], Vector3.up, 0);
                mesh.Triangle(Vector3.zero, ring[0, next], ring[0, i], Vector3.down, 0);
            }
            return mesh.Build($"Spilled soil mound {seed}");
        }

        private static float BodyRadius(float height) => 0.22f + height * 0.12f / BodyHeight;
        private static Vector3 Radial(float angle) => new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle));
        private static Vector3 Tangent(float angle) => new Vector3(-Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        private static Vector3 At(float angle, float radius, float height) => Radial(angle) * radius + Vector3.up * height;
        private static Vector3 Outer(float angle, float height) => At(angle, BodyRadius(height), height);
        private static Vector3 Inner(float angle, float height) => At(angle, BodyRadius(height) - WallThickness, height);
        private static Vector3 Lip(float angle, float height) => At(angle, Mathf.Lerp(0.354f, 0.36f, (height - 0.50f) / 0.06f), height);
        private static Vector3 LipInside(float angle) => At(angle, 0.322f, PotHeight);
        private static Vector3 InsideLip(float angle, float height) => At(angle,
            Mathf.Lerp(BodyRadius(0.49f) - WallThickness, 0.322f, (height - 0.49f) / 0.07f), height);
        private static float SoilTop(float angle) => SoilHeight + 0.0035f * Mathf.Sin(angle * 5f + 0.4f);
        private static float FractureHeight(float angle) =>
            0.24f + 0.034f * Mathf.Sin(angle * 3f + 0.4f) + 0.018f * Mathf.Cos(angle * 5f - 0.7f);

        private static void AddShardEnd(MeshWriter mesh, float angle, int band, Vector3 normal)
        {
            float seam = FractureHeight(angle);
            if (band == 0)
            {
                mesh.Quad(Outer(angle, 0f), Outer(angle, seam), Inner(angle, seam), Inner(angle, 0f), normal, 1);
                return;
            }
            // Triangulate each height strip separately: a fan from the average of
            // the complete concave lip profile could overlap its own boundary.
            mesh.Quad(Outer(angle, seam), Outer(angle, 0.49f), Inner(angle, 0.49f), Inner(angle, seam), normal, 1);
            mesh.Quad(Outer(angle, 0.49f), Lip(angle, 0.50f), InsideLip(angle, 0.50f), Inner(angle, 0.49f), normal, 1);
            mesh.Quad(Lip(angle, 0.50f), Lip(angle, PotHeight), LipInside(angle), InsideLip(angle, 0.50f), normal, 1);
        }

        private static Vector3 StemAt(Vector3[] stem, float height)
        {
            for (int i = 0; i < stem.Length - 1; i++)
            {
                if (height <= stem[i + 1].y)
                    return Vector3.Lerp(stem[i], stem[i + 1], Mathf.InverseLerp(stem[i].y, stem[i + 1].y, height));
            }
            return stem[stem.Length - 1];
        }

        private static void AddTube(MeshWriter mesh, Vector3 start, Vector3 end, float startRadius,
            float endRadius, int sides, int submesh)
        {
            Vector3 axis = (end - start).normalized;
            Vector3 basis = Vector3.Cross(axis, Mathf.Abs(axis.y) > 0.9f ? Vector3.forward : Vector3.up).normalized;
            Vector3 other = Vector3.Cross(axis, basis).normalized;
            for (int i = 0; i < sides; i++)
            {
                float a = i * Mathf.PI * 2f / sides;
                float b = (i + 1) * Mathf.PI * 2f / sides;
                Vector3 radialA = basis * Mathf.Cos(a) + other * Mathf.Sin(a);
                Vector3 radialB = basis * Mathf.Cos(b) + other * Mathf.Sin(b);
                Vector3 lowerA = start + radialA * startRadius;
                Vector3 lowerB = start + radialB * startRadius;
                Vector3 upperA = end + radialA * endRadius;
                Vector3 upperB = end + radialB * endRadius;
                mesh.Quad(lowerA, lowerB, upperB, upperA, radialA + radialB, submesh);
                mesh.Triangle(start, lowerA, lowerB, -axis, submesh);
                mesh.Triangle(end, upperB, upperA, axis, submesh);
            }
        }

        private static void AddLeaf(MeshWriter mesh, Vector3 start, Vector3 tip, float halfWidth, int submesh)
        {
            Vector3 axis = tip - start;
            Vector3 sideways = Vector3.Cross(axis.normalized, Vector3.up).normalized;
            Vector3 middle = start + axis * 0.48f;
            Vector3 left = middle + sideways * halfWidth;
            Vector3 right = middle - sideways * halfWidth;
            Vector3 ridge = middle + Vector3.up * 0.027f;
            Vector3 underside = middle - Vector3.up * 0.006f;
            Vector3[] boundary = { start, left, tip, right };
            for (int i = 0; i < boundary.Length; i++)
            {
                Vector3 a = boundary[i];
                Vector3 b = boundary[(i + 1) % boundary.Length];
                mesh.Triangle(ridge, a, b, Vector3.up, submesh);
                mesh.Triangle(underside, b, a, Vector3.down, submesh);
            }
        }

        /// <summary>
        /// Duplicating triangle vertices preserves sharp facets even after a mesh asset is imported.
        /// An expected outward direction also makes the winding explicit for every closed surface.
        /// </summary>
        private sealed class MeshWriter
        {
            private readonly List<Vector3> vertices = new List<Vector3>();
            private readonly List<Vector2> uvs = new List<Vector2>();
            private readonly List<int>[] triangles;

            public MeshWriter(int submeshes)
            {
                triangles = new List<int>[submeshes];
                for (int i = 0; i < submeshes; i++) triangles[i] = new List<int>();
            }

            public void Triangle(Vector3 a, Vector3 b, Vector3 c, Vector3 outward, int submesh)
            {
                Vector3 normal = Vector3.Cross(b - a, c - a);
                if (normal.sqrMagnitude < 0.00000000001f) return;
                if (Vector3.Dot(normal, outward) < 0f)
                {
                    Vector3 swap = b;
                    b = c;
                    c = swap;
                }
                int first = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                uvs.Add(new Vector2(a.x, a.z));
                uvs.Add(new Vector2(b.x, b.z));
                uvs.Add(new Vector2(c.x, c.z));
                triangles[submesh].Add(first);
                triangles[submesh].Add(first + 1);
                triangles[submesh].Add(first + 2);
            }

            public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 outward, int submesh)
            {
                Triangle(a, b, c, outward, submesh);
                Triangle(a, c, d, outward, submesh);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, uvs);
                mesh.subMeshCount = triangles.Length;
                for (int i = 0; i < triangles.Length; i++) mesh.SetTriangles(triangles[i], i);
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }
    }
}
