using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RealtimeCardPrototype
{
    [DefaultExecutionOrder(-50)]
    public sealed class OverworldCameraController : MonoBehaviour
    {
        private const float ZoomSpeed = 3f;
        private const float MinZoom = 4.5f;
        private const float MaxZoom = 12f;
        private const float DragThreshold = 0.08f;
        private const float MapEdgePadding = 0.35f;

        private Camera controlledCamera;
        private float mapHalfSize;
        private Vector3 dragStartGroundPoint;
        private bool isDragging;
        private bool panArmed;
        private bool rotating;
        private Vector3 battleCenter;
        private float battlePanRadius;
        private float battleMinZoom;
        private float battleMaxZoom;
        private float battleTargetZoom;
        private float battleRotationLimit;
        private float battleYaw;
        private System.Func<Vector2, bool> blocksPan;
        private bool battleMode;

        public event System.Action<OverworldLocation> LocationClicked;

        public void Configure(float mapSize)
        {
            controlledCamera = GetComponent<Camera>();
            mapHalfSize = mapSize * 0.5f;
        }

        internal Vector3 ConfigureBattle(Vector3 center, float panRadius, float minZoom, float maxZoom,
            float initialZoom, float rotationLimit, System.Func<Vector2, bool> blocksPan)
        {
            controlledCamera = GetComponent<Camera>();
            battleMode = true;
            battleCenter = center;
            battlePanRadius = panRadius;
            battleMinZoom = minZoom;
            battleMaxZoom = Mathf.Max(minZoom, maxZoom);
            battleTargetZoom = Mathf.Clamp(initialZoom, battleMinZoom, battleMaxZoom);
            battleRotationLimit = rotationLimit;
            battleYaw = 0f;
            this.blocksPan = blocksPan;
            return battleCenter - transform.forward * battleTargetZoom;
        }

        private void OnDisable() => CancelGesture();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) CancelGesture();
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (controlledCamera == null || mouse == null || !Application.isFocused) return;
            Vector2 pointer = mouse.position.ReadValue();
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool canStartGesture = !overUi && controlledCamera.pixelRect.Contains(pointer);
            float wheel = canStartGesture ? Input.mouseScrollDelta.y : 0f;

            if (!mouse.middleButton.isPressed) rotating = false;
            if (battleMode && battleRotationLimit > 0f && canStartGesture && mouse.middleButton.wasPressedThisFrame)
            {
                CancelGesture();
                rotating = true;
            }

            if (rotating)
            {
                UpdateZoom(wheel);
                RotateBattleView(mouse.delta.ReadValue().x);
                return;
            }

            if (mouse.leftButton.wasPressedThisFrame)
            {
                isDragging = false;
                panArmed = canStartGesture && blocksPan?.Invoke(pointer) != true &&
                    TryGetGroundPoint(pointer, out dragStartGroundPoint);
            }

            UpdateZoom(wheel);
            if (panArmed && mouse.leftButton.isPressed && TryGetGroundPoint(pointer, out Vector3 currentGroundPoint))
            {
                Vector3 displacement = dragStartGroundPoint - currentGroundPoint;
                if (displacement.sqrMagnitude > DragThreshold * DragThreshold)
                {
                    isDragging = true;
                }

                if (isDragging)
                {
                    transform.position += displacement;
                    // Re-anchor at a battle edge so reversing the mouse moves the view immediately.
                    if (battleMode && ClampBattleFocus())
                    {
                        TryGetGroundPoint(pointer, out dragStartGroundPoint);
                    }
                }
            }

            if (!battleMode && panArmed && mouse.leftButton.wasReleasedThisFrame && !isDragging && canStartGesture)
            {
                Ray ray = controlledCamera.ScreenPointToRay(pointer);
                if (Physics.Raycast(ray, out RaycastHit hit) && hit.collider.TryGetComponent(out OverworldLocation location))
                {
                    LocationClicked?.Invoke(location);
                }
            }

            if (!mouse.leftButton.isPressed)
            {
                panArmed = false;
                isDragging = false;
            }

            if (!battleMode) ClampToMapBounds();
        }

        private void UpdateZoom(float wheel)
        {
            if (!battleMode)
            {
                controlledCamera.orthographicSize = Mathf.Clamp(
                    controlledCamera.orthographicSize - wheel * ZoomSpeed, MinZoom, MaxZoom);
                return;
            }

            if (!TryGetGroundPoint(controlledCamera.pixelRect.center, out Vector3 focus)) return;
            battleTargetZoom = Mathf.Clamp(battleTargetZoom - wheel * ZoomSpeed, battleMinZoom, battleMaxZoom);
            float distance = Vector3.Dot(focus - transform.position, transform.forward);
            if (Mathf.Abs(distance - battleTargetZoom) < 0.001f) return;
            float blend = 1f - Mathf.Exp(-20f * Time.unscaledDeltaTime);
            float zoom = Mathf.Lerp(distance, battleTargetZoom, blend);
            transform.position = focus - transform.forward * zoom;
        }

        private void RotateBattleView(float pointerDelta)
        {
            if (!TryGetGroundPoint(controlledCamera.pixelRect.center, out Vector3 focus)) return;
            float yaw = Mathf.Clamp(battleYaw + pointerDelta * 0.12f, -battleRotationLimit, battleRotationLimit);
            transform.RotateAround(focus, Vector3.up, yaw - battleYaw);
            battleYaw = yaw;
        }

        private bool ClampBattleFocus()
        {
            if (!TryGetGroundPoint(controlledCamera.pixelRect.center, out Vector3 focus)) return false;
            Vector3 offset = focus - battleCenter;
            offset.y = 0f;
            if (offset.sqrMagnitude <= battlePanRadius * battlePanRadius) return false;
            transform.position += Vector3.ClampMagnitude(offset, battlePanRadius) - offset;
            return true;
        }

        private void CancelGesture()
        {
            isDragging = false;
            panArmed = false;
            rotating = false;
        }

        private bool TryGetGroundPoint(Vector3 screenPosition, out Vector3 groundPoint)
        {
            Ray ray = controlledCamera.ScreenPointToRay(screenPosition);
            Plane groundPlane = new Plane(Vector3.up, battleMode ? battleCenter : Vector3.zero);
            if (groundPlane.Raycast(ray, out float distance))
            {
                groundPoint = ray.GetPoint(distance);
                return true;
            }

            groundPoint = Vector3.zero;
            return false;
        }

        private void ClampToMapBounds()
        {
            TryGetGroundPoint(new Vector3(0f, 0f), out Vector3 bottomLeft);
            TryGetGroundPoint(new Vector3(Screen.width, 0f), out Vector3 bottomRight);
            TryGetGroundPoint(new Vector3(0f, Screen.height), out Vector3 topLeft);
            TryGetGroundPoint(new Vector3(Screen.width, Screen.height), out Vector3 topRight);

            float minX = Mathf.Min(bottomLeft.x, bottomRight.x, topLeft.x, topRight.x);
            float maxX = Mathf.Max(bottomLeft.x, bottomRight.x, topLeft.x, topRight.x);
            float minZ = Mathf.Min(bottomLeft.z, bottomRight.z, topLeft.z, topRight.z);
            float maxZ = Mathf.Max(bottomLeft.z, bottomRight.z, topLeft.z, topRight.z);
            float edge = mapHalfSize - MapEdgePadding;
            Vector3 position = transform.position;

            if (minX < -edge) position.x += -edge - minX;
            else if (maxX > edge) position.x += edge - maxX;
            if (minZ < -edge) position.z += -edge - minZ;
            else if (maxZ > edge) position.z += edge - maxZ;

            transform.position = position;
        }
    }
}
