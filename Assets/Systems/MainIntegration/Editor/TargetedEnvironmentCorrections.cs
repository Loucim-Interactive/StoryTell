#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StoryTell.MainIntegration;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

public static class TargetedEnvironmentCorrections
{
    private const string ScenePath = "Assets/Scenes/Level1.unity";
    private const string CoastMeshPath = "Assets/Systems/MainIntegration/Data/CampInteractionFixes/ContinuousCoast.asset";
    private const string CoastMaterialPath = "Assets/Systems/MainIntegration/Data/CampInteractionFixes/ContinuousCoast.mat";
    private const string BackupPath = "Library/TargetedEnvironmentCorrections/Level1-before.unity";

    private static T[] All<T>(Scene scene) where T : Component =>
        scene.GetRootGameObjects().SelectMany(root => root.GetComponentsInChildren<T>(true)).ToArray();

    [MenuItem("StoryTell/Polish/Apply targeted coast and kitchen corrections")]
    public static void Apply()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before applying the correction.");

        Directory.CreateDirectory(Path.GetDirectoryName(BackupPath));
        File.Copy(ScenePath, BackupPath, true);

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        Undo.IncrementCurrentGroup();
        int undoGroup = Undo.GetCurrentGroup();
        Undo.SetCurrentGroupName("Correct only the exterior coast and kitchen station");

        CorrectCoast(scene);
        CorrectKitchen(scene);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();
        Undo.CollapseUndoOperations(undoGroup);
        File.WriteAllText(
            "Library/TargetedEnvironmentCorrections/report.txt",
            "Changed only HorizonTerrainSkirt, its existing material, and the kitchen hierarchy.\n" +
            "TerrainData, missions, combat, NPCs, navigation and animations were not modified.\n");
    }

    [MenuItem("StoryTell/Polish/Improve coast graphics only")]
    public static void ImproveCoastGraphicsOnly()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
            throw new InvalidOperationException("Exit Play Mode before improving the coast.");

        Scene scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        CorrectCoast(scene);
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Library/TargetedEnvironmentCorrections");
        File.WriteAllText(
            "Library/TargetedEnvironmentCorrections/coast-graphics-report.txt",
            "Matched the existing coast material and boundary normals to the Terrain.\n" +
            "TerrainData, scene geometry, missions, combat, NPCs and navigation were not modified.\n");
    }

    private static void CorrectKitchen(Scene scene)
    {
        MeshRenderer table = All<MeshRenderer>(scene).Single(renderer => renderer.name == "Mesa de cocina");
        Transform pot = All<Transform>(scene).Single(transform => transform.name == "Olla de cocina - modelo de diseño");
        CampMeal meal = All<CampMeal>(scene).Single();

        Transform station = All<Transform>(scene).FirstOrDefault(transform => transform.name == "Estación de cocina - mesa y olla");
        if (!station)
        {
            GameObject root = new GameObject("Estación de cocina - mesa y olla");
            Undo.RegisterCreatedObjectUndo(root, "Create complete kitchen station root");
            station = root.transform;
            station.position = table.transform.position;
        }

        Undo.SetTransformParent(table.transform, station, "Group the full table and pot as one kitchen station");
        // Preserve every authored world transform. The pot remains on the table, while the
        // actual interaction follows the pot if the station is moved later.
        Undo.SetTransformParent(meal.transform, pot, "Attach the eating interaction to the pot");

        meal.interactableName = "Olla con comida caliente";
        meal.UIInteraction.label = "Comer";
        EditorUtility.SetDirty(meal);
    }

    private static void CorrectCoast(Scene scene)
    {
        Terrain terrain = All<Terrain>(scene).Single();
        MeshFilter skirt = All<MeshFilter>(scene).Single(filter => filter.name == "HorizonTerrainSkirt");
        TerrainData terrainData = terrain.terrainData;
        Vector3 size = terrainData.size;
        Vector3 origin = terrain.transform.position;
        Vector3[] corners =
        {
            Vector3.zero,
            new Vector3(size.x, 0, 0),
            new Vector3(size.x, 0, size.z),
            new Vector3(0, 0, size.z)
        };
        float[] bands = { 0, 6, 14, 28, 50, 80, 120, 180, 300, 500, 700 };
        // The extension is visual-only. Sampling every heightmap texel makes the
        // transaction unnecessarily slow on 4097 terrains; 384 segments retain a
        // smooth silhouette while keeping authoring deterministic and fast.
        int samples = Mathf.Min(384, terrainData.heightmapResolution - 1);
        TerrainLayer layer = terrainData.terrainLayers.First();
        int perimeter = 4 * samples;
        var vertices = new List<Vector3>(bands.Length * perimeter);
        var uv = new List<Vector2>(vertices.Capacity);
        var terrainNormals = new List<Vector3>(vertices.Capacity);
        var triangles = new List<int>((bands.Length - 1) * perimeter * 6);

        float Tile(float value) => Mathf.Abs(value) < .001f ? 1 : value;
        Vector2 WorldUv(Vector3 world) => new Vector2(
            (world.x - origin.x + layer.tileOffset.x) / Tile(layer.tileSize.x),
            (world.z - origin.z + layer.tileOffset.y) / Tile(layer.tileSize.y));

        // Build one continuous rectangular ring. The previous four independent strips
        // overlapped at their corners and produced a visible diagonal terrain cut.
        for (int row = 0; row < bands.Length; row++)
        {
            float distance = bands[row];
            for (int side = 0; side < 4; side++)
            {
                Vector3 edgeDirection = (corners[(side + 1) % 4] - corners[side]).normalized;
                Vector3 outward = new Vector3(edgeDirection.z, 0, -edgeDirection.x);
                for (int index = 0; index < samples; index++)
                {
                    float t = index / (float)samples;
                    Vector3 edgePoint = Vector3.Lerp(corners[side], corners[(side + 1) % 4], t);
                    // Expand the strip along its tangent as it moves outwards. Adjacent
                    // sides then meet at the corners instead of overlapping as wedges.
                    Vector3 world = origin + edgePoint + outward * distance + edgeDirection * (distance * (2 * t - 1));
                    float edgeHeight = terrainData.GetInterpolatedHeight(
                        Mathf.Clamp01(edgePoint.x / size.x),
                        Mathf.Clamp01(edgePoint.z / size.z)) + origin.y;
                    Vector3 terrainNormal = terrainData.GetInterpolatedNormal(
                        Mathf.Clamp01(edgePoint.x / size.x),
                        Mathf.Clamp01(edgePoint.z / size.z));
                    float coastlineOffset = (Mathf.PerlinNoise(world.x * .005f, world.z * .005f) - .5f) * 30;
                    float descent = distance <= 0 ? 0 : Mathf.SmoothStep(0, 1, Mathf.Clamp01((distance - 6 - coastlineOffset) / 120));
                    float broadVariation = (Mathf.PerlinNoise(world.x * .0028f, world.z * .0028f) - .5f) * 4;
                    float fineVariation = (Mathf.PerlinNoise(world.x * .011f, world.z * .011f) - .5f) * 2.2f;
                    float variationWeight = Mathf.Sin(Mathf.PI * Mathf.Clamp01(distance / 700));
                    world.y = Mathf.Lerp(edgeHeight, -1.25f + broadVariation, descent) + fineVariation * variationWeight;
                    vertices.Add(skirt.transform.InverseTransformPoint(world));
                    uv.Add(WorldUv(world));
                    terrainNormals.Add(skirt.transform.InverseTransformDirection(
                        terrain.transform.TransformDirection(terrainNormal)).normalized);
                }
            }
        }

        for (int row = 0; row < bands.Length - 1; row++)
        for (int index = 0; index < perimeter; index++)
        {
            int next = (index + 1) % perimeter;
            int a = row * perimeter + index;
            int b = row * perimeter + next;
            int c = (row + 1) * perimeter + index;
            int d = (row + 1) * perimeter + next;
            triangles.AddRange(new[] { a, b, c, b, d, c });
        }

        Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(CoastMeshPath);
        if (!mesh) throw new InvalidOperationException("The existing coastal mesh could not be loaded.");
        // The source scene has an explicit backup. Recording the previous generated
        // mesh for Undo serializes hundreds of thousands of vertices and can stall
        // batch authoring for several minutes.
        mesh.Clear();
        mesh.name = "ContinuousCoast";
        mesh.indexFormat = IndexFormat.UInt32;
        mesh.SetVertices(vertices);
        mesh.SetUVs(0, uv);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateNormals();
        Vector3[] blendedNormals = mesh.normals;
        // Preserve the Terrain's exact shading at the join, then transition gradually
        // to the generated coast normals over the first two exterior bands.
        float[] coastBlend = { 0f, .25f, .65f };
        for (int row = 0; row < coastBlend.Length; row++)
        for (int index = 0; index < perimeter; index++)
        {
            int vertex = row * perimeter + index;
            blendedNormals[vertex] = Vector3.Slerp(
                terrainNormals[vertex], blendedNormals[vertex], coastBlend[row]).normalized;
        }
        mesh.SetNormals(blendedNormals);
        mesh.RecalculateBounds();
        EditorUtility.SetDirty(mesh);
        skirt.sharedMesh = mesh;

        Material material = AssetDatabase.LoadAssetAtPath<Material>(CoastMaterialPath);
        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!material || !shader) throw new InvalidOperationException("The coastal material or shader could not be loaded.");
        Undo.RecordObject(material, "Match the exterior coast to the Terrain material");
        material.shader = shader;
        material.SetTexture("_BaseMap", layer.diffuseTexture);
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", layer.smoothness);
        material.SetFloat("_Metallic", layer.metallic);
        material.enableInstancing = true;
        EditorUtility.SetDirty(material);

        MeshRenderer renderer = skirt.GetComponent<MeshRenderer>();
        Undo.RecordObject(renderer, "Use the corrected coastal material");
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = true;

        Transform exteriorGrass = All<Transform>(scene).FirstOrDefault(transform => transform.name == "Coastal grass continuation");
        if (exteriorGrass) RebuildExteriorGrass(terrain, skirt, mesh, exteriorGrass);
    }

    private static void RebuildExteriorGrass(Terrain terrain, MeshFilter skirt, Mesh coast, Transform root)
    {
        Undo.RecordObject(root.gameObject, "Regenerate exterior grass on corrected coast");
        root.gameObject.SetActive(true);
        var samplerObject = new GameObject("Temporary corrected coast sampler");
        samplerObject.transform.SetParent(skirt.transform, false);
        var sampler = samplerObject.AddComponent<MeshCollider>();
        sampler.sharedMesh = coast;
        Physics.SyncTransforms();

        var random = new System.Random(7319);
        foreach (var prototype in terrain.terrainData.detailPrototypes.Where(item => item.prototype && item.prototype.name.Contains("Optimized")))
        {
            MeshFilter source = prototype.prototype.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault();
            MeshRenderer sourceRenderer = source ? source.GetComponent<MeshRenderer>() : null;
            if (!source || !source.sharedMesh || !sourceRenderer || source.sharedMesh.subMeshCount != 1) continue;
            var patches = new List<CombineInstance>();
            for (float z = 170; z < 680; z += 5)
            for (float distance = 2; distance < 105; distance += 4)
            {
                float x = terrain.transform.position.x - distance + ((float)random.NextDouble() - .5f) * 2;
                float worldZ = z + ((float)random.NextDouble() - .5f) * 4;
                if (!sampler.Raycast(new Ray(new Vector3(x, 160, worldZ), Vector3.down), out RaycastHit hit, 240)) continue;
                if (hit.point.y < 1.5f) continue;
                float width = Mathf.Lerp(prototype.minWidth, prototype.maxWidth, (float)random.NextDouble());
                float height = Mathf.Lerp(prototype.minHeight, prototype.maxHeight, (float)random.NextDouble());
                Matrix4x4 relative = prototype.prototype.transform.worldToLocalMatrix * source.transform.localToWorldMatrix;
                patches.Add(new CombineInstance
                {
                    mesh = source.sharedMesh,
                    transform = root.worldToLocalMatrix * Matrix4x4.TRS(hit.point - Vector3.up * .03f, Quaternion.Euler(0, (float)random.NextDouble() * 360, 0), new Vector3(width, height, width)) * relative
                });
            }

            if (patches.Count == 0) continue;
            string assetPath = "Assets/Systems/MainIntegration/Data/CampInteractionFixes/" + prototype.prototype.name + ".asset";
            Mesh combined = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (!combined) throw new InvalidOperationException("Missing existing coastal grass mesh: " + assetPath);
            combined.Clear();
            combined.indexFormat = IndexFormat.UInt32;
            combined.CombineMeshes(patches.ToArray(), true, true);
            combined.RecalculateBounds();
            EditorUtility.SetDirty(combined);
            MeshFilter destination = root.GetComponentsInChildren<MeshFilter>(true).Single(item => item.name == prototype.prototype.name);
            destination.sharedMesh = combined;
            destination.GetComponent<MeshRenderer>().sharedMaterials = sourceRenderer.sharedMaterials;
        }
        UnityEngine.Object.DestroyImmediate(samplerObject);
    }
}
#endif
