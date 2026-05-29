using UnityEngine;

// 실사 이미지를 로봇 카메라 앞에 표시해서 ONNX 감지 테스트용
public class RealImageTestQuad : MonoBehaviour
{
    [Tooltip("Resources/TestImages/ 안의 파일명 (확장자 제외)")]
    public string imageName = "test_wood_water_6";
    public float distanceFromCamera = 0.35f;
    public Vector2 quadSize = new Vector2(0.48f, 0.27f);

    GameObject quad;

    void Start()
    {
        var cam = FindFirstObjectByType<RobotDownCameraController>();
        if (cam == null) { Debug.LogWarning("[RealImageTestQuad] RobotDownCameraController 없음"); return; }

        var tex = Resources.Load<Texture2D>("TestImages/" + imageName);
        if (tex == null) { Debug.LogWarning($"[RealImageTestQuad] 이미지 없음: Resources/TestImages/{imageName}"); return; }

        quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
        quad.name = "RealImageTestQuad_Runtime";
        Transform camT = cam.transform;
        quad.transform.position = camT.position + camT.forward * distanceFromCamera;
        quad.transform.rotation = Quaternion.LookRotation(-camT.forward, camT.up);
        quad.transform.localScale = new Vector3(quadSize.x, quadSize.y, 1f);

        var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
        mat.mainTexture = tex;
        quad.GetComponent<Renderer>().material = mat;
        Destroy(quad.GetComponent<MeshCollider>());

        Debug.Log($"[RealImageTestQuad] '{imageName}' 배치 완료 - 위치: {quad.transform.position}");
    }

    void OnDestroy()
    {
        if (quad != null) Destroy(quad);
    }
}
