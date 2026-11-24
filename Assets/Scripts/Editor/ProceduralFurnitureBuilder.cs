using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 실사 사진에 자주 보이는 가구(책장·골판지 상자·흰 수납함)를 프리미티브로 만들어 프리팹 저장.
/// 메뉴: Tools/Furniture/Build Procedural Furniture → Assets/Prefabs/Furniture/
/// </summary>
public static class ProceduralFurnitureBuilder
{
    const string Dir = "Assets/Prefabs/Furniture";
    const string MatDir = "Assets/Prefabs/Furniture/Materials";

    [MenuItem("Tools/Furniture/Build Procedural Furniture")]
    public static string BuildAll()
    {
        if (!AssetDatabase.IsValidFolder(Dir)) AssetDatabase.CreateFolder("Assets/Prefabs", "Furniture");
        if (!AssetDatabase.IsValidFolder(MatDir)) AssetDatabase.CreateFolder(Dir, "Materials");
        var made = new List<string>();
        made.Add(Bookshelf("Bookshelf_Tall", 0.8f, 1.8f, 0.3f, 5, 11));
        made.Add(Bookshelf("Bookshelf_Low", 1.2f, 0.9f, 0.32f, 2, 23));
        made.Add(Box("Box_Cardboard_A", new Vector3(0.45f, 0.32f, 0.35f), Mat("Cardboard", new Color(0.62f, 0.46f, 0.30f), 0.15f)));
        made.Add(Box("Box_Cardboard_B", new Vector3(0.6f, 0.45f, 0.4f), Mat("Cardboard", new Color(0.62f, 0.46f, 0.30f), 0.15f)));
        made.Add(Bin("Bin_White", new Vector3(0.5f, 0.55f, 0.4f)));
        made.Add(FromModel("WoodenTable", "Assets/Models/wooden_table_02_4k.fbx"));
        AssetDatabase.SaveAssets();
        return string.Join(", ", made);
    }

    static Material Mat(string name, Color c, float smooth)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        EditorUtility.SetDirty(m);
        return m;
    }

    static GameObject Part(Transform parent, string name, Vector3 center, Vector3 size, Material mat)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        Object.DestroyImmediate(go.GetComponent<Collider>());
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = center;
        go.transform.localScale = size;
        go.GetComponent<Renderer>().sharedMaterial = mat;
        return go;
    }

    static string Save(GameObject root, Vector3 size)
    {
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, size.y / 2f, 0f);
        col.size = size;
        string path = $"{Dir}/{root.name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return path;
    }

    static string Bookshelf(string name, float w, float h, float d, int shelves, int seed)
    {
        var rng = new System.Random(seed);
        var wood = Mat("ShelfWood", new Color(0.55f, 0.40f, 0.26f), 0.25f);
        var bookMats = new[]
        {
            Mat("Book_Red", new Color(0.55f, 0.12f, 0.10f), 0.3f), Mat("Book_Blue", new Color(0.12f, 0.20f, 0.45f), 0.3f),
            Mat("Book_Green", new Color(0.15f, 0.35f, 0.18f), 0.3f), Mat("Book_White", new Color(0.85f, 0.84f, 0.80f), 0.3f),
            Mat("Book_Black", new Color(0.08f, 0.08f, 0.08f), 0.3f), Mat("Book_Yellow", new Color(0.75f, 0.62f, 0.20f), 0.3f),
        };
        var root = new GameObject(name);
        float t = 0.02f;
        Part(root.transform, "Side_L", new Vector3(-w / 2 + t / 2, h / 2, 0), new Vector3(t, h, d), wood);
        Part(root.transform, "Side_R", new Vector3(w / 2 - t / 2, h / 2, 0), new Vector3(t, h, d), wood);
        Part(root.transform, "Back", new Vector3(0, h / 2, d / 2 - 0.005f), new Vector3(w, h, 0.01f), wood);
        float step = (h - t) / shelves;
        for (int s = 0; s <= shelves; s++)
            Part(root.transform, "Shelf_" + s, new Vector3(0, t / 2 + s * step, 0), new Vector3(w - 2 * t, t, d), wood);
        for (int s = 0; s < shelves; s++)
        {
            float x = -w / 2 + t + 0.01f;
            while (x < w / 2 - t - 0.05f)
            {
                if (rng.NextDouble() < 0.12) { x += 0.06f; continue; }  // 빈 칸
                float bw = 0.02f + (float)rng.NextDouble() * 0.04f;
                float bh = step * (0.55f + (float)rng.NextDouble() * 0.35f);
                float bd = d * (0.7f + (float)rng.NextDouble() * 0.2f);
                Part(root.transform, "Book", new Vector3(x + bw / 2, t + s * step + bh / 2, -d / 2 + bd / 2 + 0.01f), new Vector3(bw, bh, bd), bookMats[rng.Next(bookMats.Length)]);
                x += bw + 0.003f;
            }
        }
        return Save(root, new Vector3(w, h, d));
    }

    // 모델(fbx)에서 프리팹 생성: 바닥 y=0 정렬 + 전체 bounds BoxCollider
    static string FromModel(string name, string modelPath)
    {
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
        if (model == null) return "missing " + modelPath;
        var root = new GameObject(name);
        var inst = (GameObject)PrefabUtility.InstantiatePrefab(model);
        inst.transform.SetParent(root.transform, false);
        var rs = inst.GetComponentsInChildren<Renderer>();
        if (rs.Length == 0) { Object.DestroyImmediate(root); return "no renderer " + modelPath; }
        Bounds b = rs[0].bounds; foreach (var r in rs) b.Encapsulate(r.bounds);
        inst.transform.localPosition = new Vector3(-b.center.x, -b.min.y, -b.center.z);
        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0f, b.size.y / 2f, 0f);
        col.size = b.size;
        string path = $"{Dir}/{name}.prefab";
        PrefabUtility.SaveAsPrefabAsset(root, path);
        Object.DestroyImmediate(root);
        return path;
    }

    static string Box(string name, Vector3 size, Material mat)
    {
        var root = new GameObject(name);
        Part(root.transform, "Body", new Vector3(0, size.y / 2, 0), size, mat);
        var tape = Mat("Tape", new Color(0.72f, 0.60f, 0.42f), 0.5f);
        Part(root.transform, "Tape", new Vector3(0, size.y + 0.001f, 0), new Vector3(0.05f, 0.002f, size.z + 0.002f), tape);
        return Save(root, size);
    }

    static string Bin(string name, Vector3 size)
    {
        var white = Mat("BinWhite", new Color(0.88f, 0.88f, 0.86f), 0.55f);
        var grey = Mat("BinGrey", new Color(0.55f, 0.56f, 0.57f), 0.4f);
        var root = new GameObject(name);
        Part(root.transform, "Body", new Vector3(0, size.y / 2, 0), size, white);
        Part(root.transform, "Lid", new Vector3(0, size.y + 0.015f, 0), new Vector3(size.x + 0.02f, 0.03f, size.z + 0.02f), white);
        Part(root.transform, "Label", new Vector3(0, size.y * 0.6f, -size.z / 2 - 0.001f), new Vector3(size.x * 0.5f, size.y * 0.2f, 0.002f), grey);
        return Save(root, size + new Vector3(0.02f, 0.03f, 0.02f));
    }
}
