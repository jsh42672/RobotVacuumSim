using System.Collections.Generic;
using UnityEngine;

public enum HardNegativeKind { Mirror, PlasticBag, ClearSheet, GlassPlate, SteelTray, Sticker, LightPatch, DryStain }

/// <summary>
/// 액체와 헷갈리는 물체(hard negative, GT 0). 시드로 형상·크기·색을 만든다(같은 시드 = 같은 물체).
/// 일부러 액체와 다르게: 거울 = 각진 테두리와 선명한 반사, 비닐 = 주름·접힌 모서리, 유리 = 두께 있는 모서리, 쟁반 = 결 있는 금속.
/// 평가용 변형(eval)은 크기·색·구김을 학습이 쓰지 않는 구간에서 뽑는다.
/// </summary>
public sealed class HardNegativeObject : MonoBehaviour
{
    public HardNegativeKind kind;
    [Tooltip("종류별 원본 머티리얼(실행 중 복사해서 씀)")]
    public Material[] materials;
    [Tooltip("얼룩 마스크·조명 쿠키. 뒤쪽 evalTextures 장은 평가 변형 전용")]
    public Texture2D[] textures;
    public int evalTextures = 2;
    [Tooltip("조명 얼룩 기준 세기(밝은 장면)")]
    public float lightBase = 1.2f;

    public static readonly List<HardNegativeObject> Active = new List<HardNegativeObject>();
    /// <summary>바닥에 붙은 얇은 것은 반사 렌더(평면 반사·반사 큐브맵)에서 숨긴다</summary>
    public bool HideInReflection => kind != HardNegativeKind.PlasticBag && kind != HardNegativeKind.SteelTray && kind != HardNegativeKind.GlassPlate;
    public float Radius { get; private set; }
    public float Height { get; private set; }
    public int Seed { get; private set; }
    public string Detail { get; private set; } = "";

    readonly List<Object> owned = new List<Object>();
    System.Random rng; bool eval;
    Light patch; float patchRel;

    void OnEnable() => Active.Add(this);
    void OnDisable() => Active.Remove(this);
    void OnDestroy()
    {
        foreach (var o in owned) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        owned.Clear();
    }

    // ── 표본: 학습은 [0,0.42]∪[0.58,1], 평가는 (0.42,0.58)∪[1,1.15] ──
    float R01() => (float)rng.NextDouble();
    float U(float a, float b)
    {
        float u;
        if (!eval) { u = R01() * 0.84f; if (u > 0.42f) u += 0.16f; }
        else u = R01() < 0.5f ? 0.42f + 0.16f * R01() : 1f + 0.15f * R01();
        return a + (b - a) * u;
    }
    float Any(float a, float b) => a + (b - a) * R01();
    Color Pick(Color[] p)
    {
        var l = new List<Color>();
        for (int i = 0; i < p.Length; i++) if ((i % 3 == 2) == eval) l.Add(p[i]);
        return l[rng.Next(l.Count)];
    }
    Texture2D PickTex()
    {
        int n = textures != null ? textures.Length : 0; if (n == 0) return null;
        int tr = Mathf.Max(1, n - evalTextures);
        return eval && n > tr ? textures[tr + rng.Next(n - tr)] : textures[rng.Next(tr)];
    }

    public void Build(int seed, bool evalVariant)
    {
        foreach (var o in owned) if (o != null) { if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
        owned.Clear();
        Seed = seed; eval = evalVariant; rng = new System.Random(unchecked(seed * 486187739) ^ (evalVariant ? 0x5bd1e995 : 0x1b873593));
        for (int i = 0; i < 5; i++) rng.Next();
        Height = 0.01f;
        switch (kind)
        {
            case HardNegativeKind.Mirror: Mirror(); break;
            case HardNegativeKind.PlasticBag: Bag(); break;
            case HardNegativeKind.ClearSheet: Sheet(); break;
            case HardNegativeKind.GlassPlate: Glass(); break;
            case HardNegativeKind.SteelTray: Tray(); break;
            case HardNegativeKind.Sticker: Sticker(); break;
            case HardNegativeKind.LightPatch: Patch(); break;
            case HardNegativeKind.DryStain: Stain(); break;
        }
    }

    Material Mat(int i, System.Action<Material> f = null)
    {
        var m = new Material(materials[i]) { name = materials[i].name + "_inst" };
        owned.Add(m); f?.Invoke(m); return m;
    }

    sealed class MB
    {
        public readonly List<Vector3> v = new List<Vector3>(); public readonly List<Vector2> uv = new List<Vector2>();
        public readonly List<List<int>> sub = new List<List<int>>();
        public int Vert(Vector3 p, Vector2 t) { v.Add(p); uv.Add(t); return v.Count - 1; }
        public List<int> Sub(int s) { while (sub.Count <= s) sub.Add(new List<int>()); return sub[s]; }
        public void Quad(int s, int a, int b, int c, int d) { var t = Sub(s); t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
        public void Face(int s, Vector3 a, Vector3 b, Vector3 c, Vector3 d, float uvScale = 1f)
        {
            float w = (b - a).magnitude * uvScale, h = (d - a).magnitude * uvScale;
            Quad(s, Vert(a, new Vector2(0, 0)), Vert(b, new Vector2(0, h)), Vert(c, new Vector2(w, h)), Vert(d, new Vector2(w, 0)));
        }
        /// <summary>윗면·옆면 상자(바닥면 없음)</summary>
        public void Box(int top, int side, Vector3 c, Vector3 s, float bevel = 0f)
        {
            float x0 = c.x - s.x / 2, x1 = c.x + s.x / 2, z0 = c.z - s.z / 2, z1 = c.z + s.z / 2, y0 = c.y - s.y / 2, y1 = c.y + s.y / 2;
            Vector3 a = new Vector3(x0 + bevel, y1, z0 + bevel), b = new Vector3(x0 + bevel, y1, z1 - bevel), e = new Vector3(x1 - bevel, y1, z1 - bevel), d = new Vector3(x1 - bevel, y1, z0 + bevel);
            Face(top, a, b, e, d);
            Vector3 A = new Vector3(x0, y0, z0), B = new Vector3(x0, y0, z1), E = new Vector3(x1, y0, z1), D = new Vector3(x1, y0, z0);
            Face(side, A, a, d, D); Face(side, D, d, e, E); Face(side, E, e, b, B); Face(side, B, b, a, A);
        }
    }

    void Commit(MB b, params Material[] mats)
    {
        var m = new Mesh { name = "HN_" + kind, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(b.v); m.SetUVs(0, b.uv); m.subMeshCount = b.sub.Count;
        for (int i = 0; i < b.sub.Count; i++) m.SetTriangles(b.sub[i], i);
        m.RecalculateNormals(); m.RecalculateTangents(); m.RecalculateBounds();
        owned.Add(m);
        var mf = GetComponent<MeshFilter>(); if (mf == null) mf = gameObject.AddComponent<MeshFilter>();
        var mr = GetComponent<MeshRenderer>(); if (mr == null) mr = gameObject.AddComponent<MeshRenderer>();
        mf.sharedMesh = m; mr.sharedMaterials = mats;
        Radius = new Vector2(m.bounds.extents.x + Mathf.Abs(m.bounds.center.x), m.bounds.extents.z + Mathf.Abs(m.bounds.center.z)).magnitude;
        Height = m.bounds.max.y;
    }

    float N(float x, float y, float f, float o) => Mathf.PerlinNoise(x * f + o, y * f + o * 1.7f + 31.4f);
    float Ridge(float x, float y, float f, float o) => 1f - Mathf.Abs(2f * N(x, y, f, o) - 1f);

    // ── 거울: 각진 테두리, 선명한 반사 ──
    void Mirror()
    {
        float w = U(0.12f, 0.36f), h = U(0.12f, 0.36f), fr = U(0.008f, 0.022f), t = U(0.005f, 0.011f);
        var b = new MB();
        b.Face(0, new Vector3(-w / 2, t * 0.55f, -h / 2), new Vector3(-w / 2, t * 0.55f, h / 2), new Vector3(w / 2, t * 0.55f, h / 2), new Vector3(w / 2, t * 0.55f, -h / 2));
        float bev = Mathf.Min(fr, t) * 0.25f, T = t + 0.002f;
        b.Box(1, 1, new Vector3(-(w + fr) / 2, T / 2, 0), new Vector3(fr, T, h + 2 * fr), bev);
        b.Box(1, 1, new Vector3((w + fr) / 2, T / 2, 0), new Vector3(fr, T, h + 2 * fr), bev);
        b.Box(1, 1, new Vector3(0, T / 2, -(h + fr) / 2), new Vector3(w, T, fr), bev);
        b.Box(1, 1, new Vector3(0, T / 2, (h + fr) / 2), new Vector3(w, T, fr), bev);
        Color fc = Pick(new[] { new Color(.05f, .05f, .05f), new Color(.85f, .85f, .83f), new Color(.55f, .55f, .58f), new Color(.32f, .2f, .11f), new Color(.7f, .58f, .3f), new Color(.15f, .22f, .35f) });
        Commit(b, Mat(0, m => m.SetFloat("_Dirt", Any(0f, 0.08f))), Mat(1, m => { m.SetColor("_BaseColor", fc); m.SetFloat("_Smoothness", Any(.2f, .6f)); }));
        Detail = $"{w:F2}x{h:F2}";
    }

    // ── 구겨진 비닐봉지: 각진 주름 면, 불규칙한 윤곽, 손잡이 ──
    void Bag()
    {
        float r = U(0.06f, 0.15f), H = U(0.025f, 0.085f), asp = U(0.7f, 1.35f), f = U(1.5f, 3.2f), o = Any(0, 500);
        int n = 22; bool flat = true;
        var b = new MB(); var p = new Vector3[n + 1, n + 1];
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
            {
                float x = 2f * i / n - 1, z = 2f * j / n - 1;
                // 정사각형 → 원판, 윤곽은 노이즈로 들쭉날쭉
                float dx = x * Mathf.Sqrt(1 - z * z / 2), dz = z * Mathf.Sqrt(1 - x * x / 2), q = Mathf.Sqrt(dx * dx + dz * dz), ang = Mathf.Atan2(dz, dx);
                float outl = 0.72f + 0.45f * N(Mathf.Cos(ang), Mathf.Sin(ang), 1.6f, o) + 0.12f * Ridge(Mathf.Cos(ang), Mathf.Sin(ang), 4f, o + 9);
                float crease = 0.72f * Ridge(dx, dz, f, o + 3) + 0.28f * Ridge(dx, dz, f * 1.9f, o + 17);
                float y = H * Mathf.Pow(Mathf.Max(0, 1 - q * q), 0.55f) * (0.35f + 0.75f * crease * crease);
                y += 0.003f * Ridge(dx, dz, f * 1.5f, o + 41) * (q > 0.75f ? 1f : 0.3f);
                float jx = (N(dx, dz, f * 1.7f, o + 60) - 0.5f) * 0.2f, jz = (N(dx, dz, f * 1.7f, o + 80) - 0.5f) * 0.2f;
                p[i, j] = new Vector3((dx * outl + jx) * r * asp, 0.0015f + y, (dz * outl + jz) * r / asp);
            }
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                Vector3 a = p[i, j], c1 = p[i, j + 1], d = p[i + 1, j + 1], e = p[i + 1, j];
                if (flat)   // 면마다 따로(각진 주름)
                {
                    var t = b.Sub(0); int k = b.v.Count;
                    b.Vert(a, Vector2.zero); b.Vert(c1, Vector2.up); b.Vert(d, Vector2.one); b.Vert(a, Vector2.zero); b.Vert(d, Vector2.one); b.Vert(e, Vector2.right);
                    for (int q = 0; q < 6; q++) t.Add(k + q);
                }
            }
        // 손잡이 고리 2개
        for (int s = -1; s <= 1; s += 2)
        {
            float hw = r * Any(0.12f, 0.2f), len = r * Any(0.5f, 0.9f); Vector3 c = new Vector3(s * r * 0.35f, 0.004f, r / asp * 0.75f);
            Vector3 prevA = c, prevB = c + new Vector3(hw, 0.002f, 0);
            for (int k = 1; k <= 10; k++)
            {
                float a = Mathf.PI * k / 10f; Vector3 q = c + new Vector3(s * Mathf.Sin(a) * hw * 1.5f, 0.004f + 0.008f * Mathf.Sin(a) * R01(), (1 - Mathf.Cos(a)) * 0.5f * len);
                Vector3 qb = q + new Vector3(hw, 0.003f * R01(), 0); b.Face(0, prevA, q, qb, prevB); prevA = q; prevB = qb;
            }
        }
        // 노출 기준에서 흰색(1)은 하얗게 날아가므로 반투명 비닐의 확산 반사율을 낮춤
        Color col = Pick(new[] { new Color(.5f, .5f, .5f), new Color(.45f, .47f, .5f), new Color(.38f, .42f, .5f), new Color(.36f, .45f, .39f), new Color(.06f, .06f, .065f), new Color(.5f, .44f, .3f) });
        col.a = U(0.22f, 0.65f);
        Commit(b, Mat(0, m => { m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", Any(.68f, .9f)); }));
        Detail = $"a{col.a:F2}";
    }

    // ── 투명 비닐 시트·랩: 능선 주름, 접힌 모서리 ──
    void Sheet()
    {
        float w = U(0.14f, 0.45f), h = U(0.14f, 0.45f), o = Any(0, 500), amp = U(0.001f, 0.004f), f = U(1.5f, 5f);
        int n = 64, lines = 4 + rng.Next(7);
        var L = new (Vector2 c, Vector2 d, float a, float wd)[lines];
        for (int i = 0; i < lines; i++) { float a = Any(0, Mathf.PI); L[i] = (new Vector2(Any(-.5f, .5f) * w, Any(-.5f, .5f) * h), new Vector2(Mathf.Cos(a), Mathf.Sin(a)), U(0.004f, 0.013f), U(0.003f, 0.008f)); }
        int cx = rng.Next(2) * 2 - 1, cz = rng.Next(2) * 2 - 1; float fold = U(0.2f, 0.5f) * Mathf.Min(w, h);
        Vector2 fn = new Vector2(cx, cz).normalized; float fd = Vector2.Dot(new Vector2(cx * w / 2, cz * h / 2), fn) - fold * 0.7f;
        var b = new MB();
        for (int i = 0; i <= n; i++)
            for (int j = 0; j <= n; j++)
            {
                float ex = 0.012f * (N(j, 0, 0.13f, o + 5) - .5f), ez = 0.012f * (N(i, 0, 0.13f, o + 8) - .5f);
                var q = new Vector2((i / (float)n - .5f) * w + ex, (j / (float)n - .5f) * h + ez);
                float y = amp * (Ridge(q.x / w, q.y / h, f, o) + 0.5f * Ridge(q.x / w, q.y / h, f * 2.7f, o + 4));
                foreach (var l in L)
                {
                    Vector2 r = q - l.c; float dist = Mathf.Abs(r.x * l.d.y - r.y * l.d.x) + 0.004f * (N(q.x * 20, q.y * 20, 1f, o + 12) - .5f), al = Mathf.Abs(Vector2.Dot(r, l.d));
                    y += l.a * Mathf.Max(0, 1 - dist / l.wd) * Mathf.Max(0, 1 - al / (0.6f * Mathf.Max(w, h)));
                }
                float over = Vector2.Dot(q, fn) - fd;
                if (over > 0) { q -= fn * (2 * over); y += 0.0035f + 0.004f * Mathf.Min(1, over / 0.02f); }   // 접힌 모서리(두 겹)
                b.Vert(new Vector3(q.x, 0.0015f + y, q.y), new Vector2(i / (float)n, j / (float)n));
            }
        for (int i = 0; i < n; i++) for (int j = 0; j < n; j++) { int a = i * (n + 1) + j; b.Quad(0, a, a + 1, a + n + 2, a + n + 1); }
        Color col = Pick(new[] { new Color(.35f, .35f, .35f), new Color(.31f, .34f, .37f), new Color(.32f, .36f, .33f), new Color(.36f, .34f, .3f) });
        col.a = U(0.05f, 0.2f);
        Commit(b, Mat(0, m => { m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", Any(.85f, .97f)); }));
        Detail = $"{w:F2}x{h:F2} a{col.a:F2}";
    }

    // ── 유리판·유리 접시: 두께 있는 모서리 ──
    void Glass()
    {
        var b = new MB(); bool dish = R01() < 0.5f; float t = U(0.005f, 0.011f);
        Color top = Pick(new[] { new Color(.1f, .14f, .13f), new Color(.1f, .13f, .15f), new Color(.13f, .13f, .11f) }); top.a = U(0.06f, 0.16f);
        Color edge = Pick(new[] { new Color(.12f, .28f, .22f), new Color(.16f, .25f, .29f), new Color(.2f, .27f, .24f) }); edge.a = U(0.45f, 0.75f);
        if (!dish)
        {
            float w = U(0.12f, 0.34f), h = U(0.12f, 0.34f);
            b.Box(0, 1, new Vector3(0, t / 2 + 0.001f, 0), new Vector3(w, t, h), t * 0.2f);
            Detail = $"pane {w:F2}x{h:F2}x{t * 1000:F0}mm";
        }
        else
        {
            float R = U(0.07f, 0.15f), rim = U(0.012f, 0.03f), wall = t * 0.6f;
            var pr = new (float r, float y, int s)[] { (0.0001f, 0.004f, 0), (R * 0.62f, 0.004f, 0), (R * 0.8f, 0.4f * rim, 0), (R - wall, rim, 0), (R, rim, 1), (R, rim - wall * 0.5f, 1), (R * 0.82f, 0.25f * rim, 1), (R * 0.6f, 0.0012f, 1) };
            int seg = 56;
            for (int k = 0; k + 1 < pr.Length; k++)
                for (int s = 0; s < seg; s++)
                {
                    float a0 = 2 * Mathf.PI * s / seg, a1 = 2 * Mathf.PI * (s + 1) / seg;
                    Vector3 P(float r, float y, float a) => new Vector3(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);
                    b.Quad(k < 3 ? 0 : 1, b.Vert(P(pr[k].r, pr[k].y, a0), Vector2.zero), b.Vert(P(pr[k].r, pr[k].y, a1), Vector2.up), b.Vert(P(pr[k + 1].r, pr[k + 1].y, a1), Vector2.one), b.Vert(P(pr[k + 1].r, pr[k + 1].y, a0), Vector2.right));
                }
            Detail = $"dish R{R:F2}";
        }
        Commit(b, Mat(0, m => { m.SetColor("_BaseColor", top); m.SetFloat("_Smoothness", Any(.93f, .99f)); }), Mat(1, m => { m.SetColor("_BaseColor", edge); m.SetFloat("_Smoothness", .9f); }));
    }

    // ── 스테인리스 쟁반: 테두리 벽, 한 방향 결(노멀)로 늘어진 금속 반사 ──
    void Tray()
    {
        float w = U(0.16f, 0.36f), h = U(0.12f, 0.28f), rim = U(0.012f, 0.032f), lip = U(0.006f, 0.014f), cr = U(0.02f, 0.05f); bool round = R01() < 0.3f;
        if (round) { h = w; cr = w / 2 - 0.0005f; }
        var b = new MB(); int n = 64;
        Vector3[] Loop(float inset, float y)
        {
            float hw = w / 2 - inset, hh = h / 2 - inset, c = Mathf.Clamp(cr - inset, 0.004f, Mathf.Min(hw, hh)); var l = new Vector3[n];
            for (int i = 0; i < n; i++)
            {
                float a = 2 * Mathf.PI * i / n, sx = Mathf.Cos(a) >= 0 ? 1 : -1, sz = Mathf.Sin(a) >= 0 ? 1 : -1;
                l[i] = new Vector3(sx * (hw - c) + Mathf.Cos(a) * c, y, sz * (hh - c) + Mathf.Sin(a) * c);
            }
            return l;
        }
        float bot = 0.002f, sl = rim * 0.35f;
        var loops = new[] { Loop(sl + lip, 0.0005f), Loop(0, rim - 0.0015f), Loop(0, rim), Loop(lip, rim), Loop(lip + sl, bot + 0.002f), Loop(lip + sl + 0.004f, bot) };
        Vector2 UV(Vector3 p) => new Vector2(p.x / 0.12f, p.z / 0.12f);
        for (int k = 0; k + 1 < loops.Length; k++)
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n; Vector3 A = loops[k][i], B = loops[k][j], C = loops[k + 1][j], D = loops[k + 1][i];
                b.Quad(k == 0 ? 1 : 0, b.Vert(A, UV(A) + Vector2.up * A.y * 8), b.Vert(D, UV(D) + Vector2.up * D.y * 8), b.Vert(C, UV(C) + Vector2.up * C.y * 8), b.Vert(B, UV(B) + Vector2.up * B.y * 8));
            }
        var last = loops[loops.Length - 1]; var t = b.Sub(0); int ctr = b.Vert(new Vector3(0, bot, 0), Vector2.zero);
        for (int i = 0; i < n; i++) { int a = b.Vert(last[i], UV(last[i])), c = b.Vert(last[(i + 1) % n], UV(last[(i + 1) % n])); t.Add(ctr); t.Add(c); t.Add(a); }
        // 면 방향 보정: 바깥 벽(1)은 바깥쪽, 나머지(0)는 위쪽
        for (int sub = 0; sub < 2; sub++)
        {
            var tr = b.Sub(sub);
            for (int i = 0; i < tr.Count; i += 3)
            {
                Vector3 p0 = b.v[tr[i]], p1 = b.v[tr[i + 1]], p2 = b.v[tr[i + 2]], nn = Vector3.Cross(p1 - p0, p2 - p0), mid = (p0 + p1 + p2) / 3f;
                float s = sub == 1 ? Vector3.Dot(nn, new Vector3(mid.x, 0, mid.z)) : nn.y;
                if (Mathf.Abs(s) < 1e-12f) s = Vector3.Dot(nn, new Vector3(mid.x, 0, mid.z));
                if (s < 0) { int x = tr[i + 1]; tr[i + 1] = tr[i + 2]; tr[i + 2] = x; }
            }
        }
        Color c0 = Pick(new[] { new Color(.78f, .78f, .77f), new Color(.68f, .69f, .7f), new Color(.85f, .84f, .8f), new Color(.6f, .6f, .6f), new Color(.75f, .77f, .8f), new Color(.72f, .7f, .66f) });
        float sm = Any(0.62f, 0.88f);
        Commit(b, Mat(0, m => { m.SetColor("_BaseColor", c0); m.SetFloat("_Smoothness", sm); m.SetFloat("_GlossMapScale", sm); }),
            Mat(1, m => { m.SetColor("_BaseColor", c0 * 0.45f); m.SetFloat("_Smoothness", sm * 0.8f); }));
        Detail = (round ? "round " : "rect ") + $"{w:F2}x{h:F2}";
    }

    // ── 광택 스티커·테이프 ──
    void Sticker()
    {
        var b = new MB(); int type = rng.Next(4);   // 0 줄무늬 테이프, 1 단색 테이프, 2 투명 테이프, 3 원형·사각 스티커
        float th = 0.0012f;
        if (type < 3)
        {
            float w = U(0.03f, 0.07f), l = U(0.14f, 0.5f), curl = U(0f, 0.008f); int n = 24;
            for (int i = 0; i <= n; i++)
            {
                float z = (i / (float)n - .5f) * l, e = Mathf.Max(0, Mathf.Abs(i / (float)n - .5f) * 2 - 0.85f) / 0.15f, y = th + (z > 0 ? curl * e * e : 0);
                float jag = (i == 0 || i == n) ? (R01() - .5f) * 0.006f : 0;
                b.Vert(new Vector3(-w / 2, y, z + jag), new Vector2(0.12f, z / 0.4f)); b.Vert(new Vector3(w / 2, y, z - jag), new Vector2(0.84f, z / 0.4f));
            }
            for (int i = 0; i < n; i++) b.Quad(0, 2 * i, 2 * i + 2, 2 * i + 3, 2 * i + 1);
            Detail = new[] { "stripe", "solid", "clear" }[type];
        }
        else
        {
            float r = U(0.03f, 0.11f), asp = R01() < .5f ? 1f : U(0.6f, 1.6f), pw = R01() < .5f ? 2f : 6f; int n = 48; int c = b.Vert(new Vector3(0, th, 0), new Vector2(.5f, .5f)); int first = b.v.Count;
            for (int i = 0; i < n; i++) { float a = 2 * Mathf.PI * i / n, x = Mathf.Cos(a), z = Mathf.Sin(a), k = Mathf.Pow(Mathf.Pow(Mathf.Abs(x), pw) + Mathf.Pow(Mathf.Abs(z), pw), -1f / pw); b.Vert(new Vector3(x * k * r * asp, th, z * k * r / asp), new Vector2(x * .5f + .5f, z * .5f + .5f)); }
            for (int i = 0; i < n; i++) { var t = b.Sub(0); t.Add(c); t.Add(first + (i + 1) % n); t.Add(first + i); }
            Detail = "sticker";
        }
        Color col = Pick(new[] { new Color(.8f, .1f, .1f), new Color(.1f, .3f, .75f), new Color(.1f, .1f, .1f), new Color(.95f, .85f, .1f), new Color(.1f, .5f, .25f), new Color(.92f, .92f, .92f), new Color(.6f, .45f, .25f), new Color(.75f, .75f, .78f), new Color(.45f, .2f, .5f) });
        if (type == 2) { col = Color.Lerp(col, Color.white, .85f) * 0.4f; col.a = U(0.12f, 0.3f); }
        float smooth = Any(0.78f, 0.95f);
        Commit(b, type == 0 ? Mat(1, m => m.SetFloat("_Smoothness", smooth)) : type == 2 ? Mat(2, m => { m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", smooth); }) : Mat(0, m => { m.SetColor("_BaseColor", col); m.SetFloat("_Smoothness", smooth); }));
    }

    // ── 바닥 조명 얼룩: 빛만(쿠키 스포트라이트), 형상 없음 ──
    void Patch()
    {
        var go = patch != null ? patch.gameObject : new GameObject("HN_LightPatch_Spot");
        go.transform.SetParent(transform, false);
        patch = go.GetComponent<Light>(); if (patch == null) patch = go.AddComponent<Light>();
        if (go.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>() == null) go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
        float h = U(0.9f, 1.9f), out_ = U(0.2f, 1.4f);
        go.transform.localPosition = new Vector3(0, h, -out_); go.transform.LookAt(transform.position, transform.right);
        patch.type = LightType.Spot; patch.spotAngle = U(6f, 18f); patch.innerSpotAngle = patch.spotAngle * Any(0.6f, 0.98f); patch.range = 6f; patch.shadows = LightShadows.None;
        patch.cookie = R01() < 0.8f ? PickTex() : null;
        patch.useColorTemperature = false; patch.color = Pick(new[] { new Color(1f, .95f, .88f), new Color(1f, .85f, .65f), new Color(.85f, .92f, 1f), new Color(1f, 1f, 1f), new Color(1f, .75f, .5f), new Color(.8f, 1f, .9f) });
        patchRel = U(0.5f, 2.2f) * (h * h + out_ * out_);
        Radius = Mathf.Tan(patch.spotAngle * 0.5f * Mathf.Deg2Rad) * Mathf.Sqrt(h * h + out_ * out_) * 1.3f; Height = 0f;
        Detail = $"{patch.spotAngle:F0}deg";
        ApplySceneLight(false, 1f);
    }

    /// <summary>조명 얼룩 세기를 장면 밝기에 맞춤(어두운 장면은 주변 밝기의 절반에 비례, 하한 0.4%)</summary>
    public void ApplySceneLight(bool dark, float ambient)
    {
        if (patch == null) return;
        patch.enabled = true; patch.gameObject.SetActive(true);
        patch.intensity = lightBase * patchRel * (dark ? Mathf.Clamp(ambient * 0.5f, 0.004f, 1f) : 1f);
    }

    // ── 마른 얼룩: 광택 없는 데칼(가장자리가 진한 고리) ──
    void Stain()
    {
        float w = U(0.07f, 0.28f), h = w * U(0.7f, 1.4f); var b = new MB();
        b.Face(0, new Vector3(-w / 2, 0.0012f, -h / 2), new Vector3(-w / 2, 0.0012f, h / 2), new Vector3(w / 2, 0.0012f, h / 2), new Vector3(w / 2, 0.0012f, -h / 2));
        for (int i = 0; i < 4; i++) b.uv[i] = new Vector2(b.v[i].x > 0 ? 1 : 0, b.v[i].z > 0 ? 1 : 0);
        Color col = Pick(new[] { new Color(.2f, .12f, .06f), new Color(.75f, .73f, .7f), new Color(.06f, .04f, .03f), new Color(.12f, .1f, .09f), new Color(.5f, .42f, .33f), new Color(.65f, .62f, .55f) });
        col.a = U(0.45f, 0.9f);
        var tex = PickTex();
        Commit(b, Mat(0, m => { m.SetColor("_BaseColor", col); if (tex != null) m.SetTexture("_BaseMap", tex); m.SetFloat("_Smoothness", Any(0.05f, 0.25f)); }));
        Detail = $"{w:F2}x{h:F2}";
    }
}
