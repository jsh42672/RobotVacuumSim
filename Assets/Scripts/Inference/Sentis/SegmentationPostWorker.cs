using System;
using System.Collections.Concurrent;
using System.Threading;

/// <summary>
/// 분할 결과 후처리 전용 작업 스레드(1개). 입력 순서대로 처리하고 결과를 메인 스레드가 꺼내 간다.
/// Unity API 는 쓰지 않는다(텍스처 생성은 메인 스레드).
/// </summary>
public sealed class SegmentationPostWorker : IDisposable
{
    public sealed class Job
    {
        public RobotViewSegmentationPostProcessor.ThreadedInput input;
        public object context;
        public Exception error;
        public double computeMs;
    }

    readonly BlockingCollection<Job> queue = new BlockingCollection<Job>();
    readonly ConcurrentQueue<Job> done = new ConcurrentQueue<Job>();
    readonly Thread thread;
    int pending;

    public int Pending => Volatile.Read(ref pending);

    public SegmentationPostWorker()
    {
        thread = new Thread(Loop) { IsBackground = true, Name = "SegmentationPost" };
        thread.Start();
    }

    public void Enqueue(Job job)
    {
        Interlocked.Increment(ref pending);
        queue.Add(job);
    }

    public bool TryDequeueDone(out Job job)
    {
        if (!done.TryDequeue(out job)) return false;
        Interlocked.Decrement(ref pending);
        return true;
    }

    void Loop()
    {
        try
        {
            foreach (Job job in queue.GetConsumingEnumerable())
            {
                long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
                try { RobotViewSegmentationPostProcessor.ComputeThreaded(job.input); }
                catch (Exception e) { job.error = e; }
                job.computeMs = (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                done.Enqueue(job);
            }
        }
        catch (ThreadAbortException) { }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (!queue.IsAddingCompleted) queue.CompleteAdding();
        thread.Join(500);
    }
}
