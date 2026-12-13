using System.Collections.Generic;
using UnityEngine;

namespace RealtimeCardPrototype
{
    internal sealed class PlayerManaState
    {
        private readonly int baseMaxMana;
        private readonly float baseRegenInterval;
        private float regenTimer;
        private float regenIntervalReduction;
        private int maxManaBonus;

        public PlayerManaState(int maxMana, int startingMana, float regenInterval)
        {
            baseMaxMana = Mathf.Max(0, maxMana);
            baseRegenInterval = regenInterval;
            CurrentMana = Mathf.Clamp(startingMana, 0, baseMaxMana);
        }

        public int CurrentMana { get; private set; }
        public int EffectiveMaxMana => Mathf.Max(0, baseMaxMana + maxManaBonus);
        public float EffectiveRegenInterval => Mathf.Max(0.2f, baseRegenInterval - regenIntervalReduction);

        public bool IsFull => CurrentMana >= EffectiveMaxMana;
        public float RegenProgress => IsFull ? 1f : Mathf.Clamp01(regenTimer / EffectiveRegenInterval);

        public void Tick(float seconds)
        {
            if (IsFull)
            {
                regenTimer = 0f;
                return;
            }

            regenTimer += seconds;
            while (regenTimer >= EffectiveRegenInterval && CurrentMana < EffectiveMaxMana)
            {
                regenTimer -= EffectiveRegenInterval;
                CurrentMana = Mathf.Min(EffectiveMaxMana, CurrentMana + 1);
            }

            if (IsFull)
            {
                regenTimer = 0f;
            }
        }

        public bool TrySpend(int amount)
        {
            if (CurrentMana < amount)
            {
                return false;
            }

            CurrentMana -= amount;
            return true;
        }

        public void Restore(int amount)
        {
            CurrentMana = Mathf.Min(EffectiveMaxMana, CurrentMana + Mathf.Max(0, amount));
            if (IsFull) regenTimer = 0f;
        }

        public void AddRegenIntervalReduction(float seconds)
        {
            regenIntervalReduction = Mathf.Max(0f, regenIntervalReduction + seconds);
        }

        public void RemoveRegenIntervalReduction(float seconds)
        {
            regenIntervalReduction = Mathf.Max(0f, regenIntervalReduction - seconds);
        }

        public void AddMaxManaBonus(int amount)
        {
            maxManaBonus = Mathf.Max(0, maxManaBonus + amount);
        }

        public void RemoveMaxManaBonus(int amount)
        {
            maxManaBonus = Mathf.Max(0, maxManaBonus - amount);
            CurrentMana = Mathf.Min(CurrentMana, EffectiveMaxMana);
            if (IsFull) regenTimer = 0f;
        }
    }

    internal sealed class PlayerHealthState
    {
        public PlayerHealthState(float maxHealth)
        {
            MaxHealth = Mathf.Max(1f, maxHealth);
            CurrentHealth = MaxHealth;
        }

        public float MaxHealth { get; }
        public float CurrentHealth { get; private set; }

        public bool ApplyDamage(int damage)
        {
            CurrentHealth = Mathf.Max(0f, CurrentHealth - Mathf.Max(0f, damage));
            return CurrentHealth <= 0f;
        }

        public float Restore(float amount)
        {
            float restored = Mathf.Clamp(amount, 0f, MaxHealth - CurrentHealth);
            CurrentHealth += restored;
            return restored;
        }
    }

    internal sealed class PlayerHandLayout
    {
        private const float HandViewportMargin = 0.04f;
        private const float CardOverlap = 0.09f;
        private const float FanAngle = 8f;
        private const float FanDrop = 0.045f;
        private const float CenterHeight = 0.28f;
        private const float LayerSpacing = 0.055f;
        private const float HoverRise = 0.16f;
        private const float HoverAdvance = 0.42f;
        private static readonly Quaternion FaceCameraRotation = Quaternion.Euler(-90f, 0f, 0f);
        private readonly Vector3 handCenter;
        private readonly float cardSpacing;
        private readonly Camera handCamera;
        private readonly float cameraDistance;
        private readonly Vector2 cardSize;

        public PlayerHandLayout(Vector3 handCenter, float cardSpacing)
        {
            this.handCenter = handCenter;
            this.cardSpacing = cardSpacing;
        }

        public PlayerHandLayout(Camera camera, float distance, Vector2 cardSize)
        {
            handCamera = camera;
            cameraDistance = distance;
            this.cardSize = cardSize;
        }

        public bool IsCameraAligned => handCamera != null;
        private Vector3 CameraHandBottom => handCamera.ViewportToWorldPoint(new Vector3(0.5f, 0f, cameraDistance));
        public Vector3 Center => IsCameraAligned
            ? CameraHandBottom + handCamera.transform.up * (cardSize.y * CenterHeight)
            : handCenter;
        public Vector3 TargetPoint => Center + new Vector3(0f, 0.65f, 0.2f);

        public void Apply(IList<IHandCard> cards, bool snap)
        {
            float middle = (cards.Count - 1) * 0.5f;
            for (int i = 0; i < cards.Count; i++)
            {
                IHandCard card = cards[i];
                if (card == null || card.IsDragging)
                {
                    continue;
                }

                float offset = i - middle;
                Vector3 slot = handCenter + new Vector3(offset * cardSpacing, 0f, -Mathf.Abs(offset) * 0.06f);
                Quaternion rotation = Quaternion.Euler(0f, offset * -4f, 0f);
                card.SetHandSlot(slot, rotation);

                if (snap)
                {
                    card.Transform.SetPositionAndRotation(slot, rotation);
                }
            }
        }

        public void ApplyCameraSlots(IList<IHandCard> cards, IslandCard hoveredCard)
        {
            float spacing = GetCameraSpacing(cards.Count);
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] is not IslandCard card || card == null || card.IsDragging) continue;

                float hover = card.UpdateHandHover(card == hoveredCard);
                GetCameraSlot(i, cards.Count, spacing, hover, out Vector3 position, out Quaternion rotation);
                card.SetHandSlot(position, rotation);
            }
        }

        public IslandCard PickCameraCard(IList<IHandCard> cards, Vector2 pointer, IslandCard hoveredCard)
        {
            if (!handCamera.pixelRect.Contains(pointer)) return null;

            Ray ray = handCamera.ScreenPointToRay(pointer);
            float spacing = GetCameraSpacing(cards.Count);
            IslandCard visibleCard = null;
            IslandCard slotCard = null;
            float visibleDistance = float.PositiveInfinity;
            float slotDistance = float.PositiveInfinity;
            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i] is not IslandCard card || card == null || !card.CanPickFromHand) continue;

                if (card.HandCollider.Raycast(ray, out RaycastHit hit, visibleDistance))
                {
                    visibleCard = card;
                    visibleDistance = hit.distance;
                }

                GetCameraSlot(i, cards.Count, spacing, 0f, out Vector3 position, out Quaternion rotation);
                Plane face = new Plane(handCamera.transform.forward, position);
                if (!face.Raycast(ray, out float distance) || distance >= slotDistance) continue;

                Vector3 localPoint = Quaternion.Inverse(rotation) * (ray.GetPoint(distance) - position);
                if (Mathf.Abs(localPoint.x) <= cardSize.x * 0.5f && Mathf.Abs(localPoint.z) <= cardSize.y * 0.5f)
                {
                    slotCard = card;
                    slotDistance = distance;
                }
            }

            // Keep the initial hit area while the card moves away from its resting slot.
            if (hoveredCard != null && (hoveredCard == visibleCard || hoveredCard == slotCard))
                return hoveredCard;

            return visibleCard != null ? visibleCard : slotCard;
        }

        private float GetCameraSpacing(int count)
        {
            Vector3 edge = handCamera.ViewportToWorldPoint(new Vector3(1f - HandViewportMargin, 0f, cameraDistance));
            float availableWidth = 2f * Vector3.Dot(edge - CameraHandBottom, handCamera.transform.right);
            float fittedSpacing = Mathf.Max(0f, availableWidth - cardSize.x) / Mathf.Max(1, count - 1);
            return Mathf.Min(cardSize.x * (1f - CardOverlap), fittedSpacing);
        }

        private void GetCameraSlot(int index, int count, float spacing, float hover,
            out Vector3 position, out Quaternion rotation)
        {
            Transform cameraTransform = handCamera.transform;
            float offset = index - (count - 1) * 0.5f;
            float fan = offset / Mathf.Max(1f, (count - 1) * 0.5f);
            Vector3 restPosition = Center + cameraTransform.right * (offset * spacing) -
                cameraTransform.up * (cardSize.y * FanDrop * fan * fan);
            Vector3 viewport = handCamera.WorldToViewportPoint(restPosition);
            viewport.y += HoverRise * hover;
            viewport.z = Mathf.Max(handCamera.nearClipPlane + 0.2f,
                viewport.z + LayerSpacing * offset - HoverAdvance * hover);
            position = handCamera.ViewportToWorldPoint(viewport);
            rotation = cameraTransform.rotation *
                Quaternion.AngleAxis(-FanAngle * fan * (1f - hover), Vector3.forward) * FaceCameraRotation;
        }
    }
}
