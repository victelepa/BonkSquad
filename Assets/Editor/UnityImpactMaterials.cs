using UnityEditor;
using UnityEngine;

#if UNITY_6000_0_OR_NEWER
using ImpactPhysicsMaterial = UnityEngine.PhysicsMaterial;
#else
using ImpactPhysicsMaterial = UnityEngine.PhysicMaterial;
#endif

public static class UnityImpactMaterials
{
    private const string MaterialFolder = "Assets/ImpactMaterials";
    private const string PrefabFolder = "Assets/Prefabs";

    [MenuItem("Tools/Generate Simple Impact Assets")]
    private static void Generate()
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder))
            AssetDatabase.CreateFolder("Assets", "ImpactMaterials");

        Shader shader = Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("HDRP/Lit");
        if (shader == null) shader = Shader.Find("Standard");

        if (shader == null)
        {
            Debug.LogError("找不到可用的 Lit Shader。");
            return;
        }

        CreateMaterial("TowerStoneLight", new Color32(182, 192, 194, 255), shader);
        CreateMaterial("TowerStoneDark", new Color32(88, 111, 121, 255), shader);
        CreateMaterial("TowerAccent", new Color32(191, 99, 78, 255), shader);
        CreateMaterial("TowerTrim", new Color32(221, 175, 98, 255), shader);
        CreateMaterial("Crate", new Color32(164, 112, 66, 255), shader);
        CreateMaterial("Barrier", new Color32(238, 121, 42, 255), shader);

        string physicsPath = MaterialFolder + "/LowBounce.physicMaterial";
        if (AssetDatabase.LoadAssetAtPath<ImpactPhysicsMaterial>(physicsPath) == null)
        {
            var physics = new ImpactPhysicsMaterial("LowBounce")
            {
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum,
                dynamicFriction = 0.35f,
                staticFriction = 0.5f
            };
            AssetDatabase.CreateAsset(physics, physicsPath);
        }

        if (!AssetDatabase.IsValidFolder(PrefabFolder))
            AssetDatabase.CreateFolder("Assets", "Prefabs");

        if (!PrefabExists("BlockTower_Decorated")) CreateTower();
        if (!PrefabExists("Crate")) CreateCrate();
        if (!PrefabExists("Barrier")) CreateBarrier();

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已生成材质和 Prefab；已有的同名资源不会被覆盖。");
    }

    private static void CreateMaterial(string name, Color color, Shader shader)
    {
        string path = MaterialFolder + "/" + name + ".mat";
        if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;

        var material = new Material(shader) { name = name };
        if (material.HasProperty("_BaseColor"))
            material.SetColor("_BaseColor", color);
        else
            material.color = color;

        AssetDatabase.CreateAsset(material, path);
    }

    private static bool PrefabExists(string name)
    {
        return AssetDatabase.LoadAssetAtPath<GameObject>(
            PrefabFolder + "/" + name + ".prefab") != null;
    }

    private static Material Look(string name)
    {
        return AssetDatabase.LoadAssetAtPath<Material>(
            MaterialFolder + "/" + name + ".mat");
    }

    private static ImpactPhysicsMaterial Surface
    {
        get
        {
            return AssetDatabase.LoadAssetAtPath<ImpactPhysicsMaterial>(
                MaterialFolder + "/LowBounce.physicMaterial");
        }
    }

    private static GameObject Part(
        Transform parent,
        string name,
        Vector3 position,
        Vector3 scale,
        Material material,
        bool collider = true)
    {
        var part = GameObject.CreatePrimitive(PrimitiveType.Cube);
        part.name = name;
        part.transform.SetParent(parent, false);
        part.transform.localPosition = position;
        part.transform.localScale = scale;

        if (material != null)
            part.GetComponent<Renderer>().sharedMaterial = material;

        if (collider)
            part.GetComponent<BoxCollider>().sharedMaterial = Surface;
        else
            Object.DestroyImmediate(part.GetComponent<BoxCollider>());

        return part;
    }

    private static void Decoration(
        Transform block,
        string name,
        Vector3 position,
        Vector3 size,
        Material material)
    {
        var part = Part(block, name, position, size, material, false);

        // 抵消方块自身的缩放，让装饰保持预期尺寸。
        part.transform.localPosition = new Vector3(
            position.x / block.localScale.x,
            position.y / block.localScale.y,
            position.z / block.localScale.z);

        part.transform.localScale = new Vector3(
            size.x / block.localScale.x,
            size.y / block.localScale.y,
            size.z / block.localScale.z);
    }

    private static void SavePrefab(GameObject root)
    {
        PrefabUtility.SaveAsPrefabAsset(
            root, PrefabFolder + "/" + root.name + ".prefab");

        Object.DestroyImmediate(root);
    }

    private static void CreateTower()
    {
        var root = new GameObject("BlockTower_Decorated");
        Material light = Look("TowerStoneLight");
        Material dark = Look("TowerStoneDark");
        Material accent = Look("TowerAccent");
        Material trim = Look("TowerTrim");

        // 2×2×6 个独立方块，撞击后可以逐块倒塌。
        for (int y = 0; y < 6; y++)
        for (int x = 0; x < 2; x++)
        for (int z = 0; z < 2; z++)
        {
            Material stone = y == 2 && x == z
                ? accent
                : (x + z + y) % 2 == 0 ? light : dark;

            var block = Part(
                root.transform,
                "Block_" + y + "_" + x + "_" + z,
                new Vector3(
                    (x - 0.5f) * 0.72f,
                    0.35f + y * 0.70f,
                    (z - 0.5f) * 0.72f),
                new Vector3(0.70f, 0.70f, 0.70f),
                stone);

            block.AddComponent<Rigidbody>().mass = 0.2f;

            float outerZ = z == 0 ? -0.358f : 0.358f;
            float outerX = x == 0 ? -0.358f : 0.358f;

            Decoration(
                block.transform, "FrontTrim",
                new Vector3(0, 0.17f, outerZ),
                new Vector3(0.5f, 0.055f, 0.018f),
                trim);

            Decoration(
                block.transform, "SideTrim",
                new Vector3(outerX, 0.17f, 0),
                new Vector3(0.018f, 0.055f, 0.5f),
                trim);

            if (y == 5)
            {
                Decoration(
                    block.transform, "Crown",
                    new Vector3(0, 0.41f, 0),
                    new Vector3(0.72f, 0.12f, 0.72f),
                    accent);

                Decoration(
                    block.transform, "CrownTip",
                    new Vector3(outerX * 0.64f, 0.55f, outerZ * 0.64f),
                    new Vector3(0.17f, 0.2f, 0.17f),
                    trim);
            }
        }

        SavePrefab(root);
    }

    private static void CreateCrate()
    {
        var root = new GameObject("Crate");

        Part(
            root.transform, "Box",
            new Vector3(0, 0.4f, 0),
            new Vector3(0.8f, 0.8f, 0.8f),
            Look("Crate"), false);

        Part(
            root.transform, "Lid",
            new Vector3(0, 0.83f, 0),
            new Vector3(0.9f, 0.08f, 0.9f),
            Look("Crate"), false);

        var hitbox = root.AddComponent<BoxCollider>();
        hitbox.center = new Vector3(0, 0.44f, 0);
        hitbox.size = new Vector3(0.9f, 0.88f, 0.9f);
        hitbox.sharedMaterial = Surface;

        root.AddComponent<Rigidbody>().mass = 0.4f;
        SavePrefab(root);
    }

    private static void CreateBarrier()
    {
        var root = new GameObject("Barrier");
        Material material = Look("Barrier");

        Part(root.transform, "LeftPost",
            new Vector3(-0.6f, 0.4f, 0),
            new Vector3(0.14f, 0.8f, 0.14f), material);

        Part(root.transform, "RightPost",
            new Vector3(0.6f, 0.4f, 0),
            new Vector3(0.14f, 0.8f, 0.14f), material);

        Part(root.transform, "Crossbar",
            new Vector3(0, 0.65f, 0),
            new Vector3(1.42f, 0.26f, 0.18f), material);

        Part(root.transform, "LeftFoot",
            new Vector3(-0.6f, 0.06f, 0),
            new Vector3(0.45f, 0.12f, 0.5f), material);

        Part(root.transform, "RightFoot",
            new Vector3(0.6f, 0.06f, 0),
            new Vector3(0.45f, 0.12f, 0.5f), material);

        root.AddComponent<Rigidbody>().mass = 0.6f;
        SavePrefab(root);
    }
}