using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

public class RobotViewSegmentationSentisDetectorTests
{
    [Test]
    public void ContinueScheduledExecutionClearsStateWhenIteratorThrows()
    {
        GameObject host = new("Segmentation detector scheduled execution test");
        RobotViewSegmentationSentisConfig config = ScriptableObject.CreateInstance<RobotViewSegmentationSentisConfig>();
        try
        {
            RobotViewSegmentationSentisDetector detector = host.AddComponent<RobotViewSegmentationSentisDetector>();
            Type detectorType = typeof(RobotViewSegmentationSentisDetector);

            config.layersPerFrame = 1;
            const BindingFlags instanceFields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            detectorType.GetField("config", instanceFields)
                .SetValue(detector, config);
            detectorType.GetField("scheduleIterator", instanceFields)
                .SetValue(detector, new ThrowingIterator());
            detectorType.GetField("isExecuting", instanceFields)
                .SetValue(detector, true);

            MethodInfo method = detectorType.GetMethod("ContinueScheduledExecution", BindingFlags.NonPublic | BindingFlags.Instance);
            Assert.NotNull(method);

            Assert.DoesNotThrow(() => method.Invoke(detector, null));
            Assert.IsFalse((bool)detectorType.GetField("isExecuting", instanceFields).GetValue(detector));
            Assert.IsNull(detectorType.GetField("scheduleIterator", instanceFields).GetValue(detector));
        }
        finally
        {
            UnityEngine.Object.DestroyImmediate(host);
            UnityEngine.Object.DestroyImmediate(config);
        }
    }

    private sealed class ThrowingIterator : IEnumerator
    {
        public object Current => null;

        public bool MoveNext()
        {
            throw new NullReferenceException("Simulated Sentis TensorPool failure");
        }

        public void Reset()
        {
        }
    }
}
