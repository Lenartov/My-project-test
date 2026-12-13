using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealtimeCardPrototype
{
    [RequireComponent(typeof(CardView))]
    public sealed class AttackCard : MonoBehaviour, IPowerBoostTarget
    {
        [SerializeField] private CardHitProfile hitProfile = default;
        [SerializeField] private float dragPlaneHeight = 0.18f;
        [SerializeField] private float followSharpness = 72f;
        [SerializeField] private float maxDragSpeed = 40f;
        [SerializeField] private float returnSharpness = 28f;
        [SerializeField] private int manaCost = 1;

        public event Action<IHandCard> Played;
        public Func<int, bool> TryPayMana { get; set; }

        private CardView cardView;
        private Rigidbody body;
        private Camera mainCamera;
        private Vector3 handPosition;
        private Quaternion handRotation;
        private Vector3 targetPosition;
        private Vector3 lastPosition;
        private Vector3 smoothedVelocity;
        private bool isDragging;
        private bool hasBeenPlayed;
        private bool isPlayable = true;
        private readonly HashSet<int> appliedPowerSources = new HashSet<int>();
        private int powerStacks;
        private const int MaxPowerStacks = 3;
        private const float PowerPerStack = 0.5f;
        public bool IsDragging => isDragging;
        public int ManaCost => manaCost;
        private float PowerMultiplier => 1f + powerStacks * PowerPerStack;
        public Transform Transform => transform;

        public event Action<IHandCard> LeftHand;

        private void Awake()
        {
            cardView = GetComponent<CardView>();
            body = cardView.Body;
            mainCamera = Camera.main;

            if (hitProfile.damage <= 0f)
            {
                hitProfile = CardHitProfile.BasicAttack();
            }
        }

        private void Update()
        {
            if (hasBeenPlayed || !isPlayable)
            {
                return;
            }

            if (isDragging)
            {
                targetPosition = ReadPointerWorldPosition();
            }
        }

        private void FixedUpdate()
        {
            if (hasBeenPlayed)
            {
                return;
            }

            Vector3 previousPosition = body.position;

            if (isDragging)
            {
                float motionDelta = Time.fixedDeltaTime;
                Vector3 nextPosition = Vector3.Lerp(previousPosition, targetPosition,
                    1f - Mathf.Exp(-followSharpness * motionDelta));
                Vector3 stepVelocity = (nextPosition - previousPosition) / motionDelta;

                if (stepVelocity.magnitude > maxDragSpeed)
                {
                    stepVelocity = stepVelocity.normalized * maxDragSpeed;
                    nextPosition = previousPosition + stepVelocity * motionDelta;
                }

                body.MovePosition(nextPosition);
                smoothedVelocity = Vector3.Lerp(smoothedVelocity, stepVelocity, 0.75f);
            }
            else
            {
                Vector3 nextPosition = Vector3.Lerp(body.position, handPosition, 1f - Mathf.Exp(-returnSharpness * Time.fixedDeltaTime));
                body.MovePosition(nextPosition);
                body.MoveRotation(Quaternion.Slerp(body.rotation, handRotation, Time.fixedDeltaTime * returnSharpness));
                smoothedVelocity = (nextPosition - previousPosition) / Time.fixedDeltaTime;
            }

            lastPosition = previousPosition;
        }

        private void OnMouseDown()
        {
            if (hasBeenPlayed || !isPlayable)
            {
                return;
            }

            BeginDrag();
        }

        private void OnMouseUp()
        {
            if (hasBeenPlayed)
            {
                return;
            }

            EndDrag();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (hasBeenPlayed || !isDragging)
            {
                return;
            }

            EnemyDummyCard enemy = collision.collider.GetComponentInParent<EnemyDummyCard>();
            if (enemy == null || smoothedVelocity.magnitude < hitProfile.minSpeedForHit)
            {
                return;
            }

            if (TryPayMana == null || !TryPayMana(manaCost))
            {
                Debug.Log($"Not enough mana to play {name}. Cost: {manaCost}");
                EndDrag();
                return;
            }

            ContactPoint contact = collision.GetContact(0);
            hasBeenPlayed = true;
            LeftHand?.Invoke(this);
            CardHitProfile boostedProfile = hitProfile;
            boostedProfile.damage *= PowerMultiplier;
            DamageResult hit = enemy.ReceiveHit(boostedProfile, lastPosition, smoothedVelocity, contact.point);
            if (hit.Damage > 0f)
            {
                cardView.ReleaseMotionEffects();
                CardCombatEffects.Strike(contact.point + Vector3.up * 0.13f, smoothedVelocity, cardView.Kind == CardKind.Heavy);
            }

            Played?.Invoke(this);
            Destroy(gameObject);
        }

        public void SetHandSlot(Vector3 position, Quaternion rotation)
        {
            handPosition = position;
            handRotation = rotation;
        }

        public void ConfigureProfile(CardHitProfile profile)
        {
            hitProfile = profile;
        }

        public void ConfigureManaCost(int cost)
        {
            manaCost = Mathf.Max(0, cost);
        }

        public void AddPowerStack(int sourceId)
        {
            if (powerStacks >= MaxPowerStacks || appliedPowerSources.Contains(sourceId))
            {
                return;
            }

            appliedPowerSources.Add(sourceId);
            powerStacks = Mathf.Min(MaxPowerStacks, powerStacks + 1);
            cardView.SetPowerOutline(powerStacks);
        }

        public void SetPlayable(bool playable)
        {
            if (isPlayable == playable)
            {
                return;
            }

            isPlayable = playable;
            cardView.SetAvailable(playable);

            if (!isPlayable && isDragging)
            {
                EndDrag();
            }
        }

        private void BeginDrag()
        {
            mainCamera = Camera.main;
            isDragging = true;
            targetPosition = ReadPointerWorldPosition();
            smoothedVelocity = Vector3.zero;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        private void EndDrag()
        {
            if (!isDragging) return;
            isDragging = false;
            body.linearVelocity = Vector3.zero;
            body.angularVelocity = Vector3.zero;
        }

        private Vector3 ReadPointerWorldPosition()
        {
            if (mainCamera == null)
            {
                return transform.position;
            }

            Ray ray = mainCamera.ScreenPointToRay(Input.mousePosition);
            Plane dragPlane = new Plane(Vector3.up, new Vector3(0f, dragPlaneHeight, 0f));
            if (dragPlane.Raycast(ray, out float distance))
            {
                Vector3 point = ray.GetPoint(distance);
                point.y = dragPlaneHeight;
                return point;
            }

            return transform.position;
        }
    }

}
