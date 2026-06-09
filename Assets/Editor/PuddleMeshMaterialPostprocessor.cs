#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

public sealed class PuddleMeshMaterialPostprocessor : AssetPostprocessor
{
    private const string PuddleFolder = "Assets/Models/Liquid/Puddles/";
    private const string ThinMeshMaterialPath = "Assets/Materials/Liquid/Mesh/MAT_WaterPuddle_ThinMesh.mat";

    private static bool IsGeneratedPuddleMesh(string path)
    {
        return path.StartsWith(PuddleFolder, StringComparison.Ordinal)
            && path.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase)
            && path.IndexOf("WaterPuddle_", StringComparison.Ordinal) >= 0;
    }

    private Material OnAssignMaterialModel(Material material, Renderer renderer)
    {
        if (!IsGeneratedPuddleMesh(assetPath))
        {
            return null;
        }

        var thinMeshMaterial = AssetDatabase.LoadAssetAtPath<Material>(ThinMeshMaterialPath);
        return thinMeshMaterial != null ? thinMeshMaterial : null;
    }
}
#endif
