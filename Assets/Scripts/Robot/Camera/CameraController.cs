using UnityEngine;

public class CameraController : MonoBehaviour
{
    public enum CameraMode
    {
        ThirdPersonFollow,
        FreeFly
    }

    public BasicRobotNavMovement robotMovement;
    public Transform followTarget;
    public RobotDownCameraController robotDownCamera;

    [Header("Mode")]
    public CameraMode defaultMode = CameraMode.ThirdPersonFollow;
    public KeyCode toggleFreeCameraKey = KeyCode.F4;

    [Header("Third Person")]
    public Vector3 followOffset = new Vector3(0f, 2.4f, -3.6f);
    public Vector3 lookAtOffset = new Vector3(0f, 0.2f, 0.45f);
    public float followPositionSmooth = 8f;
    public float followRotationSmooth = 10f;

    [Header("Free Fly")]
    public float moveSpeed = 12f;
    public float fastMoveMultiplier = 2.5f;
    public float mouseSensitivity = 3f;
    public bool holdRightMouseToLook = true;
    public bool lockCursorWhileLooking = true;
    public bool useUnscaledTime;

    private CameraMode currentMode;

    public bool IsThirdPersonFollowMode => currentMode == CameraMode.ThirdPersonFollow;
    public bool IsFreeFlyMode => currentMode == CameraMode.FreeFly;
    public string CurrentModeLabel => IsThirdPersonFollowMode ? "Third Person" : "Free Camera";

    void Awake()
    {
        currentMode = defaultMode;
    }

    void Update()
    {
        EnsureBindings();

        if (Input.GetKeyDown(toggleFreeCameraKey)) {
            currentMode = currentMode == CameraMode.ThirdPersonFollow
                ? CameraMode.FreeFly
                : CameraMode.ThirdPersonFollow;
        }

        if (currentMode == CameraMode.FreeFly) {
            if (robotMovement != null && robotMovement.IsManualControlEnabled) {
                UnlockCursor();
                return;
            }

            UpdateFreeFly();
        }
        else {
            UpdateCursorForFollowMode();
        }
    }

    void LateUpdate()
    {
        EnsureBindings();

        if (currentMode == CameraMode.ThirdPersonFollow) {
            UpdateThirdPersonFollow();
        }
    }

    void EnsureBindings()
    {
        if (robotMovement == null) {
            robotMovement = FindAnyObjectByType<BasicRobotNavMovement>();
        }

        if (robotDownCamera == null) {
            robotDownCamera = FindAnyObjectByType<RobotDownCameraController>();
        }

        if (followTarget == null && robotMovement != null) {
            followTarget = robotMovement.transform;
        }
    }

    void UpdateThirdPersonFollow()
    {
        if (followTarget == null) {
            return;
        }

        Transform cameraTransform = transform;
        Vector3 horizontalForward = followTarget.forward;
        if (robotDownCamera != null) {
            Vector3 cameraPlanarForward = Vector3.ProjectOnPlane(robotDownCamera.transform.forward, Vector3.up);
            if (cameraPlanarForward.sqrMagnitude > 0.0001f) {
                horizontalForward = cameraPlanarForward.normalized;
            }
        }
        else {
            horizontalForward = Vector3.ProjectOnPlane(followTarget.forward, Vector3.up).normalized;
        }

        if (horizontalForward.sqrMagnitude <= 0.0001f) {
            horizontalForward = Vector3.forward;
        }

        Vector3 horizontalRight = Vector3.Cross(Vector3.up, horizontalForward).normalized;
        Vector3 desiredPosition =
            followTarget.position +
            horizontalRight * followOffset.x +
            Vector3.up * followOffset.y +
            horizontalForward * followOffset.z;

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        float positionLerp = 1f - Mathf.Exp(-Mathf.Max(0.01f, followPositionSmooth) * deltaTime);
        float rotationLerp = 1f - Mathf.Exp(-Mathf.Max(0.01f, followRotationSmooth) * deltaTime);

        cameraTransform.position = Vector3.Lerp(cameraTransform.position, desiredPosition, positionLerp);

        Vector3 lookTarget = followTarget.position +
                             horizontalRight * lookAtOffset.x +
                             Vector3.up * lookAtOffset.y +
                             horizontalForward * lookAtOffset.z;
        Quaternion desiredRotation = Quaternion.LookRotation((lookTarget - cameraTransform.position).normalized, Vector3.up);
        cameraTransform.rotation = Quaternion.Slerp(cameraTransform.rotation, desiredRotation, rotationLerp);
    }

    void UpdateFreeFly()
    {
        Camera cam = GetComponent<Camera>();
        if (cam == null) {
            cam = Camera.main;
        }

        if (cam == null) {
            return;
        }

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        float speedMultiplier = Input.GetKey(KeyCode.LeftShift) ? fastMoveMultiplier : 1f;
        float currentSpeed = moveSpeed * speedMultiplier;

        Vector3 moveDelta =
            cam.transform.forward * Input.GetAxis("Vertical") +
            cam.transform.right * Input.GetAxis("Horizontal");

        if (Input.GetKey(KeyCode.E)) {
            moveDelta += Vector3.up;
        }

        if (Input.GetKey(KeyCode.Q)) {
            moveDelta += Vector3.down;
        }

        cam.transform.position += moveDelta * currentSpeed * deltaTime;

        bool canLook = !holdRightMouseToLook || Input.GetMouseButton(1);

        if (lockCursorWhileLooking) {
            Cursor.lockState = canLook ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !canLook;
        }

        if (canLook) {
            cam.transform.Rotate(new Vector3(-Input.GetAxis("Mouse Y"), 0f, 0f) * mouseSensitivity, Space.Self);
            cam.transform.Rotate(new Vector3(0f, Input.GetAxis("Mouse X"), 0f) * mouseSensitivity, Space.World);
        }
    }

    void UpdateCursorForFollowMode()
    {
        UnlockCursor();
    }

    void UnlockCursor()
    {
        if (!lockCursorWhileLooking) {
            return;
        }

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }
}


