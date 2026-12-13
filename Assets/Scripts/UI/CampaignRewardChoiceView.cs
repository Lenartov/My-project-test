using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealtimeCardPrototype
{
    internal sealed class CampaignRewardChoiceView
    {
        private readonly Transform parent;
        private GameObject root;
        private Text heading;
        private Action<CardDefinition> onCardSelected;

        public CampaignRewardChoiceView(Transform parent)
        {
            this.parent = parent;
        }

        public void Show(int completedWave, List<CardDefinition> choices, Action<CardDefinition> selectionHandler)
        {
            EnsureCreated();
            onCardSelected = selectionHandler;
            heading.text = $"WAVE {completedWave} CLEAR\nCHOOSE ONE CARD";
            CreateChoiceButtons(choices);
            root.SetActive(true);
        }

        internal void ShowRun(string title, List<CardDefinition> choices, Action<CardDefinition> select,
            string action, Action proceed)
        {
            EnsureCreated();
            heading.text = title;
            onCardSelected = select;
            Transform parent = CreateChoiceButtons(choices);
            Image background = new GameObject(action, typeof(RectTransform)).AddComponent<Image>();
            background.transform.SetParent(parent, false);
            background.color = new Color(0.16f, 0.27f, 0.29f);
            background.rectTransform.sizeDelta = new Vector2(300f, 70f);
            background.rectTransform.anchoredPosition = new Vector2(0f, choices.Count == 0 ? 0f : -250f);
            Button button = background.gameObject.AddComponent<Button>();
            button.targetGraphic = background;
            button.onClick.AddListener(() => proceed());
            Text label = CampaignUiFactory.CreateText("Action", background.transform, 25, TextAnchor.MiddleCenter, Color.white);
            label.rectTransform.sizeDelta = background.rectTransform.sizeDelta;
            label.text = action;
            root.SetActive(true);
        }

        public void Hide()
        {
            if (root != null)
            {
                root.SetActive(false);
            }
        }

        private void EnsureCreated()
        {
            if (root != null)
            {
                return;
            }

            CampaignUiFactory.EnsureEventSystem();
            root = new GameObject("Campaign Reward Choice");
            root.transform.SetParent(parent, false);
            Canvas canvas = root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            CanvasScaler scaler = root.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            root.AddComponent<GraphicRaycaster>();

            Image background = root.AddComponent<Image>();
            background.color = new Color(0.015f, 0.02f, 0.03f, 0.88f);

            heading = CampaignUiFactory.CreateText("Reward Heading", root.transform, 30, TextAnchor.MiddleCenter, Color.white);
            heading.fontStyle = FontStyle.Bold;
            RectTransform headingRect = heading.rectTransform;
            headingRect.anchorMin = new Vector2(0.5f, 0.5f);
            headingRect.anchorMax = new Vector2(0.5f, 0.5f);
            headingRect.pivot = new Vector2(0.5f, 0.5f);
            headingRect.anchoredPosition = new Vector2(0f, 190f);
            headingRect.sizeDelta = new Vector2(760f, 100f);
            root.SetActive(false);
        }

        private Transform CreateChoiceButtons(List<CardDefinition> choices)
        {
            Transform existingChoices = root.transform.Find("Choices");
            if (existingChoices != null)
            {
                UnityEngine.Object.Destroy(existingChoices.gameObject);
            }

            GameObject choicesObject = new GameObject("Choices", typeof(RectTransform));
            choicesObject.transform.SetParent(root.transform, false);
            for (int i = 0; i < choices.Count; i++)
            {
                CardDefinition definition = choices[i];
                GameObject buttonObject = new GameObject($"Choose {definition.Title}");
                buttonObject.transform.SetParent(choicesObject.transform, false);
                RectTransform rect = buttonObject.AddComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2((i - (choices.Count - 1) * 0.5f) * 270f, -20f);
                rect.sizeDelta = new Vector2(230f, 310f);

                Image image = buttonObject.AddComponent<Image>();
                image.color = definition.Color;
                Button button = buttonObject.AddComponent<Button>();
                button.targetGraphic = image;
                ColorBlock colors = button.colors;
                colors.normalColor = Color.white;
                colors.highlightedColor = Color.Lerp(definition.Color, Color.white, 0.2f);
                colors.pressedColor = Color.Lerp(definition.Color, Color.black, 0.22f);
                button.colors = colors;
                button.onClick.AddListener(() => onCardSelected(definition));

                Color textColor = CampaignUiFactory.GetReadableTextColor(definition.Color);
                Text label = CampaignUiFactory.CreateText("Card Label", buttonObject.transform, 25, TextAnchor.MiddleCenter, textColor);
                label.fontStyle = FontStyle.Bold;
                label.text = $"{definition.Title}\n\n{definition.Body}\n\nADD TO DECK";
                RectTransform labelRect = label.rectTransform;
                labelRect.anchorMin = Vector2.zero;
                labelRect.anchorMax = Vector2.one;
                labelRect.offsetMin = new Vector2(14f, 14f);
                labelRect.offsetMax = new Vector2(-14f, -14f);
            }
            return choicesObject.transform;
        }
    }

    internal static class CampaignUiFactory
    {
        public static Text CreateText(string name, Transform parent, int fontSize, TextAnchor alignment, Color color)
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

        public static void EnsureEventSystem()
        {
            if (EventSystem.current != null)
            {
                return;
            }

            GameObject eventSystemObject = new GameObject("EventSystem");
            eventSystemObject.AddComponent<EventSystem>();
            eventSystemObject.AddComponent<StandaloneInputModule>();
        }

        public static Color GetReadableTextColor(Color backgroundColor)
        {
            float luminance = backgroundColor.r * 0.2126f + backgroundColor.g * 0.7152f + backgroundColor.b * 0.0722f;
            return luminance > 0.62f ? Color.black : Color.white;
        }

        private static Font GetBuiltinFont()
        {
            Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return font != null ? font : Resources.GetBuiltinResource<Font>("Arial.ttf");
        }
    }
}
