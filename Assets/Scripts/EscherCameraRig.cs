using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace Rulebreakers.PuzzleGen
{
    public class EscherCameraRig : MonoBehaviour
    {
        [Header("Camera Reference")]
        public Camera targetCamera;

        [Header("Starting View (Semi-Top Escher Angle)")]
        public Vector3 initialRigPosition = new Vector3(4f, 0f, 3.5f);
        public Vector3 cameraLocalOffset = new Vector3(0f, 9.5f, -7.5f);
        public float cameraPitchAngle = 52f;

        [Header("Pan & Zoom Settings")]
        public float panSpeed = 8f;
        public float smoothTime = 0.12f;
        public float zoomSpeed = 6f;
        public float minDistance = 5f;
        public float maxDistance = 20f;

        private Vector3 _desiredRigPos;
        private Vector3 _panVelocity;
        private float _currentDistance;

        private void Awake()
        {
            if (targetCamera == null)
                targetCamera = GetComponentInChildren<Camera>();

            if (targetCamera == null)
                targetCamera = Camera.main;

            _desiredRigPos = initialRigPosition;
            transform.position = _desiredRigPos;

            _currentDistance = Mathf.Clamp(cameraLocalOffset.magnitude, minDistance, maxDistance);
            ApplyCameraTransform();
        }

        private void LateUpdate()
        {
            ReadPanAndZoomInput();
            transform.position = Vector3.SmoothDamp(transform.position, _desiredRigPos, ref _panVelocity, smoothTime);
            ApplyCameraTransform();
        }

        private void ReadPanAndZoomInput()
        {
            Vector2 moveInput = Vector2.zero;
            float scrollDelta = 0f;

#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) moveInput.y += 1f;
                if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) moveInput.y -= 1f;
                if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) moveInput.x -= 1f;
                if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) moveInput.x += 1f;
            }
            if (Mouse.current != null)
            {
                scrollDelta = Mouse.current.scroll.ReadValue().y / 120f;
            }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
            if (moveInput == Vector2.zero)
            {
                moveInput.x = Input.GetAxisRaw("Horizontal");
                moveInput.y = Input.GetAxisRaw("Vertical");
            }
            if (Mathf.Approximately(scrollDelta, 0f))
            {
                scrollDelta = Input.mouseScrollDelta.y;
            }
#endif

            if (moveInput.sqrMagnitude > 0.001f)
            {
                Vector3 forward = new Vector3(transform.forward.x, 0f, transform.forward.z).normalized;
                if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
                Vector3 right = new Vector3(transform.right.x, 0f, transform.right.z).normalized;

                Vector3 moveDir = (right * moveInput.x + forward * moveInput.y).normalized;
                _desiredRigPos += moveDir * panSpeed * Time.unscaledDeltaTime;
            }

            if (!Mathf.Approximately(scrollDelta, 0f))
            {
                _currentDistance = Mathf.Clamp(_currentDistance - scrollDelta * zoomSpeed, minDistance, maxDistance);
            }
        }

        private void ApplyCameraTransform()
        {
            if (targetCamera == null) return;

            Quaternion pitchRot = Quaternion.Euler(cameraPitchAngle, 0f, 0f);
            Vector3 backDir = (pitchRot * Vector3.forward).normalized;
            targetCamera.transform.position = transform.position - backDir * _currentDistance;
            targetCamera.transform.rotation = pitchRot;
        }
    }
}