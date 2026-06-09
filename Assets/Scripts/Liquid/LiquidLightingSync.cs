using UnityEngine;

/// <summary>
/// 씬 메인 라이트 강도를 읽어서 _BodyAlpha + _LiquidLightingBrightness를 동적으로 제어.
/// 어두울 때 액체가 거의 안 보이고, 밝을 때 선명하게 보임.
/// </summary>
[RequireComponent(typeof(Renderer))]
public class LiquidLightingSync : MonoBehaviour
{
    [Header("Body Alpha 범위")]
    [Range(0f, 0.2f)] public float darkBodyAlpha   = 0.02f;  // 어두울 때 거의 투명
    [Range(0f, 1f)]   public float brightBodyAlpha = 0.42f;  // 밝을 때 불투명도

    [Header("Brightness 범위")]
    [Range(0f, 0.3f)] public float darkBrightness   = 0.04f;
    [Range(0f, 1f)]   public float brightBrightness = 1.0f;

    [Header("조명 기준값")]
    public float darkIntensity   = 0.012f; // VeryDark 프리셋 CeilingFill 강도
    public float brightIntensity = 10.0f;  // Bright 프리셋 CeilingFill 강도
    public PhotoLightingPresetRig lightingRig; // 직접 연결 권장 (없으면 씬에서 자동 탐색)

    Renderer       _renderer;
    MaterialPropertyBlock _block;
    PhotoLightingPresetRig _rig;

    void Awake()
    {
        _renderer = GetComponent<Renderer>();
        _block    = new MaterialPropertyBlock();
    }

    void OnEnable() => Apply();
    void Update()   => Apply();

    void Apply()
    {
        using var scope = RuntimeHotspotProfiler.Measure("LiquidLightingSync.Apply");

        // 지연 초기화 (Awake 전에 OnEnable 호출될 경우 대비)
        if (_renderer == null) _renderer = GetComponent<Renderer>();
        if (_block    == null) _block    = new MaterialPropertyBlock();
        if (_renderer == null) return;

        if (_rig == null) _rig = lightingRig != null ? lightingRig
            : Object.FindAnyObjectByType<PhotoLightingPresetRig>();

        // PhotoLightingPresetRig에서 실제 CeilingFill 강도를 읽음
        float intensity = brightIntensity;
        Color lightColor = Color.white;
        if (_rig != null && _rig.ceilingFills != null && _rig.ceilingFills.Length > 0
            && _rig.ceilingFills[0] != null)
        {
            intensity  = _rig.ceilingFills[0].intensity;
            lightColor = _rig.ceilingFills[0].color;
        }

        // 비선형 곡선 — 어두울 때 급격히 낮아지도록
        float t = Mathf.InverseLerp(darkIntensity, brightIntensity, intensity);
        t = t * t; // 제곱 → 낮은 강도에서 더 극적으로 감소

        float bodyAlpha  = Mathf.Lerp(darkBodyAlpha,   brightBodyAlpha,  t);
        float brightness = Mathf.Lerp(darkBrightness,  brightBrightness, t);

        _renderer.GetPropertyBlock(_block);
        _block.SetFloat("_BodyAlpha",               bodyAlpha);
        _block.SetFloat("_LiquidLightingBrightness", brightness);
        _block.SetFloat("_LiquidSceneExposure",      brightness);
        _block.SetColor("_LiquidLightingTint",       lightColor);

        // 바디 어둡게 — 바닥 darkening은 바디와 같이 줄임
        _block.SetFloat("_WaterDarkening",    Mathf.Lerp(0f,    0.85f, t));
        _block.SetFloat("_ContactDarkening",  Mathf.Lerp(0f,    0.9f,  t));
        _block.SetFloat("_ContactAlpha",      Mathf.Lerp(0f,    0.95f, t));

        // 엣지 링은 어두울 때도 유지 — 빛을 조금이라도 받으면 반사
        // 레퍼런스처럼 어두운 환경에서도 가장자리 링은 보여야 함
        _block.SetFloat("_SilhouetteStrength", Mathf.Lerp(0.6f,  1.0f, t));
        _block.SetFloat("_EdgeAlphaBoost",     Mathf.Lerp(0.4f,  0.8f, t));
        _block.SetFloat("_FresnelMax",         Mathf.Lerp(0.65f, 0.9f, t));
        _block.SetFloat("_MeniscusAlpha",      Mathf.Lerp(0.7f,  1.0f, t));

        _renderer.SetPropertyBlock(_block);
    }

}

internal static class RuntimeHotspotProfiler
{
    private struct SampleStats
    {
        public int count;
        public double totalMs;
        public double maxMs;
    }

    internal readonly struct Scope : System.IDisposable
    {
        private readonly string key;
        private readonly long startTimestamp;
        private readonly bool active;

        public Scope(string key)
        {
            if (!ShouldProfile())
            {
                this.key = null;
                startTimestamp = 0L;
                active = false;
                return;
            }

            this.key = key;
            startTimestamp = System.Diagnostics.Stopwatch.GetTimestamp();
            active = true;
        }

        public void Dispose()
        {
            if (!active)
            {
                return;
            }

            EndSample(key, startTimestamp);
        }
    }

    private const float DumpIntervalSeconds = 1f;
    private static readonly System.Collections.Generic.Dictionary<string, SampleStats> samples =
        new System.Collections.Generic.Dictionary<string, SampleStats>(16);
    private static readonly System.Text.StringBuilder logBuilder = new System.Text.StringBuilder(512);
    private static float nextDumpTime;

    internal static Scope Measure(string key) => new Scope(key);

    private static bool ShouldProfile()
    {
        return Application.isPlaying && (Application.isEditor || Debug.isDebugBuild);
    }

    private static void EndSample(string key, long startTimestamp)
    {
        double elapsedMs = (System.Diagnostics.Stopwatch.GetTimestamp() - startTimestamp) * 1000.0
            / System.Diagnostics.Stopwatch.Frequency;

        if (!samples.TryGetValue(key, out SampleStats stats))
        {
            stats = default;
        }

        stats.count++;
        stats.totalMs += elapsedMs;
        if (elapsedMs > stats.maxMs)
        {
            stats.maxMs = elapsedMs;
        }

        samples[key] = stats;

        float now = Time.unscaledTime;
        if (nextDumpTime <= 0f)
        {
            nextDumpTime = now + DumpIntervalSeconds;
            return;
        }

        if (now < nextDumpTime)
        {
            return;
        }

        Dump(now);
    }

    private static void Dump(float now)
    {
        if (samples.Count == 0)
        {
            nextDumpTime = now + DumpIntervalSeconds;
            return;
        }

        logBuilder.Clear();
        logBuilder.Append("[PerfHotspots]");

        foreach (System.Collections.Generic.KeyValuePair<string, SampleStats> pair in samples)
        {
            SampleStats stats = pair.Value;
            double avgMs = stats.count > 0 ? stats.totalMs / stats.count : 0d;
            logBuilder.Append(' ')
                .Append(pair.Key)
                .Append(": avg=")
                .Append(avgMs.ToString("F2"))
                .Append("ms max=")
                .Append(stats.maxMs.ToString("F2"))
                .Append("ms calls=")
                .Append(stats.count);
        }

        Debug.Log(logBuilder.ToString());
        samples.Clear();
        nextDumpTime = now + DumpIntervalSeconds;
    }
}
