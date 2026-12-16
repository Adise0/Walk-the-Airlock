using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace WTA.Ships.Editor
{
    /// <summary>
    /// Builds a ship's colliders from its model, out of boxes and convex pieces only, because
    /// magboots can't stand on anything else. Run it from the menu "Walk the Airlock" after a
    /// model was exported again; it replaces what it made before and touches nothing else.
    /// The fixed parts of the model get their colliders under "Hull/Collision", one object per
    /// part of the model. Every moving or usable part gets one box on itself, so it can move with
    /// it. Lights, buttons and pieces too small or flat to matter get none. Narrow pieces, like
    /// railings, go on an object of their own marked <see cref="NoBootGrip"/>.
    /// It expects the ship prefab to have the model under "Hull/Model". Convex pieces are saved
    /// next to the prefab, in the Collision folder. Editor only.
    /// New in the slice: the PoC's ships were made of boxes to begin with.
    /// </summary>
    public static class ShipCollisionBuilder
    {
        /// <summary>
        /// Where the convex pieces are saved.
        /// </summary>
        private const string MeshFolder = "Assets/_Project/Prefabs/Collision";

        /// <summary>
        /// Depth given to a wall that is only a surface, in metres.
        /// </summary>
        private const float WallThickness = 0.25f;

        /// <summary>
        /// Pieces smaller than this in every direction get no collider, in metres.
        /// </summary>
        private const float SmallestPiece = 0.3f;

        /// <summary>
        /// Pieces flatter than this get no collider: stripes, signs and screens, in metres.
        /// </summary>
        private const float FlattestPiece = 0.045f;

        /// <summary>
        /// Short sticks thinner than this get no collider, in metres. Railings have their bars to
        /// stop people; their posts only narrow the way past the end of one.
        /// </summary>
        private const float ThinnestStick = 0.11f;

        /// <summary>
        /// Sticks longer than this get one however thin they are, in metres.
        /// </summary>
        private const float ShortStick = 1.1f;

        /// <summary>
        /// Pieces narrower than this in two directions are no place to stand, in metres: railings,
        /// ladders, pipes, posts and door frames. Magboots don't hold on them.
        /// </summary>
        private const float NarrowestFloor = 0.5f;

        /// <summary>
        /// Trim is fitted onto walls and around doorways, often as one piece that is wide only
        /// because it goes around something, so each of its boxes is judged by itself.
        /// </summary>
        private const string Trim = "Interior_Trim";

        /// <summary>
        /// Parts of the model nobody bumps into.
        /// </summary>
        private static readonly string[] _skipped = { "Interior_Lights", "Hull_NavLights", "_Btn", "_Wheel", "_Cover", "_Cable" };

        /// <summary>
        /// Parts that move or are used: one box each, on the part itself.
        /// </summary>
        private static readonly string[] _single = { "AIRLOCK_", "DOOR_", "HATCH_", "HACK_", "PANEL_", "SEAT_", "TURRET_", "CRANE_", "CONTAINER_" };

        /// <summary>
        /// Parts that are walls around something, so they mustn't be filled in.
        /// </summary>
        private static readonly string[] _walls = { "Hull_Shell", "Hull_Armor", "Interior_" };

        /// <summary>
        /// Start of the names of everything outside. Pieces there can go around the whole ship, like
        /// its ribs, so any with an empty middle isn't filled in either.
        /// </summary>
        private const string Outside = "Hull_";

        /// <summary>
        /// Rebuilds the hauler's colliders.
        /// </summary>
        [MenuItem("Walk the Airlock/Rebuild hauler collision")]
        private static void RebuildHauler()
        {
            Rebuild("Assets/_Project/Prefabs/Hauler.prefab");
        }

        /// <summary>
        /// Rebuilds the crew ship's colliders.
        /// </summary>
        [MenuItem("Walk the Airlock/Rebuild crew ship collision")]
        private static void RebuildCrewShip()
        {
            Rebuild("Assets/_Project/Prefabs/PlayerShip.prefab");
        }

        /// <summary>
        /// Rebuilds the colliders of one ship prefab and saves it. Returns a line per part of the
        /// model saying what it got, which is also logged.
        /// </summary>
        public static string Rebuild(string prefabPath)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                string report = Build(root, $"{MeshFolder}/{root.name}Collision.asset");
                PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
                Debug.Log($"[ShipCollisionBuilder] {root.name}\n{report}");
                return report;
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        /// <summary>
        /// Builds every collider of an opened ship prefab.
        /// </summary>
        private static string Build(GameObject root, string meshPath)
        {
            Transform hull = root.transform.Find("Hull");
            Transform model = hull.Find("Model");
            Transform old = hull.Find("Collision");
            if (old != null)
                Object.DestroyImmediate(old.gameObject);
            Transform collision = new GameObject("Collision").transform;
            collision.SetParent(hull, false);

            List<Mesh> meshes = new();
            List<string> report = new();
            foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
            {
                string name = filter.name;
                if (_skipped.Any(name.Contains))
                    continue;
                if (_single.Any(name.StartsWith))
                {
                    if (!filter.TryGetComponent(out BoxCollider box))
                        box = filter.gameObject.AddComponent<BoxCollider>();
                    box.center = filter.sharedMesh.bounds.center;
                    box.size = filter.sharedMesh.bounds.size;
                    if (Middle(box.size) < NarrowestFloor && !filter.TryGetComponent(out NoBootGrip _))
                        filter.gameObject.AddComponent<NoBootGrip>();
                    continue;
                }
                report.Add(BuildFixed(filter, root.transform, collision, meshes));
            }
            SaveMeshes(meshes, meshPath);
            report.Add($"total boxes {collision.GetComponentsInChildren<BoxCollider>().Length}, convex {meshes.Count}");
            return string.Join("\n", report);
        }

        /// <summary>
        /// Builds the colliders of one fixed part of the model on a new object under the collision
        /// root, and says how many of each kind it made.
        /// </summary>
        private static string BuildFixed(MeshFilter filter, Transform ship, Transform collision, List<Mesh> meshes)
        {
            GameObject holder = new(filter.name);
            holder.transform.SetParent(collision, false);
            GameObject narrow = new($"{filter.name}_NoGrip");
            narrow.transform.SetParent(collision, false);
            narrow.AddComponent<NoBootGrip>();
            bool trim = filter.name == Trim;
            Matrix4x4 toShip = ship.worldToLocalMatrix * filter.transform.localToWorldMatrix;
            Vector3[] vertices = filter.sharedMesh.vertices.Select(vertex => toShip.MultiplyPoint3x4(vertex)).ToArray();
            bool walls = _walls.Any(filter.name.StartsWith);
            bool outside = filter.name.StartsWith(Outside);
            int whole = 0;
            int cut = 0;
            int slabs = 0;
            int skipped = 0;
            foreach (MeshPieces.Part part in MeshPieces.Split(vertices, filter.sharedMesh.triangles))
            {
                Vector3 size = part.Bounds.size;
                bool convex = MeshPieces.IsConvex(part);
                bool hollow = walls || outside && !convex && !MeshPieces.IsInside(part, part.Bounds.center);
                float shortest = Mathf.Min(size.x, Mathf.Min(size.y, size.z));
                float longest = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                float middle = Middle(size);
                bool stick = middle < ThinnestStick && longest < ShortStick;
                if (longest < SmallestPiece || stick || shortest < FlattestPiece && !hollow)
                {
                    skipped++;
                }
                else if (convex)
                {
                    AddPiece(middle < NarrowestFloor ? narrow : holder, part.Points, meshes);
                    whole++;
                }
                else if (MeshPieces.IsSquare(part) && MeshPieces.IsClosed(part))
                {
                    foreach (Bounds box in MeshPieces.CutIntoBoxes(part))
                        AddBox(trim && Middle(box.size) < NarrowestFloor || middle < NarrowestFloor ? narrow : holder, box);
                    cut++;
                }
                else if (hollow)
                {
                    foreach (Vector3[] slab in MeshPieces.CutIntoSlabs(part, WallThickness))
                        AddPiece(holder, slab, meshes);
                    slabs++;
                }
                else
                {
                    AddPiece(middle < NarrowestFloor ? narrow : holder, part.Points, meshes);
                    whole++;
                }
            }
            int noGrip = narrow.GetComponents<Collider>().Length;
            if (noGrip == 0)
                Object.DestroyImmediate(narrow);
            return $"{filter.name}: {holder.GetComponents<BoxCollider>().Length} boxes, {holder.GetComponents<MeshCollider>().Length} convex, {noGrip} without grip (whole {whole}, cut {cut}, hollow {slabs}, skipped {skipped})";
        }

        /// <summary>
        /// The size in the direction that is neither the longest nor the shortest.
        /// </summary>
        private static float Middle(Vector3 size)
        {
            return size.x + size.y + size.z - Mathf.Min(size.x, Mathf.Min(size.y, size.z)) - Mathf.Max(size.x, Mathf.Max(size.y, size.z));
        }

        /// <summary>
        /// Adds a box collider for points that form a box, or a convex one around them.
        /// </summary>
        private static void AddPiece(GameObject holder, IReadOnlyList<Vector3> points, List<Mesh> meshes)
        {
            if (MeshPieces.IsBox(points, out Bounds box))
            {
                AddBox(holder, box);
                return;
            }
            Mesh mesh = new() { name = $"{holder.name}_{meshes.Count}" };
            mesh.SetVertices(points.ToArray());
            int[] fan = new int[(points.Count - 2) * 3];
            for (int i = 0; i < points.Count - 2; i++)
            {
                fan[i * 3 + 1] = i + 1;
                fan[i * 3 + 2] = i + 2;
            }
            mesh.SetTriangles(fan, 0);
            mesh.RecalculateBounds();
            meshes.Add(mesh);
            MeshCollider piece = holder.AddComponent<MeshCollider>();
            piece.convex = true;
            piece.sharedMesh = mesh;
        }

        /// <summary>
        /// Adds a box collider.
        /// </summary>
        private static void AddBox(GameObject holder, Bounds bounds)
        {
            BoxCollider box = holder.AddComponent<BoxCollider>();
            box.center = bounds.center;
            box.size = bounds.size;
        }

        /// <summary>
        /// Saves the convex pieces in one asset, replacing the one from before.
        /// </summary>
        private static void SaveMeshes(List<Mesh> meshes, string path)
        {
            if (!AssetDatabase.IsValidFolder(MeshFolder))
                AssetDatabase.CreateFolder("Assets/_Project/Prefabs", "Collision");
            AssetDatabase.DeleteAsset(path);
            for (int i = 0; i < meshes.Count; i++)
            {
                if (i == 0)
                    AssetDatabase.CreateAsset(meshes[i], path);
                else
                    AssetDatabase.AddObjectToAsset(meshes[i], path);
            }
            AssetDatabase.SaveAssets();
        }
    }
}
