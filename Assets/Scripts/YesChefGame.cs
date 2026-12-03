using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace YesChef
{
    public enum IngredientType { Vegetable, Cheese, Meat }
    public enum IngredientState { Raw, Prepared }
    public enum GamePhase { Instructions, Playing, Paused, GameOver }
    public enum NpcGift { None, Cheese, PrepareAny, PrepareVegetable }
    public enum ControlScheme { KeyboardMouse, Gamepad, Touch }

    [Serializable]
    public sealed class Ingredient
    {
        public IngredientType Type;
        public IngredientState State;
        public Ingredient(IngredientType type, IngredientState state = IngredientState.Raw) { Type = type; State = state; }
        public bool Ready => Type == IngredientType.Cheese || State == IngredientState.Prepared;
        public string DisplayName => Type == IngredientType.Vegetable ? (Ready ? "Chopped veg" : "Raw veg") : Type == IngredientType.Meat ? (Ready ? "Cooked meat" : "Raw meat") : "Cheese";
        public Color Color => Type == IngredientType.Vegetable ? (Ready ? new Color(.25f, .85f, .25f) : new Color(.1f, .45f, .1f)) : Type == IngredientType.Meat ? (Ready ? new Color(.45f, .22f, .08f) : new Color(.9f, .25f, .3f)) : new Color(1f, .78f, .12f);
        public static int Value(IngredientType type) => type == IngredientType.Vegetable ? 20 : type == IngredientType.Meat ? 30 : 10;
    }

    [Serializable]
    public sealed class Order
    {
        public readonly List<IngredientType> Required = new List<IngredientType>();
        public readonly List<bool> Delivered = new List<bool>();
        public float OpenFor;
        public bool Active;
        public float RespawnIn;
        public int LastAward;
        public float AwardVisibleFor;
        public string CustomerName;
        public int LastTimeBonus;
        public int LastComboBonus;

        public void Spawn(string customerName, IngredientType[] recipe = null)
        {
            Required.Clear(); Delivered.Clear(); OpenFor = 0; Active = true; LastAward = 0;
            CustomerName = customerName;
            int count = recipe != null ? recipe.Length : UnityEngine.Random.value < .5f ? 2 : 3;
            for (int i = 0; i < count; i++) { Required.Add(recipe != null ? recipe[i] : (IngredientType)UnityEngine.Random.Range(0, 3)); Delivered.Add(false); }
        }

        public bool TryDeliver(Ingredient ingredient)
        {
            if (!Active || ingredient == null || !ingredient.Ready) return false;
            for (int i = 0; i < Required.Count; i++)
                if (!Delivered[i] && Required[i] == ingredient.Type) { Delivered[i] = true; return true; }
            return false;
        }

        public bool Complete { get { for (int i = 0; i < Delivered.Count; i++) if (!Delivered[i]) return false; return Active; } }
        public int BaseValue { get { int total = 0; foreach (var item in Required) total += Ingredient.Value(item); return total; } }
        public int TimePenalty => Mathf.FloorToInt(OpenFor);
        public int TimeBonus => OpenFor < 15f ? 20 : OpenFor < 30f ? 10 : OpenFor < 45f ? 5 : 0;
        public int Score => Mathf.Max(5, BaseValue - TimePenalty) + TimeBonus;
    }

    public sealed class YesChefGame : MonoBehaviour
    {
        public const float InteractionRadius = 2.65f;
        public static YesChefGame Instance { get; private set; }
        public GamePhase Phase { get; private set; } = GamePhase.Instructions;
        public Ingredient Held { get; private set; }
        public int Score { get; private set; }
        public int OrdersServed { get; private set; }
        public ControlScheme ActiveControlScheme { get; private set; }
        public float Remaining { get; private set; } = 180f;
        public readonly Order[] Orders = { new Order(), new Order(), new Order(), new Order() };
        static readonly string[] CustomerNames = { "Metal Bat", "Atomic Samurai", "Iaian", "A-Class Hero", "B-Class Hero", "C-Class Hero", "HA Executive", "Field Agent", "Tanktop Master", "Mumen Rider", "Fubuki", "Stinger", "Lightning Max", "Golden Ball", "Spring Mustachio", "HA Director" };

        static readonly IngredientType[][] PracticeRecipes =
        {
            new[] { IngredientType.Cheese, IngredientType.Vegetable },
            new[] { IngredientType.Cheese, IngredientType.Meat },
            new[] { IngredientType.Vegetable, IngredientType.Vegetable },
            new[] { IngredientType.Meat, IngredientType.Vegetable }
        };
        bool practice;
        int peakCombo;
        internal static float HudScale => Mathf.Min(1f, Screen.width / 1280f, Screen.height / 720f);
        static float ViewWidth => Screen.width / HudScale;
        static float ViewHeight => Screen.height / HudScale;
        static float TouchY => ViewHeight - 315f;
        static Rect RunButton => new Rect(14, TouchY - 8, 58, 44);
        static Rect UseButton => new Rect(ViewWidth - 92, TouchY + 55, 76, 76);
        static Rect IngredientButton(int index) => new Rect(ViewWidth - 260 + index * 76, TouchY - 8, 68, 48);
        static readonly Rect[] DirectionButtons =
        {
            new Rect(72, 0, 58, 58), new Rect(72, 116, 58, 58),
            new Rect(14, 58, 58, 58), new Rect(130, 58, 58, 58)
        };
        static readonly Vector2[] Directions = { Vector2.up, Vector2.down, Vector2.left, Vector2.right };
        static readonly string[] DirectionLabels = { "▲", "▼", "◀", "▶" };

        const string HighScoreKey = "YesChef.HighScore";
        const string OnboardingKey = "YesChef.OnboardingSeen";
        readonly List<Interactable> interactables = new List<Interactable>();
        PlayerController player;
        readonly CustomerWindow[] customerWindows = new CustomerWindow[4];
        int nextCustomer;
        GUIStyle title, heading, body, centered, button, small;
        Texture2D panelTexture;
        Texture2D splashTexture;
        bool newHighScore;
        bool firstSession;
        float scorePulse;
        int lastScreenWidth, lastScreenHeight;
        Camera gameCamera;
        float speedSupportCooldown;
        float speedSupportVisible;
        GameObject speedSupportVisual;
        bool speedSupportRunning;
        int combo;
        float comboWindow;
        string dynamicHint = "Find the refrigerator to begin.";
        float hintAlpha = 1f;
        float schemeNoticeUntil;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void EnsureGame() { if (FindFirstObjectByType<YesChefGame>() == null) new GameObject("Yes Chef Game").AddComponent<YesChefGame>(); }

        void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;
            firstSession = PlayerPrefs.GetInt(OnboardingKey, 0) == 0;
            ActiveControlScheme = Application.isMobilePlatform ? ControlScheme.Touch : HasConnectedGamepad() ? ControlScheme.Gamepad : ControlScheme.KeyboardMouse;
            Application.targetFrameRate = Application.platform == RuntimePlatform.WebGLPlayer ? 60 : 120;
#if UNITY_WEBGL && !UNITY_EDITOR
            WebGLInput.captureAllKeyboardInput = false;
#endif
            if (Application.isMobilePlatform) Screen.orientation = ScreenOrientation.LandscapeLeft;
            BuildKitchen();
        }
        void OnEnable()
        {
            if (Instance == null) Instance = this;
            var obsoleteQueue = GameObject.Find("Hero Customer Queue"); if (obsoleteQueue != null) Destroy(obsoleteQueue);
        }

        void Start()
        {
            panelTexture = new Texture2D(1, 1); panelTexture.SetPixel(0, 0, new Color(.035f, .045f, .06f, .94f)); panelTexture.Apply();
            splashTexture = Resources.Load<Texture2D>("ChefGenosSplash");
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused && Phase == GamePhase.Playing) Pause();
        }

        void Update()
        {
            DetectControlScheme();
            if (Screen.width != lastScreenWidth || Screen.height != lastScreenHeight) FitCamera();
            if (Phase == GamePhase.Instructions)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.JoystickButton0)) Begin();
                else if (Input.GetKeyDown(KeyCode.JoystickButton1)) QuitGame();
                return;
            }
            if (Phase == GamePhase.GameOver)
            {
                if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.JoystickButton0)) Begin();
                else if (Input.GetKeyDown(KeyCode.JoystickButton1)) QuitGame();
                return;
            }
            if (Phase == GamePhase.Paused)
            {
                if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton7) || Input.GetKeyDown(KeyCode.JoystickButton0)) Resume();
                else if (Input.GetKeyDown(KeyCode.JoystickButton1)) QuitGame();
                return;
            }
            if (Input.GetKeyDown(KeyCode.Escape) || Input.GetKeyDown(KeyCode.JoystickButton7)) { Pause(); return; }
            if (ActiveControlScheme == ControlScheme.Touch) HandleTouchActions();
            if ((Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.JoystickButton5)) && SpeedSupportReady) ActivateSpeedSupport();
            scorePulse = Mathf.Max(0, scorePulse - Time.unscaledDeltaTime);
            if (Phase == GamePhase.Playing) speedSupportCooldown = Mathf.Max(0, speedSupportCooldown - Time.unscaledDeltaTime);
            speedSupportVisible = Mathf.Max(0, speedSupportVisible - Time.unscaledDeltaTime);
            comboWindow = Mathf.Max(0, comboWindow - Time.unscaledDeltaTime); if (comboWindow <= 0) combo = 0;
            if (speedSupportVisible <= 0 && speedSupportVisual != null && !speedSupportRunning) { Destroy(speedSupportVisual); speedSupportVisual = null; }
            if (Phase != GamePhase.Playing) return;
            UpdateDynamicHint();
            if (!practice) Remaining -= Time.deltaTime;
            for (int i = 0; i < Orders.Length; i++)
            {
                var order = Orders[i];
                if (order.Active) order.OpenFor += Time.deltaTime;
                else { order.RespawnIn -= Time.deltaTime; if (order.RespawnIn <= 0) SpawnOrder(i); }
                order.AwardVisibleFor = Mathf.Max(0, order.AwardVisibleFor - Time.deltaTime);
            }
            if (Remaining <= 0) EndGame();
            var closest = Closest(player.transform.position, InteractionRadius);
            foreach (var item in interactables) item.SetHighlighted(item == closest);
        }

        static bool HasConnectedGamepad()
        {
            foreach (string name in Input.GetJoystickNames()) if (!string.IsNullOrWhiteSpace(name)) return true;
            return false;
        }

        void DetectControlScheme()
        {
            if (Input.touchCount > 0) { SetControlScheme(ControlScheme.Touch); return; }
            bool keyboard = Input.GetKey(KeyCode.W) || Input.GetKey(KeyCode.A) || Input.GetKey(KeyCode.S) || Input.GetKey(KeyCode.D)
                || Input.GetKey(KeyCode.UpArrow) || Input.GetKey(KeyCode.DownArrow) || Input.GetKey(KeyCode.LeftArrow) || Input.GetKey(KeyCode.RightArrow)
                || Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.R) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return)
                || Input.GetKeyDown(KeyCode.Escape) || Input.GetMouseButtonDown(0) || Input.GetMouseButtonDown(1);
            if (keyboard) { SetControlScheme(ControlScheme.KeyboardMouse); return; }
            bool gamepadButton = false;
            for (int i = 0; i <= 19; i++) if (Input.GetKey((KeyCode)((int)KeyCode.JoystickButton0 + i))) { gamepadButton = true; break; }
            bool gamepadStick = HasConnectedGamepad() && (Mathf.Abs(Input.GetAxisRaw("Horizontal")) > .18f || Mathf.Abs(Input.GetAxisRaw("Vertical")) > .18f);
            if (gamepadButton || gamepadStick) SetControlScheme(ControlScheme.Gamepad);
            else if (ActiveControlScheme == ControlScheme.Gamepad && !HasConnectedGamepad()) SetControlScheme(Application.isMobilePlatform ? ControlScheme.Touch : ControlScheme.KeyboardMouse);
        }

        void SetControlScheme(ControlScheme scheme)
        {
            if (ActiveControlScheme == scheme) return;
            ActiveControlScheme = scheme; schemeNoticeUntil = Time.unscaledTime + 2.2f; hintAlpha = .2f;
            if (player != null) { player.MobileMove = Vector2.zero; player.MobileSprint = false; }
        }

        public void Register(Interactable item) => interactables.Add(item);
        public Interactable Closest(Vector3 position, float radius)
        {
            Interactable best = null; float bestDistance = radius;
            foreach (var item in interactables) { float d = Vector3.Distance(position, item.transform.position); if (d < bestDistance) { best = item; bestDistance = d; } }
            return best;
        }

        public void SetHeld(Ingredient ingredient) { Held = ingredient; player.SetHeldVisual(ingredient); }
        public bool ClearHeld() { if (Held == null) return false; SetHeld(null); return true; }

        public int CompleteOrder(int index)
        {
            var order = Orders[index]; combo = comboWindow > 0 ? combo + 1 : 1; comboWindow = 12f; peakCombo = Mathf.Max(peakCombo, combo);
            int comboBonus = Mathf.Max(0, combo - 1) * 5; int award = order.Score + comboBonus;
            Score = Mathf.Max(0, Score + award); OrdersServed++; scorePulse = .55f; order.LastAward = award; order.LastTimeBonus = order.TimeBonus; order.LastComboBonus = comboBonus; order.AwardVisibleFor = 3f; order.Active = false; order.RespawnIn = 5f;
            return award;
        }

        void Begin() => BeginShift(false);
        void BeginPractice() => BeginShift(true);
        void BeginShift(bool usePracticeMode)
        {
            practice = usePracticeMode; peakCombo = 0;
            StopAllCoroutines(); Score = 0; OrdersServed = 0; Remaining = 180f; newHighScore = false; scorePulse = 0; combo = 0; comboWindow = 0; speedSupportCooldown = 0; speedSupportVisible = 0; speedSupportRunning = false; if (speedSupportVisual != null) Destroy(speedSupportVisual); SetHeld(null); player.ResetPlayer();
            foreach (var station in interactables) station.ResetStation();
            nextCustomer = UnityEngine.Random.Range(0, CustomerNames.Length);
            for (int i = 0; i < Orders.Length; i++) SpawnOrder(i);
            if (firstSession) { PlayerPrefs.SetInt(OnboardingKey, 1); PlayerPrefs.Save(); firstSession = false; }
            Phase = GamePhase.Playing; Time.timeScale = 1;
        }
        void Pause() { player.MobileMove = Vector2.zero; player.MobileSprint = false; Phase = GamePhase.Paused; Time.timeScale = 0; }
        void ReturnToMenu() { StopAllCoroutines(); Phase = GamePhase.Instructions; Time.timeScale = 1; }
        void Resume() { Phase = GamePhase.Playing; Time.timeScale = 1; }
        void EndGame()
        {
            Remaining = 0; Phase = GamePhase.GameOver; Time.timeScale = 0;
            int previous = PlayerPrefs.GetInt(HighScoreKey, 0);
            if (Score > previous) { PlayerPrefs.SetInt(HighScoreKey, Score); PlayerPrefs.Save(); newHighScore = true; }
        }

        void QuitGame()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            ReturnToMenu();
#elif UNITY_EDITOR
            Time.timeScale = 1f;
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Time.timeScale = 1f;
            Application.Quit();
#endif
        }

        bool SpeedSupportReady
        {
            get
            {
                if (speedSupportCooldown > 0 || Phase != GamePhase.Playing) return false;
                int active = 0; float oldest = 0;
                foreach (var order in Orders) if (order.Active) { active++; oldest = Mathf.Max(oldest, order.OpenFor); }
                return active >= 3 && oldest >= 10f;
            }
        }

        void ActivateSpeedSupport()
        {
            if (!SpeedSupportReady) return;
            speedSupportCooldown = 35f; speedSupportVisible = 5f; speedSupportRunning = true;
            if (speedSupportVisual != null) Destroy(speedSupportVisual);
            speedSupportVisual = AddCharacterBillboard("Flashy Flash and Sonic Support", "ChibiSpeedSupport", new Vector3(6.5f, 2.4f, 3.7f), new Vector2(3.6f, 2.4f));
            CreateCharacterParticles(speedSupportVisual.transform, new Color(.45f, .75f, 1f));
            player.Notify("SPEED SUPPORT! Flashy Flash and Sonic are dashing to the windows!");
            StartCoroutine(RunSpeedSupport());
        }

        IEnumerator RunSpeedSupport()
        {
            for (int i = 0; i < Orders.Length; i++)
            {
                var order = Orders[i]; if (!order.Active) continue;
                Vector3 start = speedSupportVisual.transform.position;
                Vector3 target = customerWindows[i].transform.position + new Vector3(1.3f, 1.8f, 0);
                float travel = 0;
                while (travel < 1f)
                {
                    if (Phase == GamePhase.Playing) travel += Time.unscaledDeltaTime / .24f;
                    speedSupportVisual.transform.position = Vector3.Lerp(start, target, Mathf.SmoothStep(0, 1, travel));
                    yield return null;
                }
                for (int slot = 0; slot < order.Delivered.Count; slot++) if (!order.Delivered[slot]) { order.Delivered[slot] = true; break; }
                customerWindows[i].ReactToSupport();
                if (order.Complete) CompleteOrder(i);
                yield return new WaitForSecondsRealtime(.12f);
            }
            speedSupportRunning = false; speedSupportVisible = .45f;
            player.Notify("Speed Support finished every supply run!");
        }

        public bool TryGiveIngredient(IngredientType type)
        {
            if (Held != null) return false; SetHeld(new Ingredient(type)); return true;
        }

        public void TryTakeFromFridge(IngredientType type)
        {
            if (Phase == GamePhase.Playing && Held == null && Closest(player.transform.position, InteractionRadius) is FridgeStation) SetHeld(new Ingredient(type));
        }

        public bool TryInstantPrepare(IngredientType? requiredType = null)
        {
            if (Held == null || Held.Ready || (requiredType.HasValue && Held.Type != requiredType.Value)) return false;
            Held.State = IngredientState.Prepared; SetHeld(Held); return true;
        }

        public void PlayPsychicEffect() { StartCoroutine(PsychicPreparationFx()); }

        IEnumerator PsychicPreparationFx()
        {
            const int count = 8; var orbs = new GameObject[count];
            for (int i = 0; i < count; i++) orbs[i] = CreateDecoration("Psychic Spark", PrimitiveType.Sphere, player.transform.position, Vector3.one * .13f, new Color(.18f, 1f, .42f));
            float elapsed = 0;
            while (elapsed < 1.15f)
            {
                if (Phase == GamePhase.Playing) elapsed += Time.unscaledDeltaTime;
                for (int i = 0; i < count; i++)
                {
                    float angle = elapsed * 9f + i * Mathf.PI * 2f / count; float radius = Mathf.Lerp(1.25f, .25f, elapsed / 1.15f);
                    orbs[i].transform.position = player.transform.position + new Vector3(Mathf.Cos(angle) * radius, .8f + Mathf.Sin(angle * 2f) * .35f, Mathf.Sin(angle) * radius);
                }
                yield return null;
            }
            foreach (var orb in orbs) Destroy(orb);
        }

        void SpawnOrder(int windowIndex)
        {
            int profile = 0;
            for (int attempt = 0; attempt < CustomerNames.Length; attempt++)
            {
                profile = nextCustomer++ % CustomerNames.Length; bool alreadyServing = false;
                for (int i = 0; i < Orders.Length; i++) if (i != windowIndex && Orders[i].Active && Orders[i].CustomerName == CustomerNames[profile]) { alreadyServing = true; break; }
                if (!alreadyServing) break;
            }
            Orders[windowIndex].Spawn(CustomerNames[profile], practice ? PracticeRecipes[windowIndex] : null);
            if (customerWindows[windowIndex] != null) customerWindows[windowIndex].SetCustomer(CustomerNames[profile], profile < 8 ? "ChibiCustomerRoster" : "ChibiCustomerRoster2", profile % 8);
        }

        void BuildKitchen()
        {
            gameCamera = Camera.main;
            if (gameCamera == null) { var go = new GameObject("Main Camera"); gameCamera = go.AddComponent<Camera>(); go.tag = "MainCamera"; }
            gameCamera.transform.position = new Vector3(0, 18, -8.5f); gameCamera.transform.LookAt(Vector3.zero); gameCamera.orthographic = true; gameCamera.backgroundColor = new Color(.025f, .035f, .055f); FitCamera();
            CreatePrimitive("Floor", PrimitiveType.Cube, Vector3.zero, new Vector3(18, .3f, 13), new Color(.14f, .17f, .21f));
            for (int x = -4; x <= 4; x++) for (int z = -3; z <= 2; z++)
                CreatePrimitive("Floor Tile", PrimitiveType.Cube, new Vector3(x * 2f, .18f, z * 2f + .5f), new Vector3(1.92f, .04f, 1.92f), ((x + z) & 1) == 0 ? new Color(.23f, .28f, .33f) : new Color(.18f, .22f, .27f));
            CreatePrimitive("North Wall", PrimitiveType.Cube, new Vector3(0, 1.2f, 6.5f), new Vector3(18.5f, 2.4f, .4f), new Color(.33f, .38f, .44f));
            CreatePrimitive("South Wall", PrimitiveType.Cube, new Vector3(0, 1.2f, -6.5f), new Vector3(18.5f, 2.4f, .4f), new Color(.33f, .38f, .44f));
            CreatePrimitive("East Wall", PrimitiveType.Cube, new Vector3(9, 1.2f, 0), new Vector3(.4f, 2.4f, 13), new Color(.33f, .38f, .44f));
            CreatePrimitive("West Wall", PrimitiveType.Cube, new Vector3(-9, 1.2f, 0), new Vector3(.4f, 2.4f, 13), new Color(.33f, .38f, .44f));

            player = CreatePrimitive("Genos Chef", PrimitiveType.Capsule, new Vector3(0, 1.1f, -2.5f), new Vector3(.85f, 1f, .85f), new Color(.055f, .065f, .08f)).AddComponent<PlayerController>();
            CreateChefDetails(player.transform);
            AddStation<FridgeStation>("Refrigerator", new Vector3(6.9f, .9f, 3.9f), new Vector3(2.2f, 1.8f, 2.4f), new Color(.12f, .58f, .82f));
            AddStation<ChopStation>("Chopping Table", new Vector3(1.7f, .65f, 2.7f), new Vector3(3.2f, 1.3f, 1.7f), new Color(.18f, .62f, .39f));
            AddStation<StoveStation>("Stove", new Vector3(1.7f, .65f, -.1f), new Vector3(3.2f, 1.3f, 1.7f), new Color(.25f, .28f, .33f));
            AddStation<TrashStation>("Trash", new Vector3(6.9f, .75f, -3.8f), new Vector3(1.8f, 1.5f, 1.8f), new Color(.88f, .34f, .15f));
            for (int i = 0; i < 4; i++) { var window = AddStation<CustomerWindow>("Window " + (i + 1), new Vector3(-7.7f, .7f, 4.4f - i * 2.9f), new Vector3(1.8f, 1.4f, 1.8f), new Color(.7f, .2f, .32f)); window.Index = i; customerWindows[i] = window; }
            CreateKitchenDetails();
            CreateHeroEasterEggs();
            var lightGo = new GameObject("Kitchen Light"); var light = lightGo.AddComponent<Light>(); light.type = LightType.Directional; light.intensity = 1.15f; light.transform.rotation = Quaternion.Euler(45, -30, 0);
        }

        void FitCamera()
        {
            if (gameCamera == null) return;
            lastScreenWidth = Screen.width; lastScreenHeight = Screen.height;
            float aspect = Mathf.Max(1f, (float)Screen.width / Mathf.Max(1, Screen.height));
            gameCamera.orthographicSize = Mathf.Max(7.6f, 10.2f / aspect);
        }

        void CreateChefDetails(Transform chef)
        {
            if (Resources.Load<Texture2D>("ChibiGenos") != null)
            {
                var bodyRenderer = chef.GetComponent<Renderer>(); if (bodyRenderer != null) bodyRenderer.enabled = false;
                AddCharacterBillboard(chef, "ChibiGenos", new Vector3(0, .48f, 0), new Vector2(2.25f, 3.38f));
                return;
            }
            Color skin = new Color(.96f, .78f, .62f);
            Color blond = new Color(1f, .78f, .12f);
            Color metal = new Color(.28f, .31f, .36f);
            Color glow = new Color(1f, .72f, .08f);
            Color apronPink = new Color(1f, .22f, .58f);

            AddChefPart(chef, "Head", PrimitiveType.Sphere, new Vector3(0, .9f, 0), new Vector3(.72f, .68f, .72f), skin);
            AddChefPart(chef, "Pink Apron", PrimitiveType.Cube, new Vector3(0, .12f, .48f), new Vector3(.9f, 1.02f, .09f), apronPink);
            AddChefPart(chef, "Apron Waist", PrimitiveType.Cube, new Vector3(0, -.24f, .5f), new Vector3(1.08f, .12f, .1f), new Color(.96f, .62f, .78f));
            AddChefPart(chef, "Apron Pocket", PrimitiveType.Cube, new Vector3(0, -.05f, .56f), new Vector3(.42f, .28f, .05f), new Color(1f, .48f, .7f));

            AddChefPart(chef, "Left Cyborg Arm", PrimitiveType.Capsule, new Vector3(-.7f, .1f, 0), new Vector3(.27f, .66f, .27f), metal, Quaternion.Euler(0, 0, -10));
            AddChefPart(chef, "Right Cyborg Arm", PrimitiveType.Capsule, new Vector3(.7f, .1f, 0), new Vector3(.27f, .66f, .27f), metal, Quaternion.Euler(0, 0, 10));
            AddChefPart(chef, "Left Core", PrimitiveType.Sphere, new Vector3(-.7f, .18f, .18f), Vector3.one * .2f, glow);
            AddChefPart(chef, "Right Core", PrimitiveType.Sphere, new Vector3(.7f, .18f, .18f), Vector3.one * .2f, glow);

            AddChefPart(chef, "Left Eye", PrimitiveType.Sphere, new Vector3(-.2f, .94f, .58f), new Vector3(.13f, .08f, .07f), glow);
            AddChefPart(chef, "Right Eye", PrimitiveType.Sphere, new Vector3(.2f, .94f, .58f), new Vector3(.13f, .08f, .07f), glow);

            for (int i = 0; i < 9; i++)
            {
                float angle = i * 40f * Mathf.Deg2Rad;
                Vector3 position = new Vector3(Mathf.Sin(angle) * .43f, 1.45f + (i % 2) * .08f, Mathf.Cos(angle) * .43f);
                AddChefPart(chef, "Blond Hair Spike", PrimitiveType.Capsule, position, new Vector3(.18f, .42f, .18f), blond, Quaternion.Euler((i % 2 == 0 ? 18 : -18), i * 40f, 0));
            }
        }

        GameObject AddChefPart(Transform parent, string partName, PrimitiveType type, Vector3 localPosition, Vector3 localScale, Color color, Quaternion? localRotation = null)
        {
            var part = CreatePrimitive(partName, type, Vector3.zero, Vector3.one, color);
            part.transform.SetParent(parent, false); part.transform.localPosition = localPosition; part.transform.localScale = localScale; part.transform.localRotation = localRotation ?? Quaternion.identity;
            var collider = part.GetComponent<Collider>(); if (collider != null) Destroy(collider);
            return part;
        }

        void CreateKitchenDetails()
        {
            CreatePrimitive("Fridge Door", PrimitiveType.Cube, new Vector3(6.9f, 1.28f, 2.66f), new Vector3(1.9f, .85f, .08f), new Color(.42f, .82f, .98f));
            CreatePrimitive("Fridge Handle", PrimitiveType.Cube, new Vector3(7.62f, 1.25f, 2.55f), new Vector3(.11f, .62f, .12f), new Color(.88f, .94f, .98f));
            CreatePrimitive("Chopping Board", PrimitiveType.Cube, new Vector3(1.7f, 1.34f, 2.7f), new Vector3(1.75f, .08f, 1.05f), new Color(.72f, .48f, .24f));
            CreatePrimitive("Knife", PrimitiveType.Cube, new Vector3(1.7f, 1.46f, 2.7f), new Vector3(.12f, .06f, .8f), new Color(.82f, .88f, .92f));
            for (int i = 0; i < 2; i++) CreatePrimitive("Burner " + (i + 1), PrimitiveType.Cylinder, new Vector3(.9f + i * 1.6f, 1.37f, -.1f), new Vector3(.58f, .06f, .58f), new Color(.05f, .06f, .07f));
            CreatePrimitive("Service Counter", PrimitiveType.Cube, new Vector3(-7.1f, .28f, 0), new Vector3(1.05f, .28f, 12f), new Color(.48f, .27f, .13f));
            CreateDecoration("Runner Mat", PrimitiveType.Cube, new Vector3(1.2f, .23f, -4.9f), new Vector3(6.2f, .04f, 1.15f), new Color(.5f, .08f, .16f));
            CreateDecoration("Sink Counter", PrimitiveType.Cube, new Vector3(4.8f, .65f, 4.9f), new Vector3(2.35f, 1.3f, 1.15f), new Color(.25f, .48f, .58f));
            CreateDecoration("Sink Basin", PrimitiveType.Cube, new Vector3(4.8f, 1.34f, 4.9f), new Vector3(1.25f, .1f, .7f), new Color(.55f, .68f, .72f));
            CreateDecoration("Faucet", PrimitiveType.Cylinder, new Vector3(4.8f, 1.62f, 5.2f), new Vector3(.09f, .35f, .09f), new Color(.75f, .82f, .86f));
            for (int i = 0; i < 4; i++)
            {
                CreateDecoration("Wall Cabinet", PrimitiveType.Cube, new Vector3(-1.8f + i * 1.15f, 2.25f, 6.15f), new Vector3(1.02f, 1.25f, .28f), i % 2 == 0 ? new Color(.17f, .42f, .47f) : new Color(.2f, .5f, .42f));
                CreateDecoration("Pendant Light", PrimitiveType.Sphere, new Vector3(-4.2f + i * 2.8f, 4.2f, -1.8f), new Vector3(.35f, .18f, .35f), new Color(1f, .75f, .28f));
            }
            CreateDecoration("Veg Crate", PrimitiveType.Cube, new Vector3(7.35f, .45f, .8f), new Vector3(1.2f, .65f, 1.2f), new Color(.5f, .3f, .12f));
            for (int i = 0; i < 5; i++) CreateDecoration("Fresh Produce", PrimitiveType.Sphere, new Vector3(7.05f + (i % 2) * .45f, .88f, .55f + (i / 2) * .3f), Vector3.one * .22f, i % 2 == 0 ? new Color(.2f, .8f, .25f) : new Color(1f, .32f, .12f));
            CreateCharacterParticles(GameObject.Find("Stove").transform, new Color(1f, .55f, .16f));
        }

        GameObject CreateDecoration(string objectName, PrimitiveType type, Vector3 position, Vector3 scale, Color color)
        {
            var item = CreatePrimitive(objectName, type, position, scale, color); var collider = item.GetComponent<Collider>(); if (collider != null) Destroy(collider); return item;
        }

        void CreateHeroEasterEggs()
        {
            // Saitama / OPM wall branding.
            CreatePrimitive("Hero Poster", PrimitiveType.Cube, new Vector3(-3.9f, 2.05f, 6.22f), new Vector3(4.1f, 1.7f, .08f), new Color(1f, .78f, .08f));
            CreateWorldLabel("OPM HERO KITCHEN", new Vector3(-3.9f, 2.1f, 6.12f), Quaternion.Euler(0, 180, 0), .14f, Color.red);
            var saitama = AddCharacterBillboard("Saitama Mascot", "ChibiSaitama", new Vector3(-6.2f, 1.05f, 5.25f), new Vector2(1.55f, 2.32f));
            ConfigureNpc(saitama, "Saitama", "Discount day. Want some cheese?", NpcGift.Cheese, new Color(1f, .82f, .15f));

            // Tatsumaki floating above the kitchen with a green psychic aura.
            var tatsumaki = AddCharacterBillboard("Flying Tatsumaki", "ChibiTatsumaki", new Vector3(5.1f, 3.2f, .8f), new Vector2(1.7f, 2.55f));
            ConfigureNpc(tatsumaki, "Tatsumaki", "Move. I'll prepare that with psychic power.", NpcGift.PrepareAny, new Color(.2f, 1f, .4f));

            // Bang and Bomb are permanent prep cooks beside a second chopping board.
            CreatePrimitive("Masters Prep Table", PrimitiveType.Cube, new Vector3(-1.5f, .6f, 4.8f), new Vector3(2.7f, 1.2f, 1.25f), new Color(.35f, .62f, .38f));
            var masters = AddCharacterBillboard("Bang and Bomb Chopping", "ChibiBangBomb", new Vector3(-1.5f, 1.2f, 4.15f), new Vector2(3.1f, 2.58f));
            ConfigureNpc(masters, "Bang & Bomb", "A master needs only one strike to chop vegetables.", NpcGift.PrepareVegetable, new Color(.75f, .9f, 1f));
            for (int i = 0; i < 3; i++) AddChefPart(transform, "Chopped Veg", PrimitiveType.Sphere, new Vector3(-1.8f + i * .3f, 1.27f, 4.8f), Vector3.one * .16f, new Color(.15f, .85f, .25f));

            // King quietly plays games in the corner.
            CreatePrimitive("King Arcade Cabinet", PrimitiveType.Cube, new Vector3(5.2f, 1.05f, -5.25f), new Vector3(1.45f, 2.1f, .85f), new Color(.17f, .12f, .3f));
            CreatePrimitive("Arcade Screen", PrimitiveType.Cube, new Vector3(5.2f, 1.35f, -4.79f), new Vector3(1.08f, .72f, .05f), new Color(.15f, .85f, 1f));
            var king = AddCharacterBillboard("King Gaming", "ChibiKing", new Vector3(5.2f, 1.0f, -3.85f), new Vector2(1.7f, 1.86f));
            ConfigureNpc(king, "King", "Can't pause. This is the final boss.", NpcGift.None, new Color(.35f, .65f, 1f));
            CreateWorldLabel("KING OF GAMES", new Vector3(5.2f, 2.22f, -4.76f), Quaternion.Euler(0, 0, 0), .08f, new Color(.5f, .9f, 1f));
        }

        void ConfigureNpc(GameObject root, string characterName, string dialogue, NpcGift gift, Color effectColor)
        {
            var npc = root.AddComponent<ChibiNpc>(); npc.CharacterName = characterName; npc.Dialogue = dialogue; npc.Gift = gift; Register(npc);
            var motion = root.AddComponent<ChibiActorMotion>(); motion.Amplitude = characterName == "Tatsumaki" ? .22f : .07f;
            CreateCharacterParticles(root.transform, effectColor);
        }

        void CreateCharacterParticles(Transform parent, Color color)
        {
            var go = new GameObject("Character FX"); go.transform.SetParent(parent, false);
            var particles = go.AddComponent<ParticleSystem>(); var main = particles.main; main.loop = true; main.startLifetime = 1.1f; main.startSpeed = .35f; main.startSize = .1f; main.startColor = color; main.maxParticles = 24; main.simulationSpace = ParticleSystemSimulationSpace.Local;
            var emission = particles.emission; emission.rateOverTime = 9;
            var shape = particles.shape; shape.shapeType = ParticleSystemShapeType.Circle; shape.radius = .65f;
            var renderer = particles.GetComponent<ParticleSystemRenderer>(); renderer.renderMode = ParticleSystemRenderMode.Billboard; var shader = Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Universal Render Pipeline/Particles/Unlit"); if (shader != null) renderer.material = new Material(shader);
        }

        GameObject AddFigure(string figureName, Vector3 position, Color outfit, Color hair, Color skin)
        {
            var root = new GameObject(figureName); root.transform.position = position;
            AddChefPart(root.transform, "Body", PrimitiveType.Capsule, Vector3.zero, new Vector3(.6f, .78f, .6f), outfit);
            AddChefPart(root.transform, "Head", PrimitiveType.Sphere, new Vector3(0, .95f, 0), Vector3.one * .5f, skin);
            AddChefPart(root.transform, "Hair", PrimitiveType.Sphere, new Vector3(0, 1.16f, -.03f), new Vector3(.54f, .26f, .54f), hair);
            return root;
        }

        GameObject AddCharacterBillboard(string objectName, string resourceName, Vector3 position, Vector2 size)
        {
            var root = new GameObject(objectName); root.transform.position = position;
            AddCharacterBillboard(root.transform, resourceName, Vector3.zero, size);
            return root;
        }

        GameObject AddCharacterBillboard(Transform parent, string resourceName, Vector3 localPosition, Vector2 size)
        {
            var texture = Resources.Load<Texture2D>(resourceName);
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad); quad.name = resourceName + " Chibi Art"; quad.transform.SetParent(parent, false); quad.transform.localPosition = localPosition; quad.transform.localScale = new Vector3(size.x, size.y, 1);
            var collider = quad.GetComponent<Collider>(); if (collider != null) Destroy(collider);
            var material = new Material(Shader.Find("Unlit/Transparent") ?? Shader.Find("Sprites/Default")); material.mainTexture = texture; material.color = Color.white; quad.GetComponent<Renderer>().material = material;
            quad.AddComponent<CameraBillboard>();
            return quad;
        }

        public GameObject CreateCustomerBillboard(Transform parent, string resourceName, int sliceIndex)
        {
            var root = AddCharacterBillboard("Window Customer", resourceName, parent.position + new Vector3(.85f, 1.45f, 0), new Vector2(.95f, 2.55f));
            var quad = root.GetComponentInChildren<Renderer>().gameObject;
            var filter = quad.GetComponent<MeshFilter>();
            var slicedMesh = Instantiate(filter.sharedMesh); slicedMesh.name = resourceName + " Customer Slice " + sliceIndex;
            var uv = slicedMesh.uv;
            for (int i = 0; i < uv.Length; i++) uv[i].x = (uv[i].x + sliceIndex) / 8f;
            slicedMesh.uv = uv; filter.mesh = slicedMesh;
            var material = quad.GetComponent<Renderer>().material; material.mainTextureScale = Vector2.one; material.mainTextureOffset = Vector2.zero;
            root.AddComponent<CustomerReactionMotion>();
            return root;
        }

        void CreateWorldLabel(string labelText, Vector3 position, Quaternion rotation, float size, Color color)
        {
            var go = new GameObject(labelText); go.transform.SetPositionAndRotation(position, rotation);
            var label = go.AddComponent<TextMesh>(); label.text = labelText; label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center; label.fontSize = 64; label.characterSize = size; label.fontStyle = FontStyle.Bold; label.color = color;
            go.AddComponent<CameraBillboard>();
        }

        T AddStation<T>(string stationName, Vector3 pos, Vector3 scale, Color color) where T : Interactable
        {
            var go = CreatePrimitive(stationName, PrimitiveType.Cube, pos, scale, color); var station = go.AddComponent<T>(); Register(station);
            var labelObject = new GameObject("Label"); labelObject.transform.SetParent(go.transform); labelObject.transform.localPosition = new Vector3(0, .7f, 0); labelObject.transform.rotation = Quaternion.Euler(68, 0, 0);
            var label = labelObject.AddComponent<TextMesh>(); label.text = stationName.ToUpperInvariant(); label.anchor = TextAnchor.MiddleCenter; label.alignment = TextAlignment.Center; label.fontSize = 46; label.characterSize = .055f; label.fontStyle = FontStyle.Bold; label.color = new Color(.96f, .98f, 1f);
            return station;
        }
        GameObject CreatePrimitive(string objectName, PrimitiveType type, Vector3 pos, Vector3 scale, Color color)
        { var go = GameObject.CreatePrimitive(type); go.name = objectName; go.transform.position = pos; go.transform.localScale = scale; var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); mat.color = color; go.GetComponent<Renderer>().material = mat; return go; }

        void InitStyles()
        {
            if (body != null) return;
            title = new GUIStyle(GUI.skin.label) { fontSize = 34, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            heading = new GUIStyle(GUI.skin.label) { fontSize = 21, fontStyle = FontStyle.Bold, normal = { textColor = new Color(1f, .78f, .2f) } };
            body = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true, normal = { textColor = new Color(.92f, .94f, .98f) } };
            centered = new GUIStyle(body) { alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(body) { fontSize = 14 };
            button = new GUIStyle(GUI.skin.button) { fontSize = 19, fontStyle = FontStyle.Bold, fixedHeight = 46 };
        }

        void OnGUI()
        {
            Matrix4x4 previous = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(HudScale, HudScale, 1f));
            try { DrawInterface(); }
            finally { GUI.matrix = previous; }
        }

        void DrawInterface()
        {
            InitStyles();
            if (Phase == GamePhase.Instructions)
            {
                string instructions = firstSession
                    ? "WELCOME, CHEF!\n\nDETECTED: " + SchemeDisplayName().ToUpperInvariant() + "\n" + ActiveControlSummary() + "\n\nVEGETABLES → chop for 2 seconds\nMEAT → cook for 6 seconds in either stove slot\nCHEESE → ready immediately\n\nMatch each window's order. Faster deliveries score more points.\nThe layout switches automatically when you use another device."
                    : "DETECTED: " + SchemeDisplayName().ToUpperInvariant() + "\n" + ActiveControlSummary() + "\n\nPrepare ingredients, match the four orders, and beat your high score.";
                DrawModal(firstSession ? "YOUR FIRST SHIFT" : "YES CHEF!", instructions, "START SHIFT", Begin); return;
            }
            DrawHUD(); DrawOrders(); DrawInteraction(); if (ActiveControlScheme == ControlScheme.Touch) DrawTouchControls();
            if (Phase == GamePhase.Paused) DrawModal("PAUSED", practice ? "Practice has no time limit and does not save a high score." : "The kitchen is waiting.", "RESUME", Resume);
            else if (Phase == GamePhase.GameOver) DrawModal(newHighScore ? "NEW HIGH SCORE!" : "SHIFT COMPLETE", "FINAL SCORE   " + Score + "\nORDERS SERVED   " + OrdersServed + "\nBEST COMBO   x" + peakCombo + "\nHIGH SCORE   " + PlayerPrefs.GetInt(HighScoreKey, 0) + "\n\n" + (newHighScore ? "Outstanding service, Chef!" : "The kitchen is ready for another shift."), "PLAY AGAIN", Begin);
        }

        void DrawHUD()
        {
            int secondsLeft = Mathf.CeilToInt(Remaining);
            GUI.Box(new Rect(16, 14, 310, 104), GUIContent.none); GUI.Label(new Rect(30, 22, 280, 30), practice ? "PRACTICE  /  NO TIMER" : "TIME  " + (secondsLeft / 60) + ":" + (secondsLeft % 60).ToString("00"), heading);
            var scoreStyle = new GUIStyle(body) { fontSize = scorePulse > 0 ? 22 : 17, fontStyle = scorePulse > 0 ? FontStyle.Bold : FontStyle.Normal };
            scoreStyle.normal.textColor = scorePulse > 0 ? new Color(1f, .84f, .2f) : body.normal.textColor;
            GUI.Label(new Rect(30, 52, 280, 28), practice ? "Orders practiced: " + OrdersServed : "Score  " + Score + "     Best  " + PlayerPrefs.GetInt(HighScoreKey, 0), scoreStyle);
            GUI.Label(new Rect(30, 80, 280, 25), "Holding: " + (Held == null ? "Nothing" : Held.DisplayName), body);
            if (combo > 0)
            {
                GUI.color = new Color(1f, .5f, .85f); GUI.Label(new Rect(335, 16, 230, 30), "COMBO x" + combo + "   " + comboWindow.ToString("0.0") + "s", heading);
                GUI.DrawTexture(new Rect(337, 48, 210 * Mathf.Clamp01(comboWindow / 12f), 6), Texture2D.whiteTexture); GUI.color = Color.white;
            }
            if (GUI.Button(new Rect(ViewWidth - 116, 18, 100, 38), Phase == GamePhase.Paused ? "Resume" : "Pause")) { if (Phase == GamePhase.Playing) Pause(); else if (Phase == GamePhase.Paused) Resume(); }
            bool oldEnabled = GUI.enabled; GUI.enabled = SpeedSupportReady;
            string supportText = speedSupportCooldown > 0 ? "Rush " + Mathf.CeilToInt(speedSupportCooldown) + "s" : SpeedSupportReady ? "RUSH HELP!" : "Rush locked";
            if (GUI.Button(new Rect(ViewWidth - 146, 108, 130, 42), supportText)) ActivateSpeedSupport();
            GUI.enabled = oldEnabled;
            if (Time.unscaledTime < schemeNoticeUntil) GUI.Label(new Rect(ViewWidth - 240, 158, 224, 28), "Controls: " + SchemeDisplayName(), centered);
        }

        void DrawOrders()
        {
            float width = Mathf.Min(245, (ViewWidth - 40) / 4f - 8); float start = (ViewWidth - (width * 4 + 24)) / 2f;
            for (int i = 0; i < Orders.Length; i++)
            {
                var o = Orders[i]; Rect rect = new Rect(start + i * (width + 8), ViewHeight - 172, width, 154); GUI.Box(rect, GUIContent.none);
                GUI.Label(new Rect(rect.x + 10, rect.y + 6, width - 20, 24), "WINDOW " + (i + 1), heading);
                if (!o.Active) { GUI.Label(new Rect(rect.x + 10, rect.y + 45, width - 20, 45), "Next order in " + Mathf.CeilToInt(o.RespawnIn) + "s", centered); }
                else
                {
                    GUI.Label(new Rect(rect.x + 10, rect.y + 33, width - 20, 22), o.CustomerName + "  •  " + Mathf.FloorToInt(o.OpenFor) + "s", small);
                    for (int j = 0; j < o.Required.Count; j++) { GUI.color = o.Delivered[j] ? new Color(.35f, 1f, .45f) : Color.white; GUI.Label(new Rect(rect.x + 10, rect.y + 56 + j * 23, width - 20, 22), (o.Delivered[j] ? "✓ " : "○ ") + o.Required[j], small); }
                    GUI.color = Color.white;
                    GUI.color = new Color(1f, .82f, .3f); GUI.Label(new Rect(rect.x + 10, rect.y + 126, width - 20, 20), "Speed bonus: +" + o.TimeBonus + "  •  Min reward: +5", small); GUI.color = Color.white;
                }
                if (o.AwardVisibleFor > 0) { GUI.color = o.LastAward >= 0 ? Color.green : new Color(1, .3f, .3f); GUI.Label(new Rect(rect.x + width - 75, rect.y + 8, 65, 28), (o.LastAward >= 0 ? "+" : "") + o.LastAward, heading); GUI.color = Color.white; }
            }
        }

        void DrawInteraction()
        {
            if (Phase != GamePhase.Playing) return; var nearest = Closest(player.transform.position, InteractionRadius);
            if (nearest != null) GUI.Label(new Rect(ViewWidth / 2 - 240, ViewHeight - 212, 480, 34), FormatPrompt(nearest.Prompt(this)), centered);
            if (player.StatusText != null) GUI.Label(new Rect(ViewWidth / 2 - 260, 128, 520, 32), player.StatusText, centered);
            GUI.Box(new Rect(ViewWidth / 2 - 260, 15, 520, 70), GUIContent.none);
            GUI.Label(new Rect(ViewWidth / 2 - 245, 20, 490, 24), "CURRENT HINT", heading);
            Color hintColor = dynamicHint.StartsWith("URGENT") ? new Color(1f, .42f, .32f) : dynamicHint.StartsWith("READY") ? new Color(.4f, 1f, .55f) : dynamicHint.StartsWith("KITCHEN RUSH") ? new Color(.45f, .82f, 1f) : Color.white;
            hintColor.a = hintAlpha; GUI.color = hintColor; GUI.Label(new Rect(ViewWidth / 2 - 245, 44, 490, 32), FormatPrompt(dynamicHint), centered); GUI.color = Color.white;
        }

        string FormatPrompt(string text)
        {
            if (ActiveControlScheme == ControlScheme.Touch) return text.Replace("Press E", "Tap USE").Replace("press E", "tap USE").Replace("1, 2, or 3", "the VEG, CHEESE, or MEAT button").Replace("Press 1 Veg, 2 Cheese, or 3 Meat", "Tap VEG, CHEESE, or MEAT");
            return ActiveControlScheme == ControlScheme.Gamepad ? text.Replace("Press E", "A / Cross").Replace("press E", "press A / Cross").Replace("1, 2, or 3", "X, Y, or B").Replace("Press 1 Veg, 2 Cheese, or 3 Meat", "X Veg • Y Cheese • B Meat") : text;
        }

        string SchemeDisplayName() => ActiveControlScheme == ControlScheme.Touch ? "Touch" : ActiveControlScheme == ControlScheme.Gamepad ? "Gamepad" : "Keyboard & Mouse";
        string ActiveControlSummary()
        {
            if (ActiveControlScheme == ControlScheme.Touch) return "D-pad move  •  RUN sprint  •  USE interact\nIngredient buttons appear beside the fridge  •  RUSH HELP and Pause stay on screen";
            if (ActiveControlScheme == ControlScheme.Gamepad) return "Left Stick move  •  LB/L1 sprint  •  A/Cross interact\nX/Square veg  •  Y/Triangle cheese  •  B/Circle meat  •  RB/R1 rush  •  Menu pause";
            return "WASD / Arrows move  •  Shift sprint  •  E interact\n1 vegetables  •  2 cheese  •  3 meat  •  R rush  •  Esc pause";
        }

        void UpdateDynamicHint()
        {
            string wanted = BuildDynamicHint();
            if (wanted != dynamicHint) { dynamicHint = wanted; hintAlpha = .15f; }
            hintAlpha = Mathf.MoveTowards(hintAlpha, 1f, Time.unscaledDeltaTime * 3.5f);
        }

        string BuildDynamicHint()
        {
            var nearest = Closest(player.transform.position, InteractionRadius);
            if (nearest != null) return nearest.Prompt(this);
            if (Held != null)
            {
                if (!Held.Ready && Held.Type == IngredientType.Vegetable) return "PREP STEP  •  Take raw vegetables to the green chopping table and press E.";
                if (!Held.Ready && Held.Type == IngredientType.Meat) return "PREP STEP  •  Put raw meat in either stove slot. You can leave while it cooks.";
                for (int i = 0; i < Orders.Length; i++) if (Orders[i].Active) for (int j = 0; j < Orders[i].Required.Count; j++)
                    if (!Orders[i].Delivered[j] && Orders[i].Required[j] == Held.Type) return "DELIVERY  •  Window " + (i + 1) + " needs your " + Held.DisplayName + ".";
                return "NO MATCH  •  No active order needs this. Use the trash or save it in hand.";
            }
            var table = FindFirstObjectByType<ChopStation>(); if (table != null && table.ReadyToCollect) return "READY  •  Chopped vegetables are waiting on the table.";
            var stove = FindFirstObjectByType<StoveStation>(); if (stove != null && stove.ReadyToCollect) return "READY  •  Cooked meat is waiting on the stove.";
            if (SpeedSupportReady) return "KITCHEN RUSH  •  Press R / RB or tap RUSH HELP to call Flashy Flash and Sonic.";
            float oldest = 0; int urgent = -1; for (int i = 0; i < Orders.Length; i++) if (Orders[i].Active && Orders[i].OpenFor > oldest) { oldest = Orders[i].OpenFor; urgent = i; }
            if (oldest > 32f) return "URGENT  •  Window " + (urgent + 1) + " has waited " + Mathf.FloorToInt(oldest) + " seconds. Prioritize it!";
            return "SUPPLY RUN  •  Go to the blue refrigerator and choose the next needed ingredient.";
        }

        internal static void ReadTouchMovement(out Vector2 move, out bool sprint)
        {
            move = Vector2.zero; sprint = false;
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) continue;
                Vector2 point = TouchPoint(touch);
                if (RunButton.Contains(point)) sprint = true;
                for (int j = 0; j < DirectionButtons.Length; j++)
                    if (DirectionRect(j).Contains(point)) move += Directions[j];
            }
            move = Vector2.ClampMagnitude(move, 1f);
        }

        static Vector2 TouchPoint(Touch touch) => new Vector2(touch.position.x, Screen.height - touch.position.y) / HudScale;
        static Rect DirectionRect(int index)
        {
            Rect result = DirectionButtons[index];
            result.y += TouchY;
            return result;
        }
        void HandleTouchActions()
        {
            for (int i = 0; i < Input.touchCount; i++)
            {
                Touch touch = Input.GetTouch(i);
                if (touch.phase != TouchPhase.Began) continue;
                Vector2 point = TouchPoint(touch);
                if (UseButton.Contains(point)) { player.UseNearest(); continue; }
                if (!(Closest(player.transform.position, InteractionRadius) is FridgeStation) || Held != null) continue;
                for (int j = 0; j < 3; j++)
                    if (IngredientButton(j).Contains(point)) { TryTakeFromFridge((IngredientType)j); break; }
            }
        }
        void DrawTouchControls()
        {
            if (Phase != GamePhase.Playing) return;
            bool hasFingers = Input.touchCount > 0;
            Vector2 move = Vector2.zero;
            for (int i = 0; i < DirectionButtons.Length; i++)
                if (GUI.RepeatButton(DirectionRect(i), DirectionLabels[i])) move += Directions[i];
            player.MobileMove = hasFingers ? Vector2.zero : move.normalized;
            player.MobileSprint = GUI.RepeatButton(RunButton, "RUN") && !hasFingers;
            if (GUI.Button(UseButton, "USE") && !hasFingers) player.UseNearest();
            if (Closest(player.transform.position, InteractionRadius) is FridgeStation && Held == null)
            {
                if (GUI.Button(IngredientButton(0), "VEG") && !hasFingers) TryTakeFromFridge(IngredientType.Vegetable);
                if (GUI.Button(IngredientButton(1), "CHEESE") && !hasFingers) TryTakeFromFridge(IngredientType.Cheese);
                if (GUI.Button(IngredientButton(2), "MEAT") && !hasFingers) TryTakeFromFridge(IngredientType.Meat);
            }
        }

        void DrawModal(string modalTitle, string text, string action, Action callback)
        {
            bool titleScreen = Phase == GamePhase.Instructions && splashTexture != null;
            if (titleScreen) DrawCoverTexture(splashTexture);
            GUI.color = titleScreen ? new Color(1, 1, 1, .62f) : Color.white; GUI.DrawTexture(new Rect(0, 0, ViewWidth, ViewHeight), panelTexture); GUI.color = Color.white;
            float w = Mathf.Min(720, ViewWidth - 32); float h = Mathf.Min(firstSession && Phase == GamePhase.Instructions ? 540 : 410, ViewHeight - 32);
            float x = titleScreen && ViewWidth > 1100 ? Mathf.Max(28, ViewWidth * .06f) : (ViewWidth - w) / 2; Rect r = new Rect(x, (ViewHeight - h) / 2, w, h); GUI.Box(r, GUIContent.none);
            GUI.color = new Color(1f, .78f, .2f); GUI.DrawTexture(new Rect(r.x, r.y, w, 6), Texture2D.whiteTexture); GUI.color = Color.white;
            GUI.Label(new Rect(r.x + 25, r.y + 26, w - 50, 52), modalTitle, title);
            GUI.Label(new Rect(r.x + 45, r.y + 88, w - 90, h - 175), text, centered);
            if (GUI.Button(new Rect(r.x + w / 2 - 120, r.y + h - 68, 240, 46), action, button)) callback();
            if (Phase == GamePhase.Instructions)
            {
                if (GUI.Button(new Rect(r.x + w / 2 + 130, r.y + h - 68, 172, 46), "PRACTICE")) BeginPractice();
#if !UNITY_WEBGL || UNITY_EDITOR
                if (GUI.Button(new Rect(r.x + 20, r.y + h - 62, 95, 36), "QUIT")) QuitGame();
#endif
            }
            else if (GUI.Button(new Rect(r.x + 20, r.y + h - 68, 145, 46), "MAIN MENU")) ReturnToMenu();
        }

        void DrawCoverTexture(Texture2D texture)
        {
            float screenAspect = (float)ViewWidth / Mathf.Max(1, ViewHeight); float imageAspect = (float)texture.width / texture.height;
            Rect rect = imageAspect > screenAspect ? new Rect((ViewWidth - ViewHeight * imageAspect) * .5f, 0, ViewHeight * imageAspect, ViewHeight) : new Rect(0, (ViewHeight - ViewWidth / imageAspect) * .5f, ViewWidth, ViewWidth / imageAspect);
            GUI.DrawTexture(rect, texture, ScaleMode.StretchToFill);
        }
    }

    public sealed class PlayerController : MonoBehaviour
    {
        public float Speed = 5.4f;
        public Vector2 MobileMove;
        public bool MobileSprint;
        public string StatusText => statusUntil > Time.unscaledTime ? status : null;
        CharacterController controller; GameObject heldVisual; string status; float statusUntil; Vector3 smoothVelocity; Vector3 movement;
        void Awake()
        {
            var oldCollider = GetComponent<Collider>(); if (oldCollider != null) Destroy(oldCollider); controller = gameObject.AddComponent<CharacterController>(); controller.height = 2; controller.radius = .45f;
            var trail = gameObject.AddComponent<TrailRenderer>(); trail.time = .22f; trail.startWidth = .32f; trail.endWidth = 0; trail.startColor = new Color(1f, .25f, .62f, .6f); trail.endColor = new Color(1f, .7f, .2f, 0); trail.minVertexDistance = .08f; var shader = Shader.Find("Sprites/Default"); if (shader != null) trail.material = new Material(shader);
        }
        void Update()
        {
            var game = YesChefGame.Instance; if (game == null || game.Phase != GamePhase.Playing || controller == null) return;
            YesChefGame.ReadTouchMovement(out Vector2 touchMove, out bool touchSprint);
            Vector2 virtualMove = Input.touchCount > 0 ? touchMove : MobileMove;
            Vector3 input = new Vector3(Input.GetAxisRaw("Horizontal") + virtualMove.x, 0, Input.GetAxisRaw("Vertical") + virtualMove.y); input = Vector3.ClampMagnitude(input, 1f);
            bool sprinting = Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) || Input.GetKey(KeyCode.JoystickButton4) || MobileSprint || touchSprint;
            float activeSpeed = Speed * (sprinting ? 1.38f : 1f);
            movement = Vector3.SmoothDamp(movement, input * activeSpeed, ref smoothVelocity, input.sqrMagnitude > .01f ? .07f : .1f, activeSpeed * 4f, Time.deltaTime); controller.SimpleMove(movement);
            if (input.sqrMagnitude > .08f) transform.forward = Vector3.Slerp(transform.forward, input.normalized, Time.deltaTime * 14);
            if (heldVisual != null) heldVisual.transform.localPosition = new Vector3(0, .9f + Mathf.Sin(Time.time * 6f) * .08f, .75f);
            if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.JoystickButton0)) UseNearest();
        }
        public void UseNearest() { var game = YesChefGame.Instance; if (game == null || game.Phase != GamePhase.Playing) return; var target = game.Closest(transform.position, YesChefGame.InteractionRadius); if (target != null) target.Interact(this, game); else Notify("Move closer to a station or character"); }
        public void Notify(string message) { status = message; statusUntil = Time.unscaledTime + 2.6f; }
        public void ResetPlayer() { controller.enabled = false; transform.position = new Vector3(0, 1.1f, -2.5f); movement = smoothVelocity = Vector3.zero; MobileMove = Vector2.zero; MobileSprint = false; controller.enabled = true; }
        public void SetHeldVisual(Ingredient ingredient)
        {
            if (heldVisual != null) Destroy(heldVisual); if (ingredient == null) return;
            heldVisual = GameObject.CreatePrimitive(ingredient.Type == IngredientType.Cheese ? PrimitiveType.Cube : PrimitiveType.Sphere); heldVisual.name = "Held " + ingredient.DisplayName; heldVisual.transform.SetParent(transform); heldVisual.transform.localPosition = new Vector3(0, .9f, .75f); heldVisual.transform.localScale = Vector3.one * .42f; Destroy(heldVisual.GetComponent<Collider>()); var mat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")); mat.color = ingredient.Color; heldVisual.GetComponent<Renderer>().material = mat;
        }
    }

    public sealed class CameraBillboard : MonoBehaviour
    {
        Camera target;
        Vector3 baseScale;
        float phase;
        void Awake() { target = Camera.main; baseScale = transform.localScale; phase = UnityEngine.Random.value * 6f; }
        void LateUpdate()
        {
            if (target == null) target = Camera.main;
            if (target != null) transform.rotation = Quaternion.LookRotation(transform.position - target.transform.position, target.transform.up);
            float bob = 1f + Mathf.Sin(Time.unscaledTime * 2.4f + phase) * .012f;
            transform.localScale = baseScale * bob;
        }
    }

    public sealed class ChibiActorMotion : MonoBehaviour
    {
        public float Amplitude = .08f;
        public bool Fast;
        Vector3 origin;
        float phase;
        void Awake() { origin = transform.position; phase = UnityEngine.Random.value * 6f; }
        void Update()
        {
            float speed = Fast ? 8f : 2.2f;
            Vector3 target = origin + Vector3.up * (Mathf.Sin(Time.unscaledTime * speed + phase) * Amplitude);
            if (Fast) target.x += Mathf.Sin(Time.unscaledTime * 11f) * .7f;
            transform.position = Vector3.Lerp(transform.position, target, Time.unscaledDeltaTime * 10f);
        }
    }

    public sealed class CustomerReactionMotion : MonoBehaviour
    {
        Vector3 origin;
        Vector3 baseScale;
        float reaction;
        bool celebration;
        void Awake() { origin = transform.position; baseScale = transform.localScale; }
        public void React(bool completed) { reaction = completed ? 1.3f : .65f; celebration = completed; }
        void Update()
        {
            float idle = Mathf.Sin(Time.unscaledTime * 2.1f + origin.z) * .035f;
            float bounce = reaction > 0 ? Mathf.Abs(Mathf.Sin(reaction * 18f)) * (celebration ? .32f : .16f) : 0;
            transform.position = origin + Vector3.up * (idle + bounce);
            transform.localScale = Vector3.Lerp(transform.localScale, baseScale * (reaction > 0 ? 1.08f : 1f), Time.unscaledDeltaTime * 12f);
            reaction = Mathf.Max(0, reaction - Time.unscaledDeltaTime);
        }
    }

    public abstract class Interactable : MonoBehaviour
    {
        Vector3 baseScale;
        Renderer stationRenderer;
        Color baseColor;
        bool highlighted;
        protected virtual void Awake() { baseScale = transform.localScale; stationRenderer = GetComponent<Renderer>(); if (stationRenderer != null) baseColor = stationRenderer.material.color; }
        protected virtual void Update()
        {
            float pulse = highlighted ? 1.035f + Mathf.Sin(Time.unscaledTime * 8f) * .018f : 1f;
            transform.localScale = Vector3.Lerp(transform.localScale, baseScale * pulse, Time.unscaledDeltaTime * 12f);
            if (stationRenderer != null) stationRenderer.material.color = Color.Lerp(stationRenderer.material.color, highlighted ? Color.Lerp(baseColor, Color.white, .3f) : baseColor, Time.unscaledDeltaTime * 10f);
        }
        public void SetHighlighted(bool value) { highlighted = value; }
        public abstract string Prompt(YesChefGame game);
        public abstract void Interact(PlayerController player, YesChefGame game);
        public virtual void ResetStation() { }
    }

    public sealed class ChibiNpc : Interactable
    {
        public string CharacterName;
        public string Dialogue;
        public NpcGift Gift;
        float cooldown;
        public override string Prompt(YesChefGame game) => CharacterName + (cooldown > 0 ? "  •  Resting " + Mathf.CeilToInt(cooldown) + "s" : "  •  Press E to talk");
        protected override void Update() { base.Update(); if (YesChefGame.Instance != null && YesChefGame.Instance.Phase == GamePhase.Playing) cooldown = Mathf.Max(0, cooldown - Time.deltaTime); }
        public override void Interact(PlayerController player, YesChefGame game)
        {
            if (cooldown > 0) { player.Notify(CharacterName + ": " + Dialogue); return; }
            bool helped = Gift == NpcGift.Cheese ? game.TryGiveIngredient(IngredientType.Cheese)
                : Gift == NpcGift.PrepareAny ? game.TryInstantPrepare()
                : Gift == NpcGift.PrepareVegetable ? game.TryInstantPrepare(IngredientType.Vegetable)
                : false;
            if (helped) { cooldown = 18f; if (Gift == NpcGift.PrepareAny) game.PlayPsychicEffect(); player.Notify(CharacterName + " helped! " + Dialogue); }
            else player.Notify(CharacterName + ": " + Dialogue);
        }
        public override void ResetStation() { cooldown = 0; }
    }

    public sealed class FridgeStation : Interactable
    {
        public override string Prompt(YesChefGame game) => game.Held == null ? "REFRIGERATOR  •  Press 1 Veg, 2 Cheese, or 3 Meat" : "REFRIGERATOR  •  Your hands are full";
        public override void Interact(PlayerController player, YesChefGame game) { player.Notify("Choose an ingredient with 1, 2, or 3"); }
        protected override void Update()
        {
            base.Update();
            var game = YesChefGame.Instance; var chef = FindFirstObjectByType<PlayerController>(); if (game == null || chef == null || game.Phase != GamePhase.Playing || game.Held != null || Vector3.Distance(transform.position, chef.transform.position) > YesChefGame.InteractionRadius) return;
            if (Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.JoystickButton2)) game.SetHeld(new Ingredient(IngredientType.Vegetable));
            else if (Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.JoystickButton3)) game.SetHeld(new Ingredient(IngredientType.Cheese));
            else if (Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.JoystickButton1)) game.SetHeld(new Ingredient(IngredientType.Meat));
        }
    }

    public sealed class ChopStation : Interactable
    {
        Ingredient item; float remaining;
        public bool ReadyToCollect => item != null && remaining <= 0;
        public override string Prompt(YesChefGame game) => item != null ? (remaining > 0 ? "CHOPPING  •  " + remaining.ToString("0.0") + "s" : "TABLE  •  Press E to collect chopped vegetables") : "TABLE  •  Press E to place raw vegetables";
        public override void Interact(PlayerController player, YesChefGame game)
        {
            if (item != null && remaining <= 0 && game.Held == null) { game.SetHeld(item); item = null; player.Notify("Collected chopped vegetables"); }
            else if (item == null && game.Held != null && game.Held.Type == IngredientType.Vegetable && !game.Held.Ready) { item = game.Held; game.SetHeld(null); remaining = 2f; player.Notify("Chopping started"); }
            else player.Notify("Table needs one raw vegetable and empty hands to collect");
        }
        protected override void Update() { base.Update(); if (YesChefGame.Instance != null && YesChefGame.Instance.Phase == GamePhase.Playing && remaining > 0) { remaining -= Time.deltaTime; if (remaining <= 0) { remaining = 0; item.State = IngredientState.Prepared; } } }
        public override void ResetStation() { item = null; remaining = 0; }
    }

    public sealed class StoveStation : Interactable
    {
        readonly Ingredient[] slots = new Ingredient[2]; readonly float[] remaining = new float[2];
        public bool ReadyToCollect => (slots[0] != null && remaining[0] <= 0) || (slots[1] != null && remaining[1] <= 0);
        public override string Prompt(YesChefGame game)
        {
            string a = slots[0] == null ? "empty" : remaining[0] > 0 ? remaining[0].ToString("0.0") + "s" : "ready"; string b = slots[1] == null ? "empty" : remaining[1] > 0 ? remaining[1].ToString("0.0") + "s" : "ready";
            return "STOVE  •  Press E  [ Slot 1: " + a + " | Slot 2: " + b + " ]";
        }
        public override void Interact(PlayerController player, YesChefGame game)
        {
            if (game.Held == null) { for (int i = 0; i < 2; i++) if (slots[i] != null && remaining[i] <= 0) { game.SetHeld(slots[i]); slots[i] = null; player.Notify("Collected cooked meat"); return; } player.Notify("No cooked meat is ready"); return; }
            if (game.Held.Type != IngredientType.Meat || game.Held.Ready) { player.Notify("Only raw meat can go on the stove"); return; }
            for (int i = 0; i < 2; i++) if (slots[i] == null) { slots[i] = game.Held; game.SetHeld(null); remaining[i] = 6f; player.Notify("Cooking in slot " + (i + 1)); return; }
            player.Notify("Both stove slots are occupied");
        }
        protected override void Update() { base.Update(); if (YesChefGame.Instance == null || YesChefGame.Instance.Phase != GamePhase.Playing) return; for (int i = 0; i < 2; i++) if (slots[i] != null && remaining[i] > 0) { remaining[i] -= Time.deltaTime; if (remaining[i] <= 0) { remaining[i] = 0; slots[i].State = IngredientState.Prepared; } } }
        public override void ResetStation() { for (int i = 0; i < 2; i++) { slots[i] = null; remaining[i] = 0; } }
    }

    public sealed class TrashStation : Interactable
    {
        public override string Prompt(YesChefGame game) => game.Held == null ? "TRASH  •  Nothing to discard" : "TRASH  •  Press E to discard " + game.Held.DisplayName;
        public override void Interact(PlayerController player, YesChefGame game) { if (game.ClearHeld()) player.Notify("Ingredient discarded"); else player.Notify("Your hands are empty"); }
    }

    public sealed class CustomerWindow : Interactable
    {
        public int Index;
        GameObject customerVisual;
        CustomerReactionMotion reaction;
        public void SetCustomer(string customerName, string atlas, int slice)
        {
            if (customerVisual != null) Destroy(customerVisual);
            customerVisual = YesChefGame.Instance.CreateCustomerBillboard(transform, atlas, slice);
            customerVisual.name = customerName + " Customer";
            reaction = customerVisual.GetComponent<CustomerReactionMotion>();
        }
        public void ReactToSupport() { if (reaction != null) reaction.React(false); }
        public override string Prompt(YesChefGame game) => "WINDOW " + (Index + 1) + "  •  Press E to deliver";
        public override void Interact(PlayerController player, YesChefGame game)
        {
            if (game.Held == null) { player.Notify("You are not holding an ingredient"); return; }
            var order = game.Orders[Index]; if (!order.Active) { player.Notify("This window is waiting for its next order"); return; }
            if (!game.Held.Ready) { player.Notify("Prepare this ingredient first"); return; }
            if (!order.TryDeliver(game.Held)) { player.Notify("That ingredient is not needed here"); return; }
            game.SetHeld(null); bool completed = order.Complete; if (reaction != null) reaction.React(completed);
            if (completed)
            {
                int award = game.CompleteOrder(Index);
                string bonus = order.LastTimeBonus > 0 ? "  Speed +" + order.LastTimeBonus : ""; if (order.LastComboBonus > 0) bonus += "  Combo +" + order.LastComboBonus;
                player.Notify(order.CustomerName + ": Order complete!  +" + award + bonus);
            }
            else player.Notify(order.CustomerName + ": Thanks! That's one ingredient down.");
        }
    }
}

