using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[CustomEditor(typeof(PhotoLightingPresetRig))]
public sealed class PhotoLightingPresetRigEditor : Editor
{
    static readonly Color ColActive  = new Color(0.4f, 0.9f, 0.4f);
    static readonly Color ColDefault = new Color(0.85f, 0.85f, 0.85f);

    public override void OnInspectorGUI()
    {
        base.OnInspectorGUI();

        var rig = (PhotoLightingPresetRig)target;

        EditorGUILayout.Space(8);
        EditorGUILayout.LabelField("Lighting Presets", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "각 버튼: Brightness_ColorTemp_Angle\n" +
            "초록 = 현재 적용 중인 프리셋",
            MessageType.None);
        EditorGUILayout.Space(4);

        for (int a = 0; a < PhotoLightingPresetRig.AngleNames.Length; a++)
        {
            EditorGUILayout.LabelField($"── {PhotoLightingPresetRig.AngleNames[a]} ──", EditorStyles.centeredGreyMiniLabel);

            // 한 행에 9개 (3 brightness × 3 color)
            EditorGUILayout.BeginHorizontal();
            for (int b = 0; b < PhotoLightingPresetRig.BrightnessNames.Length; b++)
            {
                EditorGUILayout.BeginVertical();
                EditorGUILayout.LabelField(PhotoLightingPresetRig.BrightnessNames[b],
                    EditorStyles.centeredGreyMiniLabel, GUILayout.Width(70));
                for (int c = 0; c < PhotoLightingPresetRig.ColorNames.Length; c++)
                {
                    bool isCurrent = rig.CurrentAngle == a
                                  && rig.CurrentBrightness == b
                                  && rig.CurrentColorTemp == c;

                    GUI.backgroundColor = isCurrent ? ColActive : ColDefault;
                    string label = PhotoLightingPresetRig.ColorNames[c];
                    if (GUILayout.Button(label, GUILayout.Width(70), GUILayout.Height(26)))
                    {
                        Undo.RecordObject(rig, "Apply Photo Lighting Preset");
                        rig.ApplyPreset(a, b, c);
                    }
                }
                EditorGUILayout.EndVertical();
            }
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(4);
        }

        EditorGUILayout.Space(6);
        if (GUILayout.Button("Auto-Find Lights (by name)", GUILayout.Height(28)))
        {
            Undo.RecordObject(rig, "AutoFind Photo Lights");
            rig.AutoFindLights();
        }
    }

    // ── 메뉴 진입점 ────────────────────────────────────────────

    static PhotoLightingPresetRig GetRig()
    {
        var rig = FindFirstObjectByType<PhotoLightingPresetRig>();
        if (rig == null)
            Debug.LogWarning("[PhotoRig] PhotoLightingPresetRig이 씬에 없습니다.");
        return rig;
    }

    [MenuItem("RobotVacuumSim/Lighting/Apply Current Preset")]
    static void ApplyCurrent()
    {
        var rig = GetRig();
        if (rig == null) return;
        Undo.RecordObject(rig, "Apply Current Photo Preset");
        rig.ApplyPreset(rig.angle, rig.brightness, rig.colorTemp);
        Debug.Log($"[PhotoRig] Applied: {PhotoLightingPresetRig.GetPresetName(rig.angle, rig.brightness, rig.colorTemp)}");
    }

    [MenuItem("RobotVacuumSim/Lighting/Select Preset Rig %#l")]
    static void SelectRig()
    {
        var rig = GetRig();
        if (rig != null) Selection.activeGameObject = rig.gameObject;
    }

    [MenuItem("RobotVacuumSim/Lighting/Next Preset %RIGHT")]
    static void NextPreset()
    {
        var rig = GetRig();
        if (rig == null) return;

        int a = rig.CurrentAngle, b = rig.CurrentBrightness, c = rig.CurrentColorTemp;
        c++;
        if (c >= PhotoLightingPresetRig.ColorNames.Length)      { c = 0; b++; }
        if (b >= PhotoLightingPresetRig.BrightnessNames.Length) { b = 0; a++; }
        if (a >= PhotoLightingPresetRig.AngleNames.Length)        a = 0;

        Undo.RecordObject(rig, "Next Photo Preset");
        rig.ApplyPreset(a, b, c);
        Debug.Log($"[PhotoRig] → {PhotoLightingPresetRig.GetPresetName(a, b, c)}");
    }

    [MenuItem("RobotVacuumSim/Lighting/Prev Preset %LEFT")]
    static void PrevPreset()
    {
        var rig = GetRig();
        if (rig == null) return;

        int a = rig.CurrentAngle, b = rig.CurrentBrightness, c = rig.CurrentColorTemp;
        c--;
        if (c < 0) { c = PhotoLightingPresetRig.ColorNames.Length - 1;      b--; }
        if (b < 0) { b = PhotoLightingPresetRig.BrightnessNames.Length - 1; a--; }
        if (a < 0)   a = PhotoLightingPresetRig.AngleNames.Length - 1;

        Undo.RecordObject(rig, "Prev Photo Preset");
        rig.ApplyPreset(a, b, c);
        Debug.Log($"[PhotoRig] → {PhotoLightingPresetRig.GetPresetName(a, b, c)}");
    }

    [MenuItem("RobotVacuumSim/Lighting/Setup Photo Rig in Scene")]
    static void SetupRigInScene()
    {
        var rig = FindFirstObjectByType<PhotoLightingPresetRig>(FindObjectsInactive.Include);
        if (rig == null)
        {
            var lightsRoot = FindGameObjectByName("TestScene_Lights");
            if (lightsRoot == null)
            {
                Debug.LogError("[PhotoRig] TestScene_Lights를 찾을 수 없습니다. RobotViewOnnxTestScene이 열려 있는지 확인하세요.");
                return;
            }
            Undo.AddComponent<PhotoLightingPresetRig>(lightsRoot);
            rig = lightsRoot.GetComponent<PhotoLightingPresetRig>();
            Debug.Log("[PhotoRig] PhotoLightingPresetRig을 TestScene_Lights에 추가했습니다.");
        }

        rig.AutoFindLights();
        Selection.activeGameObject = rig.gameObject;
        Debug.Log("[PhotoRig] 조명 자동 연결 완료.");
    }

    // GameObject.Find는 inactive를 못 찾으므로 씬 전체를 순회
    static GameObject FindGameObjectByName(string name)
    {
        var scene = SceneManager.GetActiveScene();
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == name) return root;
            var found = FindInChildren(root.transform, name);
            if (found != null) return found.gameObject;
        }
        return null;
    }

    static Transform FindInChildren(Transform parent, string name)
    {
        foreach (Transform child in parent)
        {
            if (child.name == name) return child;
            var found = FindInChildren(child, name);
            if (found != null) return found;
        }
        return null;
    }
}
