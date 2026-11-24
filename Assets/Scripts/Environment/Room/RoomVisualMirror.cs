using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// 베이크된 방 씬(Room4/8/12)의 렌더러에 붙는다.
/// MainScene 의 원본 방 구조 렌더러(바닥·벽·천장)는 물리·NavMesh·기존 참조용으로 남기고 화면에서는 숨긴다.
/// 원본의 머티리얼·PropertyBlock 변경(바닥 재질 교체, smoothness 랜덤 등)을 렌더 직전에 이 렌더러로 복사해
/// 기존 코드를 고치지 않고 라이트맵이 있는 렌더러로 그린다.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Renderer))]
public sealed class RoomVisualMirror : MonoBehaviour
{
    [Tooltip("MainScene __Environment/Office 아래 원본 오브젝트 이름")]
    public string sourceName;

    Renderer target;
    Renderer source;
    MaterialPropertyBlock mpb;

    static readonly List<RoomVisualMirror> s_Active = new List<RoomVisualMirror>();
    // 원본 렌더러별 현재 소유 미러 (이전 방 씬 언로드 시 새 방이 숨긴 원본을 다시 켜지 않도록)
    static readonly Dictionary<Renderer, RoomVisualMirror> s_Owner = new Dictionary<Renderer, RoomVisualMirror>();
    static bool s_Subscribed;

    public Renderer Source => source;

    public void Bind(Renderer src)
    {
        if (source != null && source != src) Unbind();
        source = src;
        target = GetComponent<Renderer>();
        if (source != null)
        {
            s_Owner[source] = this;
            source.forceRenderingOff = true;   // 원본은 화면·그림자에서 제외 (enabled 상태는 건드리지 않음)
            Sync();
        }
    }

    public void Unbind()
    {
        if (source != null && s_Owner.TryGetValue(source, out var owner) && owner == this)
        {
            s_Owner.Remove(source);
            source.forceRenderingOff = false;
        }
        source = null;
    }

    void OnEnable()
    {
        s_Active.Add(this);
        if (!s_Subscribed)
        {
            RenderPipelineManager.beginContextRendering += OnBeginContextRendering;
            s_Subscribed = true;
        }
    }

    void OnDisable()
    {
        s_Active.Remove(this);
        Unbind();
        if (s_Active.Count == 0 && s_Subscribed)
        {
            RenderPipelineManager.beginContextRendering -= OnBeginContextRendering;
            s_Subscribed = false;
        }
    }

    // 모든 카메라 렌더(자동·수동 Render() 포함) 직전에 호출됨
    static void OnBeginContextRendering(ScriptableRenderContext ctx, List<Camera> cams)
    {
        for (int i = 0; i < s_Active.Count; i++) s_Active[i].Sync();
    }

    public void Sync()
    {
        if (source == null || target == null) return;
        if (target.sharedMaterial != source.sharedMaterial) target.sharedMaterial = source.sharedMaterial;
        if (mpb == null) mpb = new MaterialPropertyBlock();
        if (source.HasPropertyBlock())
        {
            source.GetPropertyBlock(mpb);
            target.SetPropertyBlock(mpb);
        }
        else if (target.HasPropertyBlock())
        {
            target.SetPropertyBlock(null);
        }
        bool vis = source.enabled && source.gameObject.activeInHierarchy;
        if (target.enabled != vis) target.enabled = vis;
    }
}
