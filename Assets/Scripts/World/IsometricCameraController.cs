using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace RealtimeCardPrototype
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Camera))]
    public sealed class IsometricCameraController : MonoBehaviour
    {
        [SerializeField, Tooltip("World Y used for drag, orbit pivot and zoom anchoring. No terrain collider is required.")]
        private float groundHeight;
        [SerializeField, Min(0f)] private float rotationSensitivity = 0.2f;
        [SerializeField, Min(0f), Tooltip("World units moved per mouse wheel step.")]
        private float zoomSensitivity = 3f;
        [SerializeField, Min(0.01f), Tooltip("Minimum distance to the reference ground point at the center of the view.")]
        private float minZoom = 6f;
        [SerializeField, Min(0.01f), Tooltip("Maximum distance to the reference ground point at the center of the view.")]
        private float maxZoom = 80f;
        [SerializeField, Min(0f), Tooltip("Pointer movement in pixels before a left-button gesture starts panning.")]
        private float dragThreshold = 6f;

        private Camera controlledCamera;
        private Vector3 dragAnchor;
        private Vector3 orbitPivot;
        private bool panning;
        private bool rotating;
        private bool panArmed;
        private Vector2 pressPosition;

        public bool IsDragging => panning || rotating;
        public float DragThreshold => dragThreshold;

        private void Awake()
        {
            controlledCamera = GetComponent<Camera>();
        }

        private void OnValidate()
        {
            maxZoom = Mathf.Max(minZoom, maxZoom);
        }

        private void OnDisable() => EndGesture();

        private void OnApplicationFocus(bool focused)
        {
            if (!focused) EndGesture();
        }

        private void Update()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return;
            Vector2 position = mouse.position.ReadValue();
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            bool inViewport = controlledCamera.pixelRect.Contains(position);

            if (!mouse.leftButton.isPressed) { panning = false; panArmed = false; }
            if (!mouse.middleButton.isPressed) rotating = false;
            if (!overUi && inViewport)
            {
                if (mouse.middleButton.wasPressedThisFrame)
                {
                    rotating = TryGetGroundPoint(controlledCamera.pixelRect.center, out orbitPivot);
                    panning = false;
                    panArmed = false;
                }
                else if (mouse.leftButton.wasPressedThisFrame && !mouse.middleButton.isPressed)
                {
                    panArmed = TryGetGroundPoint(position, out dragAnchor);
                    pressPosition = position;
                    panning = false;
                }
            }

            if (panArmed && (position - pressPosition).sqrMagnitude > dragThreshold * dragThreshold) panning = true;
            if (rotating)
            {
                // Pointer delta is already a displacement, so it must not be multiplied by deltaTime.
                float angle = mouse.delta.ReadValue().x * rotationSensitivity;
                transform.RotateAround(orbitPivot, Vector3.up, angle);
            }
            else if (panning && TryGetGroundPoint(position, out Vector3 groundPoint))
            {
                transform.position += dragAnchor - groundPoint;
            }

            float scroll = mouse.scroll.ReadValue().y;
            if (!overUi && inViewport && scroll != 0f &&
                TryGetGroundPoint(controlledCamera.pixelRect.center, out Vector3 focus))
            {
                bool anchored = TryGetGroundPoint(position, out Vector3 before);
                float distance = Vector3.Dot(focus - transform.position, transform.forward);
                float zoom = Mathf.Clamp(distance - scroll / 120f * zoomSensitivity, minZoom, maxZoom);
                transform.position += transform.forward * (distance - zoom);
                if (anchored && TryGetGroundPoint(position, out Vector3 after)) transform.position += before - after;
            }
        }

        private bool TryGetGroundPoint(Vector2 screenPosition, out Vector3 point)
        {
            Plane ground = new Plane(Vector3.up, new Vector3(0f, groundHeight, 0f));
            Ray ray = controlledCamera.ScreenPointToRay(screenPosition);
            if (ground.Raycast(ray, out float distance))
            {
                point = ray.GetPoint(distance);
                return true;
            }
            point = default;
            return false;
        }

        private void EndGesture()
        {
            panning = false;
            rotating = false;
            panArmed = false;
        }
    }
}
