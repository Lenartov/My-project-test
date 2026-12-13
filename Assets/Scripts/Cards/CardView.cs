using UnityEngine;
using UnityEngine.Rendering;

namespace RealtimeCardPrototype
{
    [DefaultExecutionOrder(-100)]
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(BoxCollider))]
    public sealed class CardView : MonoBehaviour
    {
        [SerializeField] private CardTeam team;
        [SerializeField] private TextMesh titleText;
        [SerializeField] private TextMesh bodyText;
        [SerializeField] private Renderer bodyRenderer;
        [SerializeField] private Transform model;
        [SerializeField] private float overlayHeight = 0.116f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private readonly Renderer[] powerOutlineRenderers = new Renderer[4];
        private Renderer[] modelRenderers;
        private Renderer[] shadowRenderers;
        private ShadowCastingMode[] originalShadowModes;
        private bool shadowCastingEnabled = true;
        private CardMotionEffects motionEffects;
        private CardFaceLabels faceLabels;
        private Color baseBodyColor = Color.white;
        private Color baseTextColor = Color.white;
        private int displayedPowerStacks;

        public CardTeam Team => team;
        public Rigidbody Body { get; private set; }
        public BoxCollider Collider { get; private set; }
        public float OverlayHeight => overlayHeight;
        internal CardKind Kind { get; private set; }

        private void Awake()
        {
            Body = GetComponent<Rigidbody>();
            Collider = GetComponent<BoxCollider>();
        }

        public void Configure(CardTeam cardTeam, string title, string body, Color bodyColor, Color textColor)
        {
            team = cardTeam;

            if (bodyRenderer != null)
            {
                bodyRenderer.sharedMaterial = PrototypeMaterials.Create(bodyColor, 0.52f);
                baseBodyColor = bodyColor;
            }

            baseTextColor = textColor;

            if (titleText != null)
            {
                titleText.text = title;
                titleText.color = textColor;
            }

            if (bodyText != null)
            {
                bodyText.text = body;
                bodyText.color = textColor;
            }
        }

        public void SetAvailable(bool isAvailable)
        {
            Color bodyColor = isAvailable ? baseBodyColor : Color.Lerp(baseBodyColor, Color.gray, 0.78f);
            Color textColor = isAvailable ? baseTextColor : new Color(0.62f, 0.62f, 0.62f, 1f);

            if (bodyRenderer != null)
            {
                bodyRenderer.material.color = bodyColor;

                if (bodyRenderer.material.HasProperty("_BaseColor"))
                {
                    bodyRenderer.material.SetColor("_BaseColor", bodyColor);
                }
            }

            if (modelRenderers != null)
            {
                SetModelAvailability(isAvailable);
                faceLabels.SetAvailable(isAvailable);
            }

            if (titleText != null)
            {
                titleText.color = textColor;
            }

            if (bodyText != null)
            {
                bodyText.color = textColor;
            }
        }

        internal void UseFace(CardView source)
        {
            // Clone only the authored artwork. The source prefab owns its legacy input behaviour.
            model.gameObject.SetActive(false);
            Destroy(model.gameObject);
            model = Instantiate(source.model, transform, false);
        }

        public void ConfigurePlayer(CardDefinition definition, Vector2 size)
        {
            Kind = definition.Kind;
            Vector3 colliderSize = Collider.size;
            Vector3 modelScale = model.localScale;
            modelScale.x *= size.x / colliderSize.x;
            modelScale.z *= size.y / colliderSize.z;
            model.localScale = modelScale;
            // The turret's imported mesh has its mana badge on the opposite end.
            float modelForward = Kind == CardKind.Turret ? -1f : 1f;
            if (modelForward < 0f)
            {
                model.Rotate(0f, 180f, 0f, Space.Self);
            }

            Collider.size = new Vector3(size.x, colliderSize.y, size.y);
            modelRenderers = model.GetComponentsInChildren<Renderer>();

            faceLabels = new CardFaceLabels(transform, model, definition, modelForward);
            team = CardTeam.Player;
            CreatePowerOutline(size);
            switch (Kind)
            {
                case CardKind.Expose:
                case CardKind.Grav:
                case CardKind.Strike:
                case CardKind.Heavy:
                case CardKind.Blast:
                case CardKind.Block:
                case CardKind.Shock:
                case CardKind.Poison:
                case CardKind.Focus:
                case CardKind.Turret:
                case CardKind.Pierce:
                case CardKind.Power:
                    motionEffects = gameObject.AddComponent<CardMotionEffects>();
                    motionEffects.Configure(Kind, GetComponent<IHandCard>(), size.x, overlayHeight);
                    break;
                default:
                    AddMotionTrail(gameObject, definition.Color);
                    break;
            }
        }

        internal void SetEffectLabelVisible(bool visible)
        {
            faceLabels.SetEffectVisible(visible);
        }

        internal void SetShadowCasting(bool enabled)
        {
            if (shadowCastingEnabled == enabled) return;

            if (shadowRenderers == null)
            {
                shadowRenderers = GetComponentsInChildren<Renderer>(true);
                originalShadowModes = new ShadowCastingMode[shadowRenderers.Length];
                for (int i = 0; i < shadowRenderers.Length; i++)
                    originalShadowModes[i] = shadowRenderers[i].shadowCastingMode;
            }

            for (int i = 0; i < shadowRenderers.Length; i++)
            {
                Renderer renderer = shadowRenderers[i];
                if (renderer != null)
                    renderer.shadowCastingMode = enabled ? originalShadowModes[i] : ShadowCastingMode.Off;
            }

            shadowCastingEnabled = enabled;
        }

        internal void ReleaseMotionEffects()
        {
            if (motionEffects != null)
            {
                motionEffects.Release();
                motionEffects = null;
            }
        }

        private void SetModelAvailability(bool isAvailable)
        {
            MaterialPropertyBlock properties = new MaterialPropertyBlock();
            foreach (Renderer renderer in modelRenderers)
            {
                Material[] materials = renderer.sharedMaterials;
                for (int index = 0; index < materials.Length; index++)
                {
                    if (isAvailable)
                    {
                        renderer.SetPropertyBlock(null, index);
                        continue;
                    }

                    Material material = materials[index];
                    int colorId = material.HasProperty(BaseColorId) ? BaseColorId : ColorId;
                    Color originalColor = material.GetColor(colorId);
                    Color color = Color.Lerp(originalColor, Color.gray * 0.55f, 0.75f);
                    color.a = originalColor.a;
                    properties.SetColor(colorId, color);
                    renderer.SetPropertyBlock(properties, index);
                    properties.Clear();
                }
            }
        }

        public void SetPowerOutline(int stacks)
        {
            bool isActive = stacks > 0;
            Color color = GetPowerOutlineColor(stacks);

            for (int i = 0; i < powerOutlineRenderers.Length; i++)
            {
                Renderer outline = powerOutlineRenderers[i];
                if (outline == null)
                {
                    continue;
                }

                outline.gameObject.SetActive(isActive);
                if (isActive)
                {
                    DisableAndDestroyCollider(outline.GetComponent<Collider>());
                    outline.material.color = color;

                    if (outline.material.HasProperty("_BaseColor"))
                    {
                        outline.material.SetColor("_BaseColor", color);
                    }
                }
            }

            if (stacks > displayedPowerStacks)
            {
                CardCombatEffects.ConfirmPower(this, color);
            }

            displayedPowerStacks = stacks;
        }

        public static CardView Create(string name, Vector3 position, Vector2 size, Color color, CardTeam team)
        {
            GameObject root = new GameObject(name);
            root.transform.position = position;

            CardView view = root.AddComponent<CardView>();
            BoxCollider collider = root.GetComponent<BoxCollider>();
            collider.size = new Vector3(size.x, 0.18f, size.y);

            Rigidbody body = root.GetComponent<Rigidbody>();
            body.mass = team == CardTeam.Player ? 0.85f : 2.2f;
            body.linearDamping = 5.5f;
            body.angularDamping = 8f;
            body.useGravity = false;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visual.name = "Body";
            visual.transform.SetParent(root.transform, false);
            visual.transform.localScale = new Vector3(size.x, 0.14f, size.y);
            DisableAndDestroyCollider(visual.GetComponent<Collider>());

            Renderer renderer = visual.GetComponent<Renderer>();
            renderer.sharedMaterial = PrototypeMaterials.Create(color, 0.52f);

            float textScale = team == CardTeam.Enemy ? 0.8f : 1f;
            TextMesh title = CreateText("Title", root.transform, new Vector3(0f, 0.105f, size.y * 0.22f), 0.073f * textScale, FontStyle.Bold);
            TextMesh bodyText = CreateText("BodyText", root.transform, new Vector3(0f, 0.108f, -size.y * 0.2f), 0.043f * textScale, FontStyle.Normal);

            view.bodyRenderer = renderer;
            view.titleText = title;
            view.bodyText = bodyText;
            view.Configure(team, name, string.Empty, color, Color.white);

            return view;
        }

        private static void AddMotionTrail(GameObject root, Color color)
        {
            TrailRenderer trail = root.AddComponent<TrailRenderer>();
            trail.time = 0.22f;
            trail.minVertexDistance = 0.035f;
            trail.startWidth = 0.42f;
            trail.endWidth = 0.02f;
            trail.numCapVertices = 4;
            trail.alignment = LineAlignment.View;
            trail.textureMode = LineTextureMode.Stretch;
            trail.emitting = true;

            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[]
                {
                    new GradientColorKey(color, 0f),
                    new GradientColorKey(color, 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.55f, 0f),
                    new GradientAlphaKey(0f, 1f)
                });
            trail.colorGradient = gradient;

            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Unlit");
            }

            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }

            trail.sharedMaterial = new Material(shader)
            {
                color = color
            };
        }

        private void CreatePowerOutline(Vector2 size)
        {
            Color color = GetPowerOutlineColor(1);
            powerOutlineRenderers[0] = CreateOutlineSegment("Power Outline Top", new Vector3(0f, overlayHeight, size.y * 0.5f), new Vector3(size.x + 0.1f, 0.026f, 0.045f), color);
            powerOutlineRenderers[1] = CreateOutlineSegment("Power Outline Bottom", new Vector3(0f, overlayHeight, -size.y * 0.5f), new Vector3(size.x + 0.1f, 0.026f, 0.045f), color);
            powerOutlineRenderers[2] = CreateOutlineSegment("Power Outline Left", new Vector3(-size.x * 0.5f, overlayHeight, 0f), new Vector3(0.045f, 0.026f, size.y + 0.1f), color);
            powerOutlineRenderers[3] = CreateOutlineSegment("Power Outline Right", new Vector3(size.x * 0.5f, overlayHeight, 0f), new Vector3(0.045f, 0.026f, size.y + 0.1f), color);
            SetPowerOutline(0);
        }

        private Renderer CreateOutlineSegment(string segmentName, Vector3 localPosition, Vector3 localScale, Color color)
        {
            GameObject segment = GameObject.CreatePrimitive(PrimitiveType.Cube);
            segment.name = segmentName;
            segment.transform.SetParent(transform, false);
            segment.transform.localPosition = localPosition;
            segment.transform.localScale = localScale;
            DisableAndDestroyCollider(segment.GetComponent<Collider>());

            Renderer renderer = segment.GetComponent<Renderer>();
            renderer.sharedMaterial = PrototypeMaterials.Create(color, 0.2f);
            return renderer;
        }

        private Color GetPowerOutlineColor(int stacks)
        {
            switch (Mathf.Clamp(stacks, 1, 3))
            {
                case 1:
                    return new Color(1f, 0.92f, 0.08f);
                case 2:
                    return new Color(1f, 0.48f, 0.08f);
                default:
                    return new Color(1f, 0.05f, 0.02f);
            }
        }

        private static TextMesh CreateText(string name, Transform parent, Vector3 localPosition, float characterSize, FontStyle style)
        {
            GameObject textObject = new GameObject(name);
            textObject.transform.SetParent(parent, false);
            textObject.transform.localPosition = localPosition;
            textObject.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);

            TextMesh text = textObject.AddComponent<TextMesh>();
            text.anchor = TextAnchor.MiddleCenter;
            text.alignment = TextAlignment.Center;
            text.characterSize = characterSize;
            text.fontSize = 64;
            text.fontStyle = style;
            text.color = Color.white;

            MeshRenderer renderer = textObject.GetComponent<MeshRenderer>();
            renderer.sortingOrder = 10;

            return text;
        }

        private static void DisableAndDestroyCollider(Collider collider)
        {
            if (collider == null)
            {
                return;
            }

            collider.enabled = false;
            Destroy(collider);
        }
    }
}
