using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class LiquidRandomizerTests
{
    [Test]
    public void SpawnHeightOffsetExposesNegativeInspectorRange()
    {
        FieldInfo field = typeof(LiquidRandomizer).GetField(nameof(LiquidRandomizer.spawnHeightOffset));

        Assert.NotNull(field);
        UnityEngine.RangeAttribute range = field.GetCustomAttribute<UnityEngine.RangeAttribute>();
        Assert.NotNull(range);
        Assert.LessOrEqual(range.min, -0.02f);
        Assert.GreaterOrEqual(range.max, 0.02f);
    }
}
