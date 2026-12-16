using System.Collections.Generic;
using UnityEngine;

namespace WTA.Ships.Editor
{
    /// <summary>
    /// Geometry helpers that break a mesh into boxes and convex pieces: splitting it into the parts
    /// that aren't connected, telling what shape a part has, and cutting hollow shapes up.
    /// All points are in the space the caller gives them in. Plain functions, used by
    /// <see cref="ShipCollisionBuilder"/> only.
    /// New in the slice: the PoC's ships were made of boxes to begin with.
    /// </summary>
    public static class MeshPieces
    {
        /// <summary>
        /// Points closer than this are the same point, in metres.
        /// </summary>
        private const float Weld = 0.001f;

        /// <summary>
        /// How far a point may stick out of a plane and still count as on it, in metres.
        /// </summary>
        private const float PlaneSlack = 0.003f;

        /// <summary>
        /// One connected part of a mesh: points, each listed once, and triangles between them.
        /// </summary>
        public sealed class Part
        {
            /// <summary>
            /// The points.
            /// </summary>
            public readonly List<Vector3> Points = new();

            /// <summary>
            /// Three indices into <see cref="Points"/> per triangle.
            /// </summary>
            public readonly List<int> Triangles = new();

            /// <summary>
            /// The box around it.
            /// </summary>
            public Bounds Bounds;

            /// <summary>
            /// Number of triangles.
            /// </summary>
            public int TriangleCount => Triangles.Count / 3;

            /// <summary>
            /// One corner of a triangle.
            /// </summary>
            public Vector3 Corner(int triangle, int corner)
            {
                return Points[Triangles[triangle * 3 + corner]];
            }

            /// <summary>
            /// The way a triangle faces.
            /// </summary>
            public Vector3 Normal(int triangle)
            {
                Vector3 a = Corner(triangle, 0);
                return Vector3.Cross(Corner(triangle, 1) - a, Corner(triangle, 2) - a).normalized;
            }
        }

        /// <summary>
        /// Splits a triangle soup into its connected parts. Triangles without area are left out.
        /// </summary>
        public static List<Part> Split(IReadOnlyList<Vector3> vertices, IReadOnlyList<int> triangles)
        {
            Dictionary<Vector3Int, int> welded = new();
            List<Vector3> points = new();
            int[] map = new int[vertices.Count];
            for (int i = 0; i < vertices.Count; i++)
            {
                Vector3Int key = Vector3Int.RoundToInt(vertices[i] / Weld);
                if (!welded.TryGetValue(key, out map[i]))
                {
                    map[i] = points.Count;
                    welded.Add(key, points.Count);
                    points.Add(vertices[i]);
                }
            }

            int[] parents = new int[points.Count];
            for (int i = 0; i < parents.Length; i++)
                parents[i] = i;
            for (int i = 0; i < triangles.Count; i += 3)
            {
                parents[Root(parents, map[triangles[i + 1]])] = Root(parents, map[triangles[i]]);
                parents[Root(parents, map[triangles[i + 2]])] = Root(parents, map[triangles[i]]);
            }

            Dictionary<int, Part> parts = new();
            Dictionary<int, int> local = new();
            for (int i = 0; i < triangles.Count; i += 3)
            {
                Vector3 a = points[map[triangles[i]]];
                Vector3 b = points[map[triangles[i + 1]]];
                Vector3 c = points[map[triangles[i + 2]]];
                if (Vector3.Cross(b - a, c - a).magnitude < 1e-7f)
                    continue;
                int root = Root(parents, map[triangles[i]]);
                if (!parts.TryGetValue(root, out Part part))
                {
                    part = new Part { Bounds = new Bounds(a, Vector3.zero) };
                    parts.Add(root, part);
                }
                for (int corner = 0; corner < 3; corner++)
                {
                    int point = map[triangles[i + corner]];
                    if (!local.TryGetValue(point, out int index))
                    {
                        index = part.Points.Count;
                        local.Add(point, index);
                        part.Points.Add(points[point]);
                        part.Bounds.Encapsulate(points[point]);
                    }
                    part.Triangles.Add(index);
                }
            }
            return new List<Part>(parts.Values);
        }

        /// <summary>
        /// True if no point of the part sticks out of any of its faces.
        /// </summary>
        public static bool IsConvex(Part part)
        {
            for (int i = 0; i < part.TriangleCount; i++)
            {
                Vector3 normal = part.Normal(i);
                float offset = Vector3.Dot(normal, part.Corner(i, 0));
                foreach (Vector3 point in part.Points)
                {
                    if (Vector3.Dot(normal, point) > offset + PlaneSlack)
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// True if every face looks along an axis.
        /// </summary>
        public static bool IsSquare(Part part)
        {
            for (int i = 0; i < part.TriangleCount; i++)
            {
                if (!IsAlongAxis(part.Normal(i)))
                    return false;
            }
            return true;
        }

        /// <summary>
        /// True if the part has no open edges, so it has an inside.
        /// </summary>
        public static bool IsClosed(Part part)
        {
            Dictionary<(int, int), int> edges = new();
            for (int i = 0; i < part.Triangles.Count; i += 3)
            {
                for (int corner = 0; corner < 3; corner++)
                {
                    int a = part.Triangles[i + corner];
                    int b = part.Triangles[i + (corner + 1) % 3];
                    (int, int) edge = a < b ? (a, b) : (b, a);
                    edges.TryGetValue(edge, out int balance);
                    edges[edge] = balance + (a < b ? 1 : -1);
                }
            }
            foreach (int balance in edges.Values)
            {
                if (balance != 0)
                    return false;
            }
            return true;
        }

        /// <summary>
        /// Cuts a closed part whose faces all look along an axis into boxes that fill it exactly.
        /// It lays a grid through every corner, keeps the cells inside the part, and joins them
        /// into boxes as large as they get.
        /// </summary>
        public static List<Bounds> CutIntoBoxes(Part part)
        {
            float[] xs = GridLines(part, 0);
            float[] ys = GridLines(part, 1);
            float[] zs = GridLines(part, 2);
            Vector3Int size = new(xs.Length - 1, ys.Length - 1, zs.Length - 1);
            bool[,,] filled = new bool[size.x, size.y, size.z];
            for (int x = 0; x < size.x; x++)
            {
                for (int y = 0; y < size.y; y++)
                {
                    for (int z = 0; z < size.z; z++)
                        filled[x, y, z] = IsInside(part, new Vector3(xs[x] + xs[x + 1], ys[y] + ys[y + 1], zs[z] + zs[z + 1]) * 0.5f);
                }
            }

            List<Bounds> boxes = new();
            while (TryFindLargest(filled, xs, ys, zs, out Vector3Int from, out Vector3Int to))
            {
                for (int x = from.x; x <= to.x; x++)
                {
                    for (int y = from.y; y <= to.y; y++)
                    {
                        for (int z = from.z; z <= to.z; z++)
                            filled[x, y, z] = false;
                    }
                }
                Bounds box = new();
                box.SetMinMax(new Vector3(xs[from.x], ys[from.y], zs[from.z]), new Vector3(xs[to.x + 1], ys[to.y + 1], zs[to.z + 1]));
                boxes.Add(box);
            }
            return boxes;
        }

        /// <summary>
        /// Cuts a hollow or bent part into convex slabs: each flat face, backed by up to
        /// <paramref name="thickness"/> metres of depth behind it, or less where the part is
        /// thinner. Returns the corner points of each slab.
        /// </summary>
        public static List<Vector3[]> CutIntoSlabs(Part part, float thickness)
        {
            List<Vector3[]> slabs = new();
            foreach (List<int> face in ConvexFaces(part, out List<Vector3> normals))
            {
                Vector3 normal = normals[slabs.Count];
                float depth = Mathf.Min(thickness, DepthBehind(part, face, normal, thickness));
                Vector3[] corners = new Vector3[face.Count * 2];
                for (int i = 0; i < face.Count; i++)
                {
                    corners[i] = part.Points[face[i]];
                    corners[i + face.Count] = part.Points[face[i]] - normal * depth;
                }
                slabs.Add(corners);
            }
            return slabs;
        }

        /// <summary>
        /// True if points are the corners of a box along the axes, which is then given.
        /// </summary>
        public static bool IsBox(IReadOnlyList<Vector3> points, out Bounds box)
        {
            box = new Bounds(points[0], Vector3.zero);
            foreach (Vector3 point in points)
                box.Encapsulate(point);
            int corners = 0;
            foreach (Vector3 point in points)
            {
                bool x = OnEnd(point.x, box.min.x, box.max.x);
                bool y = OnEnd(point.y, box.min.y, box.max.y);
                bool z = OnEnd(point.z, box.min.z, box.max.z);
                if (x && y && z)
                    corners |= 1 << ((point.x > box.center.x ? 1 : 0) + (point.y > box.center.y ? 2 : 0) + (point.z > box.center.z ? 4 : 0));
                else if ((x ? 1 : 0) + (y ? 1 : 0) + (z ? 1 : 0) < 2)
                    return false;
            }
            return corners == 0xFF;
        }

        /// <summary>
        /// True if a value is at either end of a range.
        /// </summary>
        private static bool OnEnd(float value, float min, float max)
        {
            return value - min < PlaneSlack || max - value < PlaneSlack;
        }

        /// <summary>
        /// The root of a point's group while joining, shortening the way there as it goes.
        /// </summary>
        private static int Root(int[] parents, int point)
        {
            while (parents[point] != point)
            {
                parents[point] = parents[parents[point]];
                point = parents[point];
            }
            return point;
        }

        /// <summary>
        /// True if a direction is along one of the axes.
        /// </summary>
        private static bool IsAlongAxis(Vector3 direction)
        {
            return Mathf.Max(Mathf.Abs(direction.x), Mathf.Max(Mathf.Abs(direction.y), Mathf.Abs(direction.z))) > 0.9999f;
        }

        /// <summary>
        /// Every different coordinate of the part's points along one axis, in order.
        /// </summary>
        private static float[] GridLines(Part part, int axis)
        {
            List<float> lines = new();
            foreach (Vector3 point in part.Points)
                lines.Add(point[axis]);
            lines.Sort();
            for (int i = lines.Count - 1; i > 0; i--)
            {
                if (lines[i] - lines[i - 1] < PlaneSlack)
                    lines.RemoveAt(i);
            }
            return lines.ToArray();
        }

        /// <summary>
        /// True if a point is inside a closed part: a ray from it leaves through an odd number of
        /// faces. The ray is slanted, so it doesn't run along faces or through edges.
        /// </summary>
        public static bool IsInside(Part part, Vector3 point)
        {
            Vector3 direction = new Vector3(0.5377f, 0.6133f, 0.5785f).normalized;
            bool inside = false;
            for (int i = 0; i < part.TriangleCount; i++)
            {
                if (TryHit(part, i, point, direction, out _))
                    inside = !inside;
            }
            return inside;
        }

        /// <summary>
        /// Distance along a ray to a triangle, from either side.
        /// </summary>
        private static bool TryHit(Part part, int triangle, Vector3 origin, Vector3 direction, out float distance)
        {
            distance = 0f;
            Vector3 a = part.Corner(triangle, 0);
            Vector3 ab = part.Corner(triangle, 1) - a;
            Vector3 ac = part.Corner(triangle, 2) - a;
            Vector3 p = Vector3.Cross(direction, ac);
            float determinant = Vector3.Dot(ab, p);
            if (Mathf.Abs(determinant) < 1e-9f)
                return false;
            Vector3 t = origin - a;
            float u = Vector3.Dot(t, p) / determinant;
            Vector3 q = Vector3.Cross(t, ab);
            float v = Vector3.Dot(direction, q) / determinant;
            distance = Vector3.Dot(ac, q) / determinant;
            return u >= 0f && v >= 0f && u + v <= 1f && distance > 0f;
        }

        /// <summary>
        /// Finds the largest box of filled cells. Grows from every filled cell in each order of
        /// axes, which is enough for walls with openings.
        /// </summary>
        private static bool TryFindLargest(bool[,,] filled, float[] xs, float[] ys, float[] zs, out Vector3Int from, out Vector3Int to)
        {
            from = Vector3Int.zero;
            to = Vector3Int.zero;
            float largest = 0f;
            int[][] orders = { new[] { 0, 1, 2 }, new[] { 0, 2, 1 }, new[] { 1, 0, 2 }, new[] { 1, 2, 0 }, new[] { 2, 0, 1 }, new[] { 2, 1, 0 } };
            for (int x = 0; x < filled.GetLength(0); x++)
            {
                for (int y = 0; y < filled.GetLength(1); y++)
                {
                    for (int z = 0; z < filled.GetLength(2); z++)
                    {
                        if (!filled[x, y, z])
                            continue;
                        Vector3Int start = new(x, y, z);
                        foreach (int[] order in orders)
                        {
                            Vector3Int end = start;
                            foreach (int axis in order)
                                end = Grow(filled, start, end, axis);
                            float volume = (xs[end.x + 1] - xs[x]) * (ys[end.y + 1] - ys[y]) * (zs[end.z + 1] - zs[z]);
                            if (volume <= largest)
                                continue;
                            largest = volume;
                            from = start;
                            to = end;
                        }
                    }
                }
            }
            return largest > 0f;
        }

        /// <summary>
        /// Extends a box of cells along one axis while every added cell is filled.
        /// </summary>
        private static Vector3Int Grow(bool[,,] filled, Vector3Int from, Vector3Int to, int axis)
        {
            while (to[axis] + 1 < filled.GetLength(axis))
            {
                Vector3Int low = from;
                Vector3Int high = to;
                low[axis] = to[axis] + 1;
                high[axis] = to[axis] + 1;
                for (int x = low.x; x <= high.x; x++)
                {
                    for (int y = low.y; y <= high.y; y++)
                    {
                        for (int z = low.z; z <= high.z; z++)
                        {
                            if (!filled[x, y, z])
                                return to;
                        }
                    }
                }
                to[axis]++;
            }
            return to;
        }

        /// <summary>
        /// The part's surface as convex flat faces: triangles side by side in the same plane are
        /// joined as long as the result stays convex.
        /// </summary>
        private static List<List<int>> ConvexFaces(Part part, out List<Vector3> normals)
        {
            List<List<int>> faces = new();
            normals = new List<Vector3>();
            for (int i = 0; i < part.TriangleCount; i++)
            {
                faces.Add(new List<int> { part.Triangles[i * 3], part.Triangles[i * 3 + 1], part.Triangles[i * 3 + 2] });
                normals.Add(part.Normal(i));
            }
            bool joined = true;
            while (joined)
            {
                joined = false;
                for (int i = 0; i < faces.Count; i++)
                {
                    for (int j = faces.Count - 1; j > i; j--)
                    {
                        if (Vector3.Dot(normals[i], normals[j]) < 0.9999f || !TryJoin(part, faces[i], faces[j], normals[i], out List<int> both))
                            continue;
                        faces[i] = both;
                        faces.RemoveAt(j);
                        normals.RemoveAt(j);
                        joined = true;
                    }
                }
            }
            return faces;
        }

        /// <summary>
        /// Joins two faces along an edge they share, if the result is convex.
        /// </summary>
        private static bool TryJoin(Part part, List<int> a, List<int> b, Vector3 normal, out List<int> both)
        {
            both = null;
            for (int i = 0; i < a.Count; i++)
            {
                int start = a[i];
                int end = a[(i + 1) % a.Count];
                int other = b.IndexOf(end);
                if (other < 0 || b[(other + 1) % b.Count] != start)
                    continue;
                both = new List<int>();
                for (int k = 0; k < a.Count; k++)
                    both.Add(a[(i + 1 + k) % a.Count]);
                for (int k = 2; k < b.Count; k++)
                    both.Add(b[(other + k) % b.Count]);
                return IsConvexFace(part, both, normal);
            }
            return false;
        }

        /// <summary>
        /// True if a face never turns the wrong way and passes no point twice.
        /// </summary>
        private static bool IsConvexFace(Part part, List<int> face, Vector3 normal)
        {
            if (new HashSet<int>(face).Count != face.Count)
                return false;
            for (int i = 0; i < face.Count; i++)
            {
                Vector3 a = part.Points[face[i]];
                Vector3 b = part.Points[face[(i + 1) % face.Count]];
                Vector3 side = Vector3.Cross(normal, b - a).normalized;
                foreach (int point in face)
                {
                    if (Vector3.Dot(part.Points[point] - a, side) < -PlaneSlack)
                        return false;
                }
            }
            return true;
        }

        /// <summary>
        /// How deep the part is behind a face, in metres, measured from its middle and from near
        /// each corner. No more than <paramref name="most"/>.
        /// </summary>
        private static float DepthBehind(Part part, List<int> face, Vector3 normal, float most)
        {
            Vector3 middle = Vector3.zero;
            foreach (int point in face)
                middle += part.Points[point] / face.Count;
            float depth = most;
            for (int i = -1; i < face.Count; i++)
            {
                Vector3 from = i < 0 ? middle : Vector3.Lerp(part.Points[face[i]], middle, 0.1f);
                for (int triangle = 0; triangle < part.TriangleCount; triangle++)
                {
                    if (Vector3.Dot(part.Normal(triangle), normal) < -0.1f && TryHit(part, triangle, from - normal * 0.002f, -normal, out float distance))
                        depth = Mathf.Min(depth, distance + 0.002f);
                }
            }
            return depth;
        }
    }
}
