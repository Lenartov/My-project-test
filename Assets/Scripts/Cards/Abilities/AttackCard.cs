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
        private bool usesCameraHand;
        private bool returningToHand;
        private bool aligningToGround;
        private bool descendingFromHand;
        private bool castShadowsOnField;
        private float handHover;
        private Quaternion groundRotation;
        private RigidbodyConstraints fieldConstraints;
        private CollisionDetectionMode fieldCollisionMode;
        private bool fieldColliderIsTrigger;
        private readonly HashSet<int> appliedPowerSources = new HashSet<int>();
        private int powerStacks;
        private const int MaxPowerStacks = 3;
        private const float PowerPerStack = 0.5f;
        private const float GroundContactTolerance = 0.035f;
        private const float HandDescentSpeed = 1.25f;

        public bool IsDragging => isDragging;
        internal bool CanPickFromHand => !hasBeenPlayed && !isDragging && !returningToHand;
        internal BoxCollider HandCollider => cardView.Collider;
        public int ManaCost => manaCost;
        private float PowerMultiplier => 1f + powerStacks * PowerPerStack;
        public Transform Transform => transform;

        event Action<IHandCard> IHandCard.LeftHand
        {
            add { }
            remove { }
        }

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
            if (hasBeenPlayed || usesCameraHand && !isDragging)
            {
                return;
            }

            Vector3 previousPosition = body.position;

            if (isDragging)
            {
                bool reachedField = usesCameraHand && !aligningToGround &&
                    Mathf.Abs(previousPosition.y - dragPlaneHeight) <= GroundContactTolerance;
                if (reachedField) descendingFromHand = false;

                // Speed up the descent while keeping the hit speed on the normal gameplay scale.
                float motionDelta = descendingFromHand ? Time.fixedDeltaTime * HandDescentSpeed : Time.fixedDeltaTime;
                Vector3 nextPosition = Vector3.Lerp(previousPosition, targetPosition,
                    1f - Mathf.Exp(-followSharpness * motionDelta));
                Vector3 stepVelocity = (nextPosition - previousPosition) / motionDelta;

                if (stepVelocity.magnitude > maxDragSpeed)
                {
                    stepVelocity = stepVelocity.normalized * maxDragSpeed;
                    nextPosition = previousPosition + stepVelocity * motionDelta;
                }

                body.MovePosition(nextPosition);
                if (aligningToGround)
                {
                    Quaternion nextRotation = Quaternion.Slerp(body.rotation, groundRotation,
                        1f - Mathf.Exp(-22f * motionDelta));
                    if (Quaternion.Angle(nextRotation, groundRotation) < 1f)
                    {
                        nextRotation = groundRotation;
                        body.constraints = fieldConstraints & ~RigidbodyConstraints.FreezePositionY;
                        aligningToGround = false;
                    }
                    body.MoveRotation(nextRotation);
                }
                if (castShadowsOnField)
                {
                    cardView.SetShadowCasting(reachedField);
                }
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
            if (usesCameraHand || hasBeenPlayed || !isPlayable)
            {
                return;
            }

            BeginDrag();
        }

        private void OnMouseUp()
        {
            if (usesCameraHand || hasBeenPlayed)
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
            IslandMonster islandMonster = collision.collider.GetComponentInParent<IslandMonster>();
            if ((enemy == null && islandMonster == null) || smoothedVelocity.magnitude < hitProfile.minSpeedForHit)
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
            CardHitProfile boostedProfile = hitProfile;
            boostedProfile.damage *= PowerMultiplier;
            DamageResult hit = islandMonster != null
                ? islandMonster.ReceiveHit(boostedProfile, lastPosition, smoothedVelocity, contact.point)
                : enemy.ReceiveHit(boostedProfile, lastPosition, smoothedVelocity, contact.point);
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

            if (isDragging || hasBeenPlayed) return;

            if (returningToHand)
            {
                float blend = 1f - Mathf.Exp(-returnSharpness * Time.unscaledDeltaTime);
                Vector3 nextPosition = Vector3.Lerp(transform.position, position, blend);
                Quaternion nextRotation = Quaternion.Slerp(transform.rotation, rotation, blend);
                if ((nextPosition - position).sqrMagnitude > 0.0025f ||
                    Quaternion.Angle(nextRotation, rotation) > 1f)
                {
                    transform.SetPositionAndRotation(nextPosition, nextRotation);
                    return;
                }
                returningToHand = false;
            }

            transform.SetPositionAndRotation(position, rotation);
        }

        public void ConfigureProfile(CardHitProfile profile)
        {
            hitProfile = profile;
        }

        internal void ConfigureCameraHand(float height, bool castShadowsOnField)
        {
            dragPlaneHeight = height;
            usesCameraHand = true;
            this.castShadowsOnField = castShadowsOnField;
            fieldConstraints = body.constraints;
            fieldCollisionMode = body.collisionDetectionMode;
            fieldColliderIsTrigger = cardView.Collider.isTrigger;
            SetHandPhysics();
        }

        internal float UpdateHandHover(bool hovered)
        {
            float target = hovered ? 1f : 0f;
            handHover = Mathf.MoveTowards(handHover, target, 9f * Time.unscaledDeltaTime);
            return Mathf.SmoothStep(0f, 1f, handHover);
        }

        internal bool TryBeginCameraDrag()
        {
            if (!usesCameraHand || !CanPickFromHand || !isPlayable) return false;
            handHover = 0f;
            BeginDrag();
            return true;
        }

        internal void EndCameraDrag()
        {
            if (usesCameraHand && !hasBeenPlayed) EndDrag();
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
            if (usesCameraHand)
            {
                returningToHand = false;
                descendingFromHand = true;
                cardView.Collider.isTrigger = fieldColliderIsTrigger;
                body.isKinematic = false;
                body.collisionDetectionMode = fieldCollisionMode;
                body.constraints = fieldConstraints & ~(RigidbodyConstraints.FreezePositionY |
                    RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ);
                Vector3 forward = Vector3.ProjectOnPlane(transform.forward, Vector3.up);
                groundRotation = forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward) : Quaternion.identity;
                aligningToGround = true;
            }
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
            if (usesCameraHand)
            {
                aligningToGround = false;
                descendingFromHand = false;
                returningToHand = true;
                SetHandPhysics();
            }
        }

        private void SetHandPhysics()
        {
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;
            body.isKinematic = true;
            body.constraints = fieldConstraints;
            cardView.Collider.isTrigger = true;
            cardView.SetShadowCasting(false);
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
