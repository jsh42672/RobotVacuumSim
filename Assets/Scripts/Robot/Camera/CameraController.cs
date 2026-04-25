using UnityEngine;

public class CameraController : MonoBehaviour
{
    public float moveSpeed = 12f;
    public float fastMoveMultiplier = 2.5f;
    public float mouseSensitivity = 3f;
    public bool holdRightMouseToLook = true;
    public bool lockCursorWhileLooking = true;
    public bool useUnscaledTime;

    void Update()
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
}
