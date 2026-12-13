using System.Collections;
using System.Collections.Generic;
using SurfaceFragments;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

namespace RealtimeCardPrototype
{
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class IslandExplorationBootstrap : MonoBehaviour
    {
        private const string BattleHint = "SWIPE TO STRIKE    /    BLOCK ATK    /    HOLD RMB TO SPEED UP    /    SPACE TO PAUSE";

        private enum EncounterPhase
        {
            Initializing, Exploring, Revealing, Approaching, Fighting, Victory, Reward, Returning, Defeat, RunComplete, Restart
        }

        [Header("Encounter")]
        [SerializeField] private bool showRewardPreview = true;
        [SerializeField] private IslandEnemySettings wanderer;
        [SerializeField] private IslandEnemySettings bell;
        [SerializeField] private IslandEnemySettings threader;

        [Header("Battle Camera")]
        [SerializeField, Min(1f)] private float battleDistance = 15f;
        [SerializeField, Min(1f)] private float minimumBattleDistance = 11f;
        [SerializeField, Min(1f)] private float maximumBattleDistance = 19f;
        [SerializeField, Min(0.5f)] private float handCameraDistance = 3.6f;
        [SerializeField, Min(0f)] private float cameraPanLimit = 2.5f;
        [SerializeField, Range(0f, 30f)] private float cameraRotationLimit = 8f;
        [SerializeField, Min(0.1f)] private float cameraTransitionSeconds = 0.8f;
        [SerializeField, Min(0.1f)] private float cameraReturnSeconds = 1f;

        [Header("Battle Presentation")]
        [SerializeField] private bool playBattleMusic;
        [SerializeField] private bool castCardShadowsOnField = true;

        private FragmentOrganicGenerator generator;
        private FragmentIslandMap map;
        private FragmentGroundInteraction groundInteraction;
        private IsometricCameraController strategicCameraController;
        private OverworldCameraController battleCameraController;
        private Camera viewCamera;
        private Text prompt;
        private Text goal;
        private string mapPrompt;
        private CampaignRewardChoiceView modal;
        private IslandRun run;
        private IslandBattle battle;
        private string selectedId;
        private bool paused;
        private PlayerHandController playerHand;
        private PlayerActivityTimeController activityTimeController;
        private EncounterPhase phase;
        private Vector3 strategicCameraPosition;
        private Quaternion strategicCameraRotation;
        private Vector3 battleCenter;
        private double finishTimer;

        private void Start()
        {
            generator = GetComponent<FragmentOrganicGenerator>();
            groundInteraction = GetComponent<FragmentGroundInteraction>();
            strategicCameraController = groundInteraction.CameraControls;
            viewCamera = strategicCameraController.GetComponent<Camera>();
            CreatePrompt();
            modal = new CampaignRewardChoiceView(transform);
            groundInteraction.enabled = false;
            StartCoroutine(WaitForMap());
        }

        private IEnumerator WaitForMap()
        {
            while (generator != null && generator.GeneratedMap == null) yield return null;
            if (generator == null || generator.GeneratedMap == null || viewCamera == null)
            {
                Debug.LogError("Island exploration requires an active organic ground generator and its view camera.", this);
                yield break;
            }

            map = generator.GeneratedMap;
            if (map.Nodes.Count < 2)
            {
                prompt.text = "NO REACHABLE ENCOUNTERS";
                Debug.LogError("Island exploration needs at least two connected regions.", this);
                yield break;
            }
            string startId = FindCameraSideStart();
            if (map.GetConnectedIslandIds(startId).Count == 0)
            {
                prompt.text = "NO REACHABLE ENCOUNTERS";
                Debug.LogError($"The starting tile {startId} is isolated.", this);
                yield break;
            }
            run = new IslandRun(generator, startId, viewCamera.transform.forward);
            generator.OpenRegion(startId, true);
            map.IslandOpened += HandleIslandOpened;
            groundInteraction.Opening += HandleOpening;
            Explore();
        }

        private string FindCameraSideStart()
        {
            Vector3 center = Vector3.zero;
            for (int i = 0; i < map.Nodes.Count; i++) center += map.Nodes[i].island.transform.position;
            center /= Mathf.Max(1, map.Nodes.Count);
            Vector3 cameraForward = viewCamera.transform.forward;
            cameraForward.y = 0f;
            cameraForward.Normalize();

            string selected = map.Nodes[0].id;
            float minimumProjection = float.PositiveInfinity;
            for (int i = 0; i < map.Nodes.Count; i++)
            {
                Vector3 offset = map.Nodes[i].island.transform.position - center;
                float projection = Vector3.Dot(offset, cameraForward);
                if (projection < minimumProjection)
                {
                    minimumProjection = projection;
                    selected = map.Nodes[i].id;
                }
            }

            return selected;
        }

        private void Explore()
        {
            phase = EncounterPhase.Exploring;
            groundInteraction.enabled = true;
            strategicCameraController.enabled = true;
            selectedId = null;
            strategicCameraPosition = viewCamera.transform.position;
            strategicCameraRotation = viewCamera.transform.rotation;
            goal.enabled = true;
            mapPrompt = $"DEFEAT THE FAR BELL    /    {run.Health.CurrentHealth:0} HP    /    {run.Deck.Count} CARDS";
            prompt.text = mapPrompt;
        }

        private void LateUpdate()
        {
            if (phase != EncounterPhase.Exploring) return;
            Vector3 target = viewCamera.WorldToViewportPoint(run.Plan[run.Boss].Center);
            Vector2 bearing = new Vector2(target.x - 0.5f, target.y - 0.5f);
            if (target.z < 0f) bearing = -bearing;
            float extent = Mathf.Max(Mathf.Abs(bearing.x) / 0.43f, Mathf.Abs(bearing.y) / 0.36f);
            if (extent > 1f) bearing /= extent;
            Vector2 anchor = new Vector2(0.5f, 0.5f) + bearing;
            goal.rectTransform.anchorMin = goal.rectTransform.anchorMax = anchor;
            goal.text = extent > 1f ? "FAR BELL" : "FINAL BATTLE";

            string id = groundInteraction.HoveredId;
            bool moving = strategicCameraPosition != viewCamera.transform.position ||
                strategicCameraRotation != viewCamera.transform.rotation;
            strategicCameraPosition = viewCamera.transform.position;
            strategicCameraRotation = viewCamera.transform.rotation;
            if (moving || id == null || !map.CanOpenIsland(id) ||
                map.GetVisibility(id) != FragmentMapVisibility.Preview || !run.Plan.TryGetValue(id, out IslandEncounter encounter))
            {
                prompt.text = mapPrompt;
                return;
            }
            if (id == run.Boss) prompt.text = "FINAL BATTLE    /    EMPOWERED BELL + TWO THREADERS";
            else prompt.text = encounter.Summary + (showRewardPreview ? "    /    " + encounter.Rewards[0].Title : "");
        }

        private void HandleOpening(string id)
        {
            if (phase != EncounterPhase.Exploring || run.Cleared.Contains(id)) return;
            selectedId = id;
            phase = EncounterPhase.Revealing;
            groundInteraction.enabled = false;
            strategicCameraController.enabled = false;
            strategicCameraPosition = viewCamera.transform.position;
            strategicCameraRotation = viewCamera.transform.rotation;
            goal.enabled = false;
            prompt.text = "REVEALING";
        }

        private void HandleIslandOpened(string id)
        {
            if (phase == EncounterPhase.Revealing && id == selectedId) StartCoroutine(BeginBattle());
        }

        private IEnumerator BeginBattle()
        {
            phase = EncounterPhase.Approaching;
            IslandEncounter encounter = run.Plan[selectedId];
            prompt.text = selectedId == run.Boss ? "FINAL BATTLE" : encounter.Summary;
            battleCenter = encounter.Center;
            if (battleCameraController == null)
                battleCameraController = viewCamera.gameObject.AddComponent<OverworldCameraController>();
            battleCameraController.enabled = false;
            Vector3 battleCameraPosition = battleCameraController.ConfigureBattle(battleCenter, cameraPanLimit, minimumBattleDistance,
                maximumBattleDistance, battleDistance, cameraRotationLimit, IsPointerOverCard);
            yield return MoveCameraTo(battleCameraPosition, strategicCameraRotation, cameraTransitionSeconds);

            playerHand = PrototypeSceneFactory.CreatePlayerHand("Island Battle Player Hand");
            battle = new IslandBattle(encounter, viewCamera, playerHand, handCameraDistance);
            playerHand.transform.SetParent(battle.Root, false);
            playerHand.ConfigureRun(run, battle);
            playerHand.PlayBattleMusic = playBattleMusic;
            playerHand.ConfigureCameraHand(viewCamera, handCameraDistance, new Vector2(0.88f, 1.26f),
                battleCenter.y + 0.18f, castCardShadowsOnField);
            battle.Spawn(wanderer, bell, threader);
            activityTimeController = PrototypeSceneFactory.EnsureActivityTimeController();
            phase = EncounterPhase.Fighting;
            battleCameraController.enabled = true;
            prompt.rectTransform.anchoredPosition = new Vector2(0f, -84f);
            prompt.text = BattleHint;
        }

        private void Update()
        {
            if (phase == EncounterPhase.Victory)
            {
                foreach (IslandMonster enemy in battle.Enemies)
                    if (enemy.gameObject.activeSelf) enemy.Fade(Time.unscaledDeltaTime);
                if (Time.unscaledTimeAsDouble >= finishTimer) ShowResult();
                return;
            }
            if (phase != EncounterPhase.Fighting) return;
            if (Input.GetKeyDown(KeyCode.Space))
            {
                paused = !paused;
                if (paused) playerHand.CancelDrag();
                PlayerActivityTimeController.ReportPause(this, paused);
                battleCameraController.enabled = !paused;
                prompt.text = paused ? "PAUSED    /    SPACE TO RESUME" : BattleHint;
            }
            if (paused || Time.timeScale == 0f) return;

            battle.Tick(Time.deltaTime);
            if (!run.Lost)
            {
                foreach (IslandMonster enemy in battle.Enemies)
                    if (!enemy.IsDead) return;
            }
            battle.Stop();
            battleCameraController.enabled = false;
            PlayerActivityTimeController.ReportPause(this, true);
            prompt.text = string.Empty;
            prompt.rectTransform.anchoredPosition = new Vector2(0f, -28f);
            if (run.Lost)
            {
                phase = EncounterPhase.Defeat;
                ShowResult();
                return;
            }
            run.Cleared.Add(selectedId);
            phase = EncounterPhase.Victory;
            finishTimer = Time.unscaledTimeAsDouble + 0.5;
        }

        private void ShowResult()
        {
            if (run.Lost || run.Won)
            {
                phase = run.Lost ? EncounterPhase.Defeat : EncounterPhase.RunComplete;
                string title = run.Lost ? "DEFEAT" : "THE BELL FALLS";
                ReleaseBattle();
                modal.ShowRun($"{title}\n{run.Cleared.Count - 1} AREAS CLEARED", new List<CardDefinition>(),
                    null, "NEW RUN", Restart);
                return;
            }
            phase = EncounterPhase.Reward;
            modal.ShowRun($"AREA CLEARED    /    {run.Health.CurrentHealth:0} HP\nCHOOSE ONE CARD",
                run.Plan[selectedId].Rewards, card => Choose(card), "SKIP", () => Choose(null));
        }

        private void Choose(CardDefinition? reward)
        {
            if (phase != EncounterPhase.Reward) return;
            phase = EncounterPhase.Returning;
            if (reward.HasValue) run.Deck.Add(reward.Value);
            modal.Hide();
            ReleaseBattle();
            StartCoroutine(ReturnToMap());
        }

        private IEnumerator ReturnToMap()
        {
            yield return MoveCameraTo(strategicCameraPosition, strategicCameraRotation, cameraReturnSeconds);
            Explore();
        }

        private void Restart()
        {
            if (phase != EncounterPhase.Defeat && phase != EncounterPhase.RunComplete) return;
            phase = EncounterPhase.Restart;
            SceneManager.LoadScene(gameObject.scene.buildIndex);
        }

        private bool IsPointerOverCard(Vector2 screenPosition)
        {
            return playerHand != null && playerHand.IsPointerOverCameraHand(screenPosition);
        }

        private IEnumerator MoveCameraTo(Vector3 targetPosition, Quaternion targetRotation, float duration)
        {
            Vector3 startPosition = viewCamera.transform.position;
            Quaternion startRotation = viewCamera.transform.rotation;
            float elapsed = 0f;
            while (elapsed < duration)
            {
                float t = Mathf.SmoothStep(0f, 1f, elapsed / duration);
                viewCamera.transform.SetPositionAndRotation(Vector3.Lerp(startPosition, targetPosition, t),
                    Quaternion.Slerp(startRotation, targetRotation, t));
                yield return null;
                elapsed += Time.unscaledDeltaTime;
            }

            viewCamera.transform.SetPositionAndRotation(targetPosition, targetRotation);
        }

        private void CreatePrompt()
        {
            CampaignUiFactory.EnsureEventSystem();
            GameObject canvasObject = new GameObject("Island Exploration UI");
            Canvas canvas = canvasObject.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 50;
            CanvasScaler scaler = canvasObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasObject.AddComponent<GraphicRaycaster>();

            goal = CampaignUiFactory.CreateText("Boss Direction", canvasObject.transform, 22,
                TextAnchor.MiddleCenter, new Color(1f, 0.82f, 0.4f));
            goal.fontStyle = FontStyle.Bold;
            goal.rectTransform.sizeDelta = new Vector2(210f, 44f);
            goal.gameObject.AddComponent<Outline>().effectColor = Color.black;
            goal.enabled = false;

            prompt = CampaignUiFactory.CreateText("Exploration Prompt", canvasObject.transform, 24,
                TextAnchor.UpperCenter, Color.white);
            prompt.fontStyle = FontStyle.Bold;
            prompt.gameObject.AddComponent<Outline>().effectColor = Color.black;
            RectTransform rect = prompt.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -28f);
            rect.sizeDelta = new Vector2(1500f, 64f);
        }

        private void OnDestroy()
        {
            if (map != null) map.IslandOpened -= HandleIslandOpened;
            if (groundInteraction != null) groundInteraction.Opening -= HandleOpening;
            if (prompt != null) Destroy(prompt.canvas.gameObject);
            if (battleCameraController != null)
            {
                battleCameraController.enabled = false;
                Destroy(battleCameraController);
            }
            ReleaseBattle();
        }

        private void ReleaseBattle()
        {
            if (battle == null) return;
            PlayerActivityTimeController.ReportPause(this, false);
            if (battle.Root != null) battle.Dispose();
            battle = null;
            playerHand = null;
            if (activityTimeController == null) return;
            activityTimeController.enabled = false;
            Destroy(activityTimeController.gameObject);
            activityTimeController = null;
        }
    }
}
