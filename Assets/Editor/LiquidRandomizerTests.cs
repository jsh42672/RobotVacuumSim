using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using System.Collections.Generic;
using System.Linq;

public class LiquidManagerTests
{
    [Test]
    public void SurfaceClearanceMatchesCaptureHeight()
    {
        // 데이터 캡처(EvalSetCaptureRunner.ViewportToFloor)는 바닥 위 0.5cm 에 액체를 놓는다
        var manager = new GameObject("LiquidManager_Test").AddComponent<LiquidManager>();
        try {
            Assert.AreEqual(0.005f, manager.surfaceClearance, 1e-6f);
        }
        finally {
            Object.DestroyImmediate(manager.gameObject);
        }
    }

    [Test]
    public void BuildNavPathCandidateSegments_SplitsOrderedCandidatesIntoBalancedContiguousSegments()
    {
        var manager = new GameObject("LiquidManager_Test").AddComponent<LiquidManager>();
        try {
            manager.navPathSegmentCount = 3;

            var candidates = new List<Vector3>();
            for (int i = 0; i < 10; i++)
                candidates.Add(new Vector3(i, 0f, 0f));

            MethodInfo method = typeof(LiquidManager).GetMethod(
                "BuildNavPathCandidateSegments",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(method);
            var result = (List<List<Vector3>>)method.Invoke(manager, new object[] { candidates });

            Assert.AreEqual(3, result.Count);
            CollectionAssert.AreEqual(new[] { 4, 3, 3 }, result.Select(segment => segment.Count).ToArray());
            CollectionAssert.AreEqual(new[] { 0f, 1f, 2f, 3f }, result[0].Select(v => v.x).ToArray());
            CollectionAssert.AreEqual(new[] { 4f, 5f, 6f }, result[1].Select(v => v.x).ToArray());
            CollectionAssert.AreEqual(new[] { 7f, 8f, 9f }, result[2].Select(v => v.x).ToArray());
        }
        finally {
            Object.DestroyImmediate(manager.gameObject);
        }
    }

    [Test]
    public void BuildSegmentVisitOrder_PrefersLeastUsedSegmentsFirst()
    {
        var manager = new GameObject("LiquidManager_Test").AddComponent<LiquidManager>();
        try {
            MethodInfo method = typeof(LiquidManager).GetMethod(
                "BuildSegmentVisitOrder",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(method);
            var result = (List<int>)method.Invoke(manager, new object[] { new[] { 2, 0, 1, 0 } });

            CollectionAssert.AreEqual(new[] { 1, 3, 2, 0 }, result);
        }
        finally {
            Object.DestroyImmediate(manager.gameObject);
        }
    }

    [Test]
    public void TryPickSegmentedNavPathPosition_FallsBackToAnotherSegmentWhenFirstChoiceIsBlocked()
    {
        var manager = new GameObject("LiquidManager_Test").AddComponent<LiquidManager>();
        try {
            manager.navPathPointRadius = 0f;
            manager.minDistanceBetweenLiquids = 1.5f;
            manager.roomCenter = Vector3.zero;
            manager.roomSize = new Vector2(7f, 7f);
            manager.wallMargin = 0f;
            manager.navPathMargin = 0f;

            var segments = new List<List<Vector3>> {
                new() { new Vector3(0f, 0f, 0f) },
                new() { new Vector3(2f, 0f, 0f) },
                new() { new Vector3(3f, 0f, 0f) }
            };
            int[] usage = { 0, 1, 1 };
            var placedPositions = new List<Vector3> { new Vector3(0f, 0f, 0f) };

            MethodInfo method = typeof(LiquidManager).GetMethod(
                "TryPickSegmentedNavPathPosition",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(method);
            object[] args = { segments, usage, placedPositions, null };
            bool found = (bool)method.Invoke(manager, args);

            Assert.IsTrue(found);
            var picked = (Vector3)args[3];
            float floorY = manager.floorRenderer != null ? manager.floorRenderer.bounds.max.y : 0f;
            Assert.AreEqual(2f, picked.x, 1e-5f);
            Assert.AreEqual(floorY + manager.surfaceClearance, picked.y, 1e-5f);
            Assert.AreEqual(0f, picked.z, 1e-5f);
            CollectionAssert.AreEqual(new[] { 0, 2, 1 }, usage);
        }
        finally {
            Object.DestroyImmediate(manager.gameObject);
        }
    }

    [Test]
    public void MetaballLiquidFloorContact_ShouldApplyContinuously_DisablesRuntimeContinuousUpdates()
    {
        var contact = new GameObject("FloorContact_Test").AddComponent<MetaballLiquidFloorContact>();
        try {
            FieldInfo applyInEditModeField = typeof(MetaballLiquidFloorContact).GetField(
                "applyInEditMode",
                BindingFlags.Instance | BindingFlags.NonPublic);
            MethodInfo method = typeof(MetaballLiquidFloorContact).GetMethod(
                "ShouldApplyContinuously",
                BindingFlags.Instance | BindingFlags.NonPublic);

            Assert.NotNull(applyInEditModeField);
            Assert.NotNull(method);

            applyInEditModeField.SetValue(contact, true);
            Assert.IsFalse((bool)method.Invoke(contact, new object[] { true }));
            Assert.IsTrue((bool)method.Invoke(contact, new object[] { false }));

            applyInEditModeField.SetValue(contact, false);
            Assert.IsFalse((bool)method.Invoke(contact, new object[] { false }));
        }
        finally {
            Object.DestroyImmediate(contact.gameObject);
        }
    }

    [Test]
    public void BasicRobotNavMovement_ShouldMaintainProximitySlowdown_UsesGraceWindow()
    {
        MethodInfo method = typeof(BasicRobotNavMovement).GetMethod(
            "ShouldMaintainProximitySlowdown",
            BindingFlags.Static | BindingFlags.NonPublic);

        Assert.NotNull(method);
        Assert.IsTrue((bool)method.Invoke(null, new object[] { 0.05f, 0.2f }));
        Assert.IsFalse((bool)method.Invoke(null, new object[] { 0.2f, 0.2f }));
        Assert.IsFalse((bool)method.Invoke(null, new object[] { 0.01f, 0f }));
    }

    [Test]
    public void BasicRobotNavMovement_ExposesProximityLostGraceTime()
    {
        FieldInfo field = typeof(BasicRobotNavMovement).GetField(nameof(BasicRobotNavMovement.proximityLostGraceTime));

        Assert.NotNull(field);
        UnityEngine.RangeAttribute range = field.GetCustomAttribute<UnityEngine.RangeAttribute>();
        Assert.NotNull(range);
        Assert.AreEqual(0f, range.min);
        Assert.AreEqual(1f, range.max);
    }
}
