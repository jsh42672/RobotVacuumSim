using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;

public class LiquidManagerTests
{
    [Test]
    public void SpawnHeightOffsetExposesNegativeInspectorRange()
    {
        FieldInfo field = typeof(LiquidManager).GetField(nameof(LiquidManager.spawnHeightOffset));

        Assert.NotNull(field);
        UnityEngine.RangeAttribute range = field.GetCustomAttribute<UnityEngine.RangeAttribute>();
        Assert.NotNull(range);
        Assert.LessOrEqual(range.min, -0.02f);
        Assert.GreaterOrEqual(range.max, 0.02f);
    }

    [Test]
    public void LimitToEarlyNavPathCandidates_UsesFrontPartOfRoute()
    {
        var manager = new GameObject("LiquidManager_Test").AddComponent<LiquidManager>();
        try {
            manager.preferEarlyNavPathCandidates = true;
            manager.navPathEarlyCandidateFraction = 0.25f;
            manager.navPathMinimumCandidateCount = 2;

            var candidates = new List<Vector3>();
            for (int i = 0; i < 12; i++)
                candidates.Add(new Vector3(i, 0f, 0f));

            MethodInfo method = typeof(LiquidManager).GetMethod(
                "BuildPreferredNavPathCandidatePool",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(method);
            var result = (List<Vector3>)method.Invoke(manager, new object[] { candidates });

            Assert.AreEqual(3, result.Count);
            Assert.AreEqual(0f, result[0].x);
            Assert.AreEqual(2f, result[2].x);
        }
        finally {
            Object.DestroyImmediate(manager.gameObject);
        }
    }
}
