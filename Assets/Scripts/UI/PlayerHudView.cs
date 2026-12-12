using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealtimeCardPrototype
{
    internal sealed class PlayerHudView
    {
        private const float DamageFlashFadeSpeed = 0.75f;

        private readonly Transform parent;
        private Text deckStatusText;
        private ManaCrystalGraphic manaRing;
        private Text manaValue;
        private ManaOrbGraphic manaOrb;
        private int displayedMana = -1;
        private PlayerHealthBar healthBar;
        private Text playerHealthText;
        private float displayedHealth = -1f;
        private Text damageWindowText;
        private Image damageFlashImage;
        private float damageFlashAlpha;

        public PlayerHudView(Transform parent)
        {
            this.parent = parent;
        }

        public void Create()
        {
            EnsureEventSystem();

            GameObject canvasObject = new GameObject("Prototype UI");
            canvasObject.transform.SetParent(parent, false);
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            deckStatusText = CreateStatusText(canvasObject.transform);
            damageWindowText = CreateDamageWindowText(canvasObject.transform);
            CreateManaIndicator(canvasObject.transform);
            damageFlashImage = CreateDamageFlash(canvasObject.transform);
            CreateHealthBar(canvasObject.transform);
        }

        public void RefreshDeck(CardDeckRuntime deck, PlayerManaState mana, int handCount, int maxHandSize, float nextDrawSeconds)
        {
            if (deckStatusText == null || deck == null)
            {
                return;
            }

            manaRing.SetProgress(mana.RegenProgress, mana.IsFull);
            manaOrb.SetMana(mana.CurrentMana, mana.EffectiveMaxMana);
            if (displayedMana != mana.CurrentMana)
            {
                displayedMana = mana.CurrentMana;
                manaValue.text = displayedMana.ToString();
            }
            manaValue.color = mana.IsFull ? new Color(1f, 0.9f, 0.42f) : Color.white;

            string drawLabel = handCount >= maxHandSize ? "hand full" : $"{nextDrawSeconds:0.0}s";
            deckStatusText.text = $"Deck {deck.DrawCount}  Hand {handCount}/{maxHandSize}  Discard {deck.DiscardCount}  Draw {drawLabel}";
        }

        public void RefreshHealth(PlayerHealthState health)
        {
            float value = healthBar.ShowingDefeat ? 0f : health.CurrentHealth;
            if (displayedHealth == value) return;

            healthBar.SetHealth(health.CurrentHealth / health.MaxHealth, displayedHealth < 0f);
            displayedHealth = value;
            playerHealthText.text = $"{value:0} / {health.MaxHealth:0}";
        }

        public void RefreshDamageWindow(float windowSeconds)
        {
            if (damageWindowText != null)
            {
                int damage = DamageWindowTracker.GetRecentDamage(windowSeconds);
                damageWindowText.text = $"DMG {windowSeconds:0}s\n{damage}";
            }
        }

        public void ShowHealing(PlayerHealthState health)
        {
            healthBar.PlayHeal();
            RefreshHealth(health);
        }

        public void ShowDamageFlash(bool defeated)
        {
            healthBar.PlayHit(defeated);
            float alpha = defeated ? 0.82f : 0.28f;
            damageFlashAlpha = Mathf.Max(damageFlashAlpha, alpha);
            UpdateDamageFlash();
        }

        public void Tick(float deltaTime)
        {
            healthBar.Tick(Time.unscaledDeltaTime);
            manaOrb.Tick(Time.unscaledDeltaTime);
            if (damageFlashAlpha <= 0f)
            {
                return;
            }

            damageFlashAlpha = Mathf.Max(0f, damageFlashAlpha - deltaTime * DamageFlashFadeSpeed);
            UpdateDamageFlash();
        }

        private Text CreateStatusText(Transform canvas)
        {
            Text text = CreateText("Deck Status", canvas, 14, TextAnchor.UpperCenter, Color.white);
            RectTransform rect = text.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -18f);
            rect.sizeDelta = new Vector2(880f, 34f);
            return text;
        }

        private void CreateHealthBar(Transform canvas)
        {
            GameObject bar = new GameObject("Player Health", typeof(RectTransform), typeof(CanvasRenderer), typeof(PlayerHealthBar));
            bar.transform.SetParent(canvas, false);
            healthBar = bar.GetComponent<PlayerHealthBar>();
            healthBar.raycastTarget = false;
            RectTransform rect = healthBar.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = new Vector2(24f, -18f);
            rect.sizeDelta = new Vector2(294f, 54f);

            playerHealthText = CreateText("Health Value", rect, 23, TextAnchor.MiddleCenter, Color.white);
            playerHealthText.fontStyle = FontStyle.Bold;
            playerHealthText.alignByGeometry = true;
            playerHealthText.rectTransform.sizeDelta = new Vector2(150f, 42f);
            Outline outline = playerHealthText.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.16f, 0.02f, 0.06f, 0.9f);
            outline.effectDistance = new Vector2(1.5f, -1.5f);
        }

        private Text CreateDamageWindowText(Transform canvas)
        {
            Text text = CreateText("Recent Damage Meter", canvas, 18, TextAnchor.MiddleLeft, new Color(0.92f, 0.96f, 1f, 1f));
            text.fontStyle = FontStyle.Bold;
            RectTransform rect = text.rectTransform;
            rect.anchorMin = new Vector2(0f, 0.5f);
            rect.anchorMax = new Vector2(0f, 0.5f);
            rect.pivot = new Vector2(0f, 0.5f);
            rect.anchoredPosition = new Vector2(24f, 0f);
            rect.sizeDelta = new Vector2(170f, 58f);
            return text;
        }

        private Image CreateDamageFlash(Transform canvas)
        {
            GameObject imageObject = new GameObject("Damage Flash");
            imageObject.transform.SetParent(canvas, false);
            RectTransform rect = imageObject.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image image = imageObject.AddComponent<Image>();
            image.color = Color.clear;
            image.raycastTarget = false;
            return image;
        }

        private void CreateManaIndicator(Transform canvas)
        {
            GameObject icon = new GameObject("Mana Orb Ring", typeof(RectTransform), typeof(CanvasRenderer), typeof(ManaCrystalGraphic));
            icon.transform.SetParent(canvas, false);
            manaRing = icon.GetComponent<ManaCrystalGraphic>();
            manaRing.raycastTarget = false;
            RectTransform rect = manaRing.rectTransform;
            rect.anchorMin = rect.anchorMax = new Vector2(1f, 0.5f);
            rect.anchoredPosition = new Vector2(-100f, 0f);
            rect.sizeDelta = new Vector2(152f, 152f);

            GameObject orb = new GameObject("Mana Orb", typeof(RectTransform), typeof(CanvasRenderer), typeof(ManaOrbGraphic));
            orb.transform.SetParent(rect, false);
            manaOrb = orb.GetComponent<ManaOrbGraphic>();
            manaOrb.raycastTarget = false;
            manaOrb.rectTransform.sizeDelta = new Vector2(120f, 120f);

            manaValue = CreateText("Mana Value", rect, 42, TextAnchor.MiddleCenter, Color.white);
            manaValue.fontStyle = FontStyle.Bold;
            manaValue.alignByGeometry = true;
            manaValue.rectTransform.sizeDelta = new Vector2(96f, 80f);
            Outline outline = manaValue.gameObject.AddComponent<Outline>();
            outline.effectColor = new Color(0.015f, 0.04f, 0.2f, 0.95f);
            outline.effectDistance = new Vector2(2f, -2f);
        }

        private static Text CreateText(string name, Transform parent, int fontSize, TextAnchor alignment, Color color)
        {
            GameObject textObject = new GameObject(name);
            textObject.transform.SetParent(parent, false);
            Text text = textObject.AddComponent<Text>();
            text.font = GetBuiltinFont();
            text.fontSize = fontSize;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            return text;
        }

        private void UpdateDamageFlash()
        {
            if (damageFlashImage != null)
            {
                damageFlashImage.color = new Color(1f, 0.03f, 0.02f, damageFlashAlpha);
            }
        }

        private static void EnsureEventSystem()
        {
            if (EventSystem.current == null)
            {
                GameObject eventSystemObject = new GameObject("EventSystem");
                eventSystemObject.AddComponent<EventSystem>();
                eventSystemObject.AddComponent<StandaloneInputModule>();
            }
        }

        private static Font GetBuiltinFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
    }
}
