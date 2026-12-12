using System.Collections;
using System.Collections.Generic;
using SurfaceFragments;
using UnityEngine;
using UnityEngine.UI;

namespace RealtimeCardPrototype
{
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class IslandExplorationBootstrap : MonoBehaviour
    {
        private enum EncounterPhase { Exploring, Approaching, Fighting, Victory, Returning }

        [Header("Encounter")]
        [SerializeField, Min(1)] private int minimumMonsters = 2;
        [SerializeField, Min(1)] private int maximumMonsters = 4;
        [SerializeField, Min(1)] private int monsterHealth = 8;
        [SerializeField, Min(1)] private int monsterHealthMultiplier = 5;
        [SerializeField] private Color monsterColor = new Color(0.38f, 1f, 0.3f);
        [SerializeField] private Color monsterHurtColor = new Color(1f, 0.12f, 0.08f);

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
        private readonly List<IslandMonster> activeMonsters = new List<IslandMonster>();
        private readonly Queue<string> pendingEncounters = new Queue<string>();
        private readonly System.Random random = new System.Random();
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
            strategicCameraController = FindFirstObjectByType<IsometricCameraController>();
            viewCamera = strategicCameraController != null ? strategicCameraController.GetComponent<Camera>() : Camera.main;
            CreatePrompt();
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
            string startId = FindCameraSideStart();
            generator.OpenRegion(startId, true);
            map.IslandOpened += HandleIslandOpened;
            prompt.text = IsMapComplete() ? "MAP CLEARED" : "CLICK A GLOWING NEIGHBORING TILE TO EXPLORE";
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

        private void HandleIslandOpened(string id)
        {
            if (phase == EncounterPhase.Exploring)
            {
                StartCoroutine(BeginBattle(id));
                return;
            }

            pendingEncounters.Enqueue(id);
        }

        private IEnumerator BeginBattle(string id)
        {
            phase = EncounterPhase.Approaching;
            if (groundInteraction != null) groundInteraction.enabled = false;
            if (strategicCameraController != null) strategicCameraController.enabled = false;
            strategicCameraPosition = viewCamera.transform.position;
            strategicCameraRotation = viewCamera.transform.rotation;
            prompt.text = "ENTERING BATTLE";

            int regionIndex = FindNodeIndex(id);
            battleCenter = map.Nodes[regionIndex].island.transform.position;
            battleCenter.y = generator.transform.TransformPoint(new Vector3(
                generator.GeneratedLayout.regions[regionIndex].site.x,
                generator.GeneratedLayout.regions[regionIndex].elevation,
                generator.GeneratedLayout.regions[regionIndex].site.y)).y;
            if (battleCameraController == null)
                battleCameraController = viewCamera.gameObject.AddComponent<OverworldCameraController>();
            battleCameraController.enabled = false;
            Vector3 battleCameraPosition = battleCameraController.ConfigureBattle(battleCenter, cameraPanLimit, minimumBattleDistance,
                maximumBattleDistance, battleDistance, cameraRotationLimit, IsPointerOverCard);
            yield return MoveCameraTo(battleCameraPosition, strategicCameraRotation, cameraTransitionSeconds);

            SetupHand();
            SpawnMonsters();
            activityTimeController = PrototypeSceneFactory.EnsureActivityTimeController();
            phase = EncounterPhase.Fighting;
            battleCameraController.enabled = true;
            prompt.text = string.Empty;
        }

        private void SetupHand()
        {
            playerHand = PrototypeSceneFactory.CreatePlayerHand("Island Battle Player Hand");
            int normal = OverworldDeckState.GetActiveCardCount("strike");
            int heavy = OverworldDeckState.GetActiveCardCount("heavy");
            if (normal + heavy == 0) { normal = 5; heavy = 3; }
            playerHand.ConfigureMana(5, 5);
            playerHand.ConfigureHealth(20);
            playerHand.PlayBattleMusic = playBattleMusic;
            playerHand.ConfigureDeckCounts(normal, heavy, 0, 0, 0, 0, 0, 0, 0, 0, 0, 5, 5);
            playerHand.ConfigureCameraHand(
                viewCamera,
                handCameraDistance,
                new Vector2(0.88f, 1.26f),
                battleCenter.y + 0.18f,
                castCardShadowsOnField);
        }

        private void SpawnMonsters()
        {
            int count = random.Next(minimumMonsters, maximumMonsters + 1);
            Vector3 right = Vector3.ProjectOnPlane(viewCamera.transform.right, Vector3.up).normalized;
            Vector3 forward = Vector3.Cross(right, Vector3.up);
            const float diameter = 1.1f;
            const float spacing = 1.55f;
            for (int index = 0; index < count; index++)
            {
                float lateral = (index - (count - 1) * 0.5f) * spacing;
                float depth = count == 1 ? 0f : (float)random.NextDouble() * 1.4f - 0.7f;
                GameObject monsterObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                monsterObject.name = $"Island Monster {index + 1}";
                monsterObject.transform.position = battleCenter + right * lateral + forward * depth + Vector3.up * (diameter * 0.5f);
                monsterObject.transform.localScale = Vector3.one * diameter;
                Renderer renderer = monsterObject.GetComponent<Renderer>();
                renderer.sharedMaterial = PrototypeMaterials.Create(monsterColor, 0.24f);
                Rigidbody body = monsterObject.AddComponent<Rigidbody>();
                body.isKinematic = true;
                body.useGravity = false;
                IslandMonster monster = monsterObject.AddComponent<IslandMonster>();
                monster.Configure(monsterHealth * monsterHealthMultiplier, monsterColor, monsterHurtColor,
                    viewCamera, handCameraDistance, 1.5f + index * 0.7f);
                monster.Died += HandleMonsterDied;
                activeMonsters.Add(monster);
            }
        }

        private void HandleMonsterDied(IslandMonster monster)
        {
            if (monster != null) monster.Died -= HandleMonsterDied;
            if (phase != EncounterPhase.Fighting) return;
            for (int i = 0; i < activeMonsters.Count; i++)
                if (activeMonsters[i] != null && !activeMonsters[i].IsDead) return;
            phase = EncounterPhase.Victory;
            finishTimer = Time.unscaledTimeAsDouble + 0.6;
            prompt.text = "AREA CLEARED";
        }

        private void Update()
        {
            if (phase == EncounterPhase.Victory && Time.unscaledTimeAsDouble >= finishTimer)
                StartCoroutine(FinishBattle());
        }

        private bool IsPointerOverCard(Vector2 screenPosition)
        {
            return playerHand != null && playerHand.IsPointerOverCameraHand(screenPosition);
        }

        private IEnumerator FinishBattle()
        {
            phase = EncounterPhase.Returning;
            battleCameraController.enabled = false;
            ReleaseActivityTimeController();
            foreach (IslandMonster monster in activeMonsters)
                if (monster != null) monster.Died -= HandleMonsterDied;
            activeMonsters.Clear();
            if (playerHand != null)
            {
                playerHand.ClearHand();
                Destroy(playerHand.gameObject);
            }
            playerHand = null;

            yield return MoveCameraTo(strategicCameraPosition, strategicCameraRotation, cameraReturnSeconds);
            if (pendingEncounters.Count > 0)
            {
                yield return BeginBattle(pendingEncounters.Dequeue());
                yield break;
            }

            phase = EncounterPhase.Exploring;
            if (strategicCameraController != null) strategicCameraController.enabled = true;
            if (groundInteraction != null) groundInteraction.enabled = true;
            prompt.text = IsMapComplete() ? "MAP CLEARED" : "CHOOSE A GLOWING NEIGHBORING TILE";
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

        private int FindNodeIndex(string id)
        {
            for (int i = 0; i < map.Nodes.Count; i++) if (map.Nodes[i].id == id) return i;
            return 0;
        }

        private bool IsMapComplete()
        {
            if (map == null || map.Nodes.Count == 0) return false;
            for (int i = 0; i < map.Nodes.Count; i++)
                if (map.GetVisibility(map.Nodes[i].id) != FragmentMapVisibility.Revealed) return false;
            return true;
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
            canvasObject.AddComponent<GraphicRaycaster>();

            prompt = CampaignUiFactory.CreateText("Exploration Prompt", canvasObject.transform, 24,
                TextAnchor.UpperCenter, Color.white);
            prompt.fontStyle = FontStyle.Bold;
            RectTransform rect = prompt.rectTransform;
            rect.anchorMin = new Vector2(0.5f, 1f);
            rect.anchorMax = new Vector2(0.5f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, -28f);
            rect.sizeDelta = new Vector2(760f, 42f);
        }

        private void OnDestroy()
        {
            if (map != null) map.IslandOpened -= HandleIslandOpened;
            if (battleCameraController != null)
            {
                battleCameraController.enabled = false;
                Destroy(battleCameraController);
            }
            if (playerHand != null) Destroy(playerHand.gameObject);
            ReleaseActivityTimeController();
        }

        private void ReleaseActivityTimeController()
        {
            if (activityTimeController == null) return;
            activityTimeController.enabled = false;
            Destroy(activityTimeController.gameObject);
            activityTimeController = null;
        }
    }
}
