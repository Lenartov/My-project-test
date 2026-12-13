using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace RealtimeCardPrototype
{
    public sealed class PlayerHandController : MonoBehaviour, IPlayerDamageReceiver
    {
        [SerializeField] private int normalCardCount = 1;
        [SerializeField] private int heavyCardCount = 1;
        [SerializeField] private int splashCardCount = 1;
        [SerializeField] private int shockCardCount = 1;
        [SerializeField] private int poisonCardCount = 1;
        [SerializeField] private int pierceCardCount = 1;
        [SerializeField] private int gravitonCardCount = 1;
        [SerializeField] private int shieldBlockerCardCount = 1;
        [SerializeField] private int powerCardCount = 2;
        [SerializeField] private int manaGeneratorCardCount = 1;
        [SerializeField] private int manaCapacityCardCount = 1;
        [SerializeField] private int turretCardCount = 1;
        [SerializeField] private int startingHandCount = 5;
        [SerializeField] private int maxHandSize = 5;
        [SerializeField] private float drawInterval = 1f;
        [SerializeField] private int maxMana = 3;
        [SerializeField] private int startingMana = 3;
        [SerializeField] private float maxPlayerHealth = 17f;
        [SerializeField] private float manaRegenInterval = 1.18f;
        [SerializeField] private float damageMeterWindowSeconds = 5f;
        [SerializeField] private float cardSpacing = 1.18f;
        [SerializeField] private Vector3 handCenter = new Vector3(0f, 0.18f, -4.15f);
        [SerializeField] private Vector2 cardSize = new Vector2(1f, 1.45f);
        [SerializeField] private Color attackCardColor = Color.white;
        [SerializeField] private Color heavyAttackCardColor = new Color(0.72f, 0.24f, 0.82f);
        [SerializeField] private Color splashCardColor = new Color(0.92f, 0.06f, 0.04f);
        [SerializeField] private Color shockCardColor = new Color(0.1f, 0.46f, 1f);
        [SerializeField] private Color poisonCardColor = new Color(0.16f, 0.68f, 0.26f);
        [SerializeField] private Color pierceCardColor = new Color(0.12f, 0.82f, 0.86f);
        [SerializeField] private Color gravitonCardColor = Color.black;
        [SerializeField] private Color shieldBlockerCardColor = new Color(0.78f, 0.82f, 0.84f);
        [SerializeField] private Color powerCardColor = new Color(0.92f, 0.68f, 0.12f);
        [SerializeField] private Color manaGeneratorCardColor = new Color(0.18f, 0.76f, 0.95f);
        [SerializeField] private Color manaCapacityCardColor = new Color(0.38f, 0.52f, 1f);

        private readonly List<IHandCard> cards = new List<IHandCard>();
        private readonly Dictionary<IHandCard, CardDefinition> cardDefinitions = new Dictionary<IHandCard, CardDefinition>();
        private readonly Queue<CardDefinition> returningCards = new Queue<CardDefinition>();
        private CardDeckRuntime deck;
        private float drawTimer;
        private PlayerManaState manaState;
        private PlayerHealthState healthState;
        private PlayerHandLayout handLayout;
        private PlayerHudView hudView;
        private PlayerCardFactory cardFactory;
        private float cardDragPlaneHeight = 0.18f;
        private bool castCardShadowsOnField;
        private IslandCard hoveredCard;
        private IslandCard draggedCameraCard;

        public Vector3 TargetPoint => handLayout.TargetPoint;
        internal bool PlayBattleMusic { get; set; } = true;

        public void ConfigureDeckCounts(
            int normal,
            int heavy,
            int splash,
            int shock,
            int poison,
            int pierce,
            int graviton,
            int shieldBlocker,
            int power,
            int manaGenerator,
            int manaCapacity,
            int startingHand,
            int maxHand,
            int turret = 0)
        {
            normalCardCount = Mathf.Max(0, normal);
            heavyCardCount = Mathf.Max(0, heavy);
            splashCardCount = Mathf.Max(0, splash);
            shockCardCount = Mathf.Max(0, shock);
            poisonCardCount = Mathf.Max(0, poison);
            pierceCardCount = Mathf.Max(0, pierce);
            gravitonCardCount = Mathf.Max(0, graviton);
            shieldBlockerCardCount = Mathf.Max(0, shieldBlocker);
            powerCardCount = Mathf.Max(0, power);
            manaGeneratorCardCount = Mathf.Max(0, manaGenerator);
            manaCapacityCardCount = Mathf.Max(0, manaCapacity);
            turretCardCount = Mathf.Max(0, turret);
            maxHandSize = Mathf.Max(1, maxHand);
            startingHandCount = Mathf.Clamp(startingHand, 0, maxHandSize);
        }

        private IslandBattle battle;
        internal bool Defeated => healthState.CurrentHealth <= 0f;

        internal void ConfigureRun(IslandRun run, IslandBattle encounter)
        {
            battle = encounter;
            healthState = run.Health;
            deck = new CardDeckRuntime(run.Deck);
            manaRegenInterval = IslandBalance.ManaSeconds;
            ConfigureMana(IslandBalance.ManaLimit, IslandBalance.InitialMana);
            startingHandCount = IslandBalance.InitialHand;
            maxHandSize = IslandBalance.HandLimit;
            drawInterval = IslandBalance.DrawSeconds;
        }

        public void ConfigureMana(int maximum, int starting)
        {
            maxMana = Mathf.Max(0, maximum);
            startingMana = Mathf.Clamp(starting, 0, maxMana);
            manaState = new PlayerManaState(maxMana, startingMana, manaRegenInterval);
        }

        internal void ConfigureCameraHand(
            Camera camera,
            float distance,
            Vector2 size,
            float dragPlaneHeight,
            bool castShadowsOnField)
        {
            cardDragPlaneHeight = dragPlaneHeight;
            castCardShadowsOnField = castShadowsOnField;
            handLayout = new PlayerHandLayout(camera, distance, size);
            cardFactory = new PlayerCardFactory(
                handLayout.Center,
                size,
                TrySpendMana,
                AddManaRegenIntervalReduction,
                RemoveManaRegenIntervalReduction,
                AddMaxManaBonus,
                RemoveMaxManaBonus);
        }

        private void Awake()
        {
            manaState = new PlayerManaState(maxMana, startingMana, manaRegenInterval);
            healthState = new PlayerHealthState(maxPlayerHealth);
            handLayout = new PlayerHandLayout(handCenter, cardSpacing);
            cardFactory = new PlayerCardFactory(
                handCenter,
                cardSize,
                TrySpendMana,
                AddManaRegenIntervalReduction,
                RemoveManaRegenIntervalReduction,
                AddMaxManaBonus,
                RemoveMaxManaBonus);
        }

        private void Start()
        {
            CombatTargetRegistry.SetPlayer(this);
            deck ??= new CardDeckRuntime(CreateStartingDeck());
            CardCombatAudio.Initialize(gameObject, PlayBattleMusic);
            hudView = new PlayerHudView(transform);
            hudView.Create();
            SpawnInitialHand();
        }

        private void Update()
        {
            manaState.Tick(Time.deltaTime);
            AddDrawProgress(Time.deltaTime);
            hudView.Tick(Time.deltaTime);
            RefreshCardAvailability();
            ReflowHand();
            RefreshHud();
        }

        private void LateUpdate()
        {
            if (!handLayout.IsCameraAligned || Time.timeScale == 0f) return;
            UpdateCameraHandPointer();
            handLayout.ApplyCameraSlots(cards, hoveredCard);
            Physics.SyncTransforms();
        }

        internal bool IsPointerOverCameraHand(Vector2 pointer)
        {
            return handLayout.IsCameraAligned && handLayout.PickCameraCard(cards, pointer, hoveredCard) != null;
        }

        internal void CancelDrag()
        {
            if (draggedCameraCard != null) draggedCameraCard.EndCameraDrag(false);
            draggedCameraCard = null;
            hoveredCard = null;
        }

        private void UpdateCameraHandPointer()
        {
            bool leftHeld = Input.GetMouseButton(0);
            if (draggedCameraCard != null)
            {
                if (leftHeld && Application.isFocused && draggedCameraCard.IsDragging) return;
                draggedCameraCard.EndCameraDrag(Application.isFocused && Input.GetMouseButtonUp(0));
                draggedCameraCard = null;
            }

            bool pressed = Input.GetMouseButtonDown(0);
            bool overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
            hoveredCard = Application.isFocused && !overUi && (!leftHeld || pressed)
                ? handLayout.PickCameraCard(cards, Input.mousePosition, hoveredCard)
                : null;

            if (pressed && hoveredCard != null && hoveredCard.TryBeginCameraDrag())
            {
                draggedCameraCard = hoveredCard;
                hoveredCard = null;
            }
        }

        private void OnDestroy()
        {
            CombatTargetRegistry.ClearPlayer(this);
            ClearHand();
        }

        public void ClearHand()
        {
            foreach (IHandCard card in cardDefinitions.Keys)
            {
                if (card is not Component component || component == null) continue;
                card.LeftHand -= HandleCardLeftHand;
                card.Played -= HandleCardPlayed;
                Destroy(component.gameObject);
            }

            cards.Clear();
            cardDefinitions.Clear();
            returningCards.Clear();
            hoveredCard = null;
            draggedCameraCard = null;
        }

        public void SpawnInitialHand()
        {
            for (int i = 0; i < startingHandCount; i++)
            {
                TryDrawCard(true);
            }

            ReflowHand(true);
        }

        public void AddCardToDeck(CardDefinition definition)
        {
            if (deck == null)
            {
                throw new System.InvalidOperationException("The deck must be initialized before adding a card.");
            }

            deck.AddCard(definition);
            RefreshHud();
        }

        private void HandleCardPlayed(IHandCard card)
        {
            card.LeftHand -= HandleCardLeftHand;
            card.Played -= HandleCardPlayed;
            bool wasInHand = cards.Remove(card);

            if (cardDefinitions.TryGetValue(card, out CardDefinition definition))
            {
                if (wasInHand)
                {
                    CardCombatAudio.PlayPlaceholder(definition.Kind);
                }

                if (definition.Kind == CardKind.Turret)
                {
                    returningCards.Enqueue(definition);
                }
                else
                {
                    deck.Discard(definition);
                }

                cardDefinitions.Remove(card);
            }

            ReflowHand(true);
        }

        private void HandleCardLeftHand(IHandCard card)
        {
            if (cards.Remove(card))
            {
                CardCombatAudio.PlayPlaceholder(cardDefinitions[card].Kind);
            }

            ReflowHand(true);
        }

        private void AddDrawProgress(float seconds)
        {
            while (returningCards.Count > 0 && cards.Count < maxHandSize)
            {
                AddCardToHand(returningCards.Dequeue(), true);
            }

            if (cards.Count >= maxHandSize)
            {
                drawTimer = 0f;
                return;
            }
            drawTimer += seconds;

            if (drawTimer < drawInterval)
            {
                return;
            }

            if (TryDrawCard(false))
            {
                drawTimer = 0f;
            }
        }

        private void AddManaRegenIntervalReduction(float seconds)
        {
            manaState.AddRegenIntervalReduction(seconds);
        }

        private void RemoveManaRegenIntervalReduction(float seconds)
        {
            manaState.RemoveRegenIntervalReduction(seconds);
        }

        private void AddMaxManaBonus(int amount)
        {
            manaState.AddMaxManaBonus(amount);
            RefreshCardAvailability();
            RefreshHud();
        }

        private void RemoveMaxManaBonus(int amount)
        {
            manaState.RemoveMaxManaBonus(amount);
            RefreshCardAvailability();
            RefreshHud();
        }

        private List<CardDefinition> CreateStartingDeck()
        {
            PrototypeDeckCounts counts = new PrototypeDeckCounts(
                normalCardCount,
                heavyCardCount,
                splashCardCount,
                shockCardCount,
                poisonCardCount,
                pierceCardCount,
                gravitonCardCount,
                shieldBlockerCardCount,
                powerCardCount,
                manaGeneratorCardCount,
                manaCapacityCardCount,
                turretCardCount);
            PrototypeCardPalette palette = new PrototypeCardPalette(
                attackCardColor,
                heavyAttackCardColor,
                splashCardColor,
                shockCardColor,
                poisonCardColor,
                pierceCardColor,
                gravitonCardColor,
                shieldBlockerCardColor,
                powerCardColor,
                manaGeneratorCardColor,
                manaCapacityCardColor);
            return PrototypeDeckBuilder.Create(counts, palette);
        }

        private bool TryDrawCard(bool snap)
        {
            if (cards.Count >= maxHandSize)
            {
                return false;
            }

            if (!deck.TryDraw(out CardDefinition definition))
            {
                return false;
            }

            AddCardToHand(definition, snap);
            return true;
        }

        private void AddCardToHand(CardDefinition definition, bool snap)
        {
            IHandCard card = CreateHandCard(definition);
            cards.Add(card);
            cardDefinitions.Add(card, definition);
            ReflowHand(snap);
        }

        private IHandCard CreateHandCard(CardDefinition definition)
        {
            IHandCard card = handLayout.IsCameraAligned
                ? cardFactory.CreateIslandCard(definition, battle, cardDragPlaneHeight, castCardShadowsOnField)
                : cardFactory.Create(definition);
            if (card is FieldStructureCard fieldCard)
            {
                fieldCard.RefundMana = RefundMana;
            }

            card.LeftHand += HandleCardLeftHand;
            card.Played += HandleCardPlayed;
            return card;
        }

        private bool TrySpendMana(int amount)
        {
            bool spent = manaState.TrySpend(amount);
            if (spent)
            {
                RefreshCardAvailability();
            }

            return spent;
        }

        private void RefundMana(int amount)
        {
            manaState.Restore(amount);
            RefreshCardAvailability();
            RefreshHud();
        }

        public void ReceiveEnemyAttack(int damage)
        {
            if (damage <= 0 || battle != null && (battle.Finished || Defeated))
            {
                return;
            }

            bool defeated = healthState.ApplyDamage(damage);
            hudView.ShowDamageFlash(defeated);

            if (defeated && battle == null)
            {
                ReceiveHeal(healthState.MaxHealth);
                Debug.Log("Player defeated. Prototype health reset.");
            }

            RefreshHud();
        }

        public float ReceiveHeal(float amount)
        {
            float restored = healthState.Restore(amount);
            if (restored > 0f)
            {
                hudView.ShowHealing(healthState);
            }

            return restored;
        }

        private void RefreshCardAvailability()
        {
            for (int i = 0; i < cards.Count; i++)
            {
                IHandCard card = cards[i];
                if (card == null)
                {
                    continue;
                }

                card.SetPlayable(manaState.CurrentMana >= card.ManaCost);
            }
        }

        private void ReflowHand(bool snap = false)
        {
            if (!handLayout.IsCameraAligned) handLayout.Apply(cards, snap);
        }

        private void RefreshHud()
        {
            float nextDraw = Mathf.Max(0f, drawInterval - drawTimer);
            hudView.RefreshDeck(deck, manaState, cards.Count, maxHandSize, nextDraw);
            hudView.RefreshHealth(healthState);
            hudView.RefreshDamageWindow(damageMeterWindowSeconds);
        }
    }

}
