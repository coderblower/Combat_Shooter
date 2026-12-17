using System.Collections.Generic;
using CombatStrike.Core;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.Weapons;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace CombatStrike.UI
{
    public class MatchHudController : MonoBehaviour
    {
        [Header("References")]
        public UiSpriteCatalog sprites;
        public RenderTexture minimapTexture;
        public CaptureTheFlagMatch match;
        public CombatActor localPlayer;

        private PlayerHealth _health;
        private FPSWeaponController _weapons;
        private PlayerInputReader _input;

        // HUD elements
        private GameObject _introBannerRoot;
        private GameObject _gameplayHudRoot;
        private Text _blueScoreText;
        private Text _redScoreText;
        private Text _timerText;
        private Text _objectiveText;
        private Image _healthBarFill;
        private Image _armorBarFill;
        private float _targetHealthFill = 1f;
        private float _targetArmorFill = 0.5f;
        private Text _killsCountText;
        private RectTransform _killsBadgeRt;
        private float _killsPopTimer;
        private Text _ammoText;
        private Text _grenadeCountText;
        private Text _respawnBannerText;
        private Image _slot1Icon;
        private Image _slot2Icon;
        private Text _slot1Num;
        private Text _slot2Num;
        private Image _damageFlashOverlay;
        private Image _hitmarkerImg;

        // Dynamic 4-line gap crosshair
        private GameObject _crosshairBarsRoot;
        private RectTransform _chTop, _chBottom, _chLeft, _chRight;

        // Kill & event feed
        private RectTransform _feedContainer;
        private readonly List<FeedItem> _feedItems = new List<FeedItem>();

        // Overlays
        private GameObject _scoreboardRoot;
        private Text _blueBoardRows;
        private Text _redBoardRows;
        private GameObject _pauseRoot;
        private Slider _sensSlider;
        private Text _sensValueText;
        private GameObject _endMatchRoot;
        private Text _endTitleText;
        private Text _endSummaryText;
        private Text _endBlueKillsText;
        private Text _endRedKillsText;
        private Text _endBlueFlagsText;
        private Text _endRedFlagsText;
        private Transform _endBlueRowsRoot;
        private Transform _endRedRowsRoot;

        private float _hitmarkerAlpha;
        private float _damageFlashAlpha;

        private class FeedItem
        {
            public GameObject go;
            public CanvasGroup cg;
            public float expireAt;
        }

        private void Start()
        {
            EnsureEventSystem();
            if (match == null) match = CaptureTheFlagMatch.Instance;
            if (localPlayer == null && match != null) localPlayer = match.localPlayer;

            if (localPlayer != null)
            {
                _health = localPlayer.GetComponent<PlayerHealth>();
                _weapons = localPlayer.GetComponent<FPSWeaponController>();
                _input = localPlayer.GetComponent<PlayerInputReader>();
            }

            BuildCanvasHierarchy();
            BindEvents();
            RefreshInitialState();
        }

        private void OnDestroy()
        {
            UnbindEvents();
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private void BuildCanvasHierarchy()
        {
            var canvasGo = new GameObject("Canvas_MatchHUD");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 20;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            Transform root = canvasGo.transform;

            // 1. Damage Red Vignette Flash
            _damageFlashOverlay = TacticalUiFactory.CreatePanel("DamageFlash", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.85f, 0.08f, 0.06f, 0f));
            _damageFlashOverlay.raycastTarget = false;

            // 2. Aerial Intro Flyover Banner ("Loading match" — matches frames 00:08-00:10!)
            _introBannerRoot = TacticalUiFactory.CreatePanel("IntroLoadingBox", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 14f), new Vector2(410f, 78f), new Color(0.03f, 0.03f, 0.04f, 0.92f)).gameObject;
            TacticalUiFactory.CreateText("LoadingMatchText", _introBannerRoot.transform, "Loading match", 24f, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, false);

            // 3. Main Gameplay HUD Root
            var hudRt = TacticalUiFactory.CreateRect("GameplayHUD", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _gameplayHudRoot = hudRt.gameObject;

            // 3a. Top-Left Circular Minimap + Pause "||" + "Tab" badge (matches 00:11-00:31!)
            var mmOuter = TacticalUiFactory.CreatePanel("MinimapRingBg", hudRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -20f), new Vector2(214f, 214f), new Color(0.10f, 0.12f, 0.14f, 0.82f), sprites != null ? sprites.circleMask : null);
            var mmMaskGo = TacticalUiFactory.CreatePanel("MinimapMask", mmOuter.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(202f, 202f), Color.white, sprites != null ? sprites.circleMask : null);
            var mask = mmMaskGo.gameObject.AddComponent<Mask>();
            mask.showMaskGraphic = false;

            var rawRt = TacticalUiFactory.CreateRect("MinimapRenderView", mmMaskGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var rawImg = rawRt.gameObject.AddComponent<RawImage>();
            rawImg.texture = minimapTexture;
            rawImg.raycastTarget = false;

            if (sprites != null && sprites.minimapPlayerCone != null)
            {
                var cone = TacticalUiFactory.CreatePanel("PlayerCone", mmOuter.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(72f, 72f), Color.white, sprites.minimapPlayerCone);
                cone.raycastTarget = false;
            }
            if (sprites != null && sprites.circleRing != null)
            {
                var ring = TacticalUiFactory.CreatePanel("RingBorder", mmOuter.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.75f, 0.78f, 0.82f, 0.55f), sprites.circleRing);
                ring.raycastTarget = false;
            }

            // Pause "||" & "Tab" next to minimap
            var pauseBtn = TacticalUiFactory.CreateButton("BtnPause", hudRt, "||", 22f, new Color(0.08f, 0.09f, 0.11f, 0.65f), Color.white, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(250f, -34f), new Vector2(42f, 42f), () => match?.SetPaused(true));
            var tabBadge = TacticalUiFactory.CreatePanel("TabBadge", hudRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(302f, -38f), new Vector2(54f, 34f), new Color(0.10f, 0.11f, 0.13f, 0.55f));
            TacticalUiFactory.CreateText("TabTxt", tabBadge.transform, "Tab", 18f, new Color(0.9f, 0.92f, 0.95f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, false);

            // 3b. Top-Center CTF Score & Timer Bar: [Blue Flag] 0   03:54   [Red Flag] 0
            var topBar = TacticalUiFactory.CreatePanel("TopScoreBar", hudRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(340f, 54f), new Color(0.06f, 0.07f, 0.09f, 0.72f));
            if (sprites != null && sprites.flagIcon != null)
            {
                var bf = TacticalUiFactory.CreatePanel("BlueFlagIcon", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-118f, 0f), new Vector2(28f, 28f), new Color(0.25f, 0.62f, 1f), sprites.flagIcon);
                bf.preserveAspect = true;
                var rf = TacticalUiFactory.CreatePanel("RedFlagIcon", topBar.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(88f, 0f), new Vector2(28f, 28f), new Color(0.95f, 0.25f, 0.22f), sprites.flagIcon);
                rf.preserveAspect = true;
            }
            _blueScoreText = TacticalUiFactory.CreateText("BlueScore", topBar.transform, "0", 25f, new Color(0.35f, 0.72f, 1f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-86f, 0f), new Vector2(44f, 40f));
            _timerText = TacticalUiFactory.CreateText("MatchTimer", topBar.transform, "04:00", 25f, new Color(0.92f, 0.94f, 0.96f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(110f, 40f), false);
            _redScoreText = TacticalUiFactory.CreateText("RedScore", topBar.transform, "0", 25f, new Color(0.96f, 0.30f, 0.26f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(118f, 0f), new Vector2(44f, 40f));

            // 3b-2. Top-Center Sleek Player Health & Armor Bars (replaces bottom numeric HP/Armor!)
            var topBarsFrame = TacticalUiFactory.CreatePanel("TopHealthBarFrame", hudRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -60f), new Vector2(340f, 34f), new Color(0.05f, 0.06f, 0.08f, 0.78f));
            topBarsFrame.raycastTarget = false;

            var hpBg = TacticalUiFactory.CreatePanel("HealthBarBg", topBarsFrame.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -5f), new Vector2(324f, 15f), new Color(0.16f, 0.17f, 0.20f, 0.92f));
            hpBg.raycastTarget = false;
            _healthBarFill = TacticalUiFactory.CreatePanel("HealthBarFill", hpBg.transform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.24f, 0.86f, 0.42f, 1f));
            _healthBarFill.type = Image.Type.Filled;
            _healthBarFill.fillMethod = Image.FillMethod.Horizontal;
            _healthBarFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _healthBarFill.fillAmount = 1f;
            _healthBarFill.raycastTarget = false;

            var armBg = TacticalUiFactory.CreatePanel("ArmorBarBg", topBarsFrame.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 4f), new Vector2(324f, 7f), new Color(0.14f, 0.16f, 0.20f, 0.90f));
            armBg.raycastTarget = false;
            _armorBarFill = TacticalUiFactory.CreatePanel("ArmorBarFill", armBg.transform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.36f, 0.74f, 0.98f, 0.96f));
            _armorBarFill.type = Image.Type.Filled;
            _armorBarFill.fillMethod = Image.FillMethod.Horizontal;
            _armorBarFill.fillOrigin = (int)Image.OriginHorizontal.Left;
            _armorBarFill.fillAmount = 0.5f;
            _armorBarFill.raycastTarget = false;

            // 3b-3. Real-Time Kill Counter Badge (Top-Right of TopScoreBar)
            var killsBadge = TacticalUiFactory.CreatePanel("KillsCounterBadge", hudRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(182f, 0f), new Vector2(156f, 54f), new Color(0.06f, 0.07f, 0.09f, 0.78f));
            killsBadge.raycastTarget = false;
            _killsBadgeRt = killsBadge.rectTransform;
            TacticalUiFactory.CreatePanel("KillsAccent", killsBadge.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(4f, 0f), new Color(0.96f, 0.64f, 0.16f, 1f)).raycastTarget = false;
            _killsCountText = TacticalUiFactory.CreateText("KillsText", killsBadge.transform, "KILLS  0", 22f, new Color(0.98f, 0.84f, 0.34f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(2f, 0f), Vector2.zero);

            // 3c. Mid-Left Event/Kill Feed + "CAPTURE THE FLAG" Objective Text (visible during Intro too!)
            _feedContainer = TacticalUiFactory.CreateRect("FeedContainer", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -260f), new Vector2(520f, 220f));
            var vlg = _feedContainer.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 4f;
            vlg.childAlignment = TextAnchor.UpperLeft;
            vlg.childControlHeight = true;
            vlg.childControlWidth = true;
            vlg.childForceExpandHeight = false;
            vlg.childForceExpandWidth = true;

            _objectiveText = TacticalUiFactory.CreateText("ObjectivePrompt", hudRt, "CAPTURE THE FLAG", 24f, new Color(0.92f, 0.94f, 0.96f, 0.92f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(22f, -460f), new Vector2(460f, 38f), false);

            // 3d. Center Dynamic 4-Line Crosshair + Hitmarker + Respawn Countdown
            var centerRt = TacticalUiFactory.CreateRect("CrosshairRoot", hudRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            var barsRt = TacticalUiFactory.CreateRect("CrosshairBars", centerRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _crosshairBarsRoot = barsRt.gameObject;
            _chTop = MakeCrosshairBar("CH_Top", barsRt, new Vector2(3f, 15f));
            _chBottom = MakeCrosshairBar("CH_Bottom", barsRt, new Vector2(3f, 15f));
            _chLeft = MakeCrosshairBar("CH_Left", barsRt, new Vector2(15f, 3f));
            _chRight = MakeCrosshairBar("CH_Right", barsRt, new Vector2(15f, 3f));

            _hitmarkerImg = TacticalUiFactory.CreatePanel("Hitmarker", centerRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(44f, 44f), new Color(1f, 1f, 1f, 0f), sprites != null ? sprites.hitmarkerSprite : null);
            _hitmarkerImg.raycastTarget = false;

            _respawnBannerText = TacticalUiFactory.CreateText("RespawnBanner", hudRt, "", 32f, new Color(1f, 0.80f, 0.32f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -95f), new Vector2(560f, 54f));

            // 3f. Bottom-Left "[G]" Grenade Widget
            var grenRoot = TacticalUiFactory.CreateRect("GrenadeHUD", hudRt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 22f), new Vector2(110f, 74f));
            TacticalUiFactory.CreateText("GKey", grenRoot, "G", 20f, new Color(0.85f, 0.88f, 0.90f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(2f, -2f), new Vector2(30f, 28f), false);
            if (sprites != null && sprites.grenadeIcon != null)
            {
                var gi = TacticalUiFactory.CreatePanel("GrenadeIcon", grenRoot, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(16f, 4f), new Vector2(42f, 42f), new Color(0.9f, 0.92f, 0.94f), sprites.grenadeIcon);
                gi.preserveAspect = true;
            }
            _grenadeCountText = TacticalUiFactory.CreateText("GrenadeCount", grenRoot, "2", 22f, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(64f, 8f), new Vector2(40f, 32f));

            // 3g. Bottom-Right Weapon Slots (1 / 2) & "30 | 90" Ammo Counter — matches 00:11-00:31!
            var ammoRoot = TacticalUiFactory.CreateRect("AmmoAndSlots", hudRt, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-26f, 20f), new Vector2(280f, 185f));
            _slot1Icon = TacticalUiFactory.CreatePanel("Slot1Icon", ammoRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -6f), new Vector2(106f, 44f), new Color(0.96f, 0.56f, 0.14f), sprites != null ? sprites.rifleIcon : null);
            _slot1Icon.preserveAspect = true;
            _slot1Num = TacticalUiFactory.CreateText("Slot1Num", ammoRoot, "1", 18f, new Color(0.96f, 0.56f, 0.14f), TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -2f), new Vector2(22f, 26f));

            _slot2Icon = TacticalUiFactory.CreatePanel("Slot2Icon", ammoRoot, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -60f), new Vector2(64f, 38f), Color.white, sprites != null ? sprites.pistolIcon : null);
            _slot2Icon.preserveAspect = true;
            _slot2Num = TacticalUiFactory.CreateText("Slot2Num", ammoRoot, "2", 18f, Color.white, TextAnchor.MiddleRight, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0f, -56f), new Vector2(22f, 26f));

            _ammoText = TacticalUiFactory.CreateText("AmmoText", ammoRoot, "30 <color=#999999>|</color> 90", 46f, new Color(0.96f, 0.60f, 0.18f), TextAnchor.MiddleRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(0f, 2f), new Vector2(280f, 64f), false);

            // 4. [Tab] Scoreboard Modal
            BuildScoreboardModal(root);

            // 5. [Esc] Pause Menu Modal
            BuildPauseModal(root);

            // 6. Match End Results Modal
            BuildEndMatchModal(root);
        }

        private static RectTransform MakeCrosshairBar(string name, Transform parent, Vector2 size)
        {
            // Dark outline + crisp white core
            var outer = TacticalUiFactory.CreatePanel(name, parent, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size + new Vector2(2f, 2f), new Color(0f, 0f, 0f, 0.72f));
            outer.raycastTarget = false;
            var inner = TacticalUiFactory.CreatePanel("Core", outer.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, size, new Color(0.96f, 0.98f, 1f, 0.92f));
            inner.raycastTarget = false;
            return outer.rectTransform;
        }

        private void BuildScoreboardModal(Transform root)
        {
            var panel = TacticalUiFactory.CreatePanel("ScoreboardPanel", root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(980f, 540f), new Color(0.06f, 0.08f, 0.11f, 0.92f));
            _scoreboardRoot = panel.gameObject;
            TacticalUiFactory.CreateText("Title", panel.transform, "CAPTURE THE FLAG — TACTICAL SCOREBOARD", 26f, new Color(0.95f, 0.78f, 0.25f), TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(0f, 40f));

            var blueCol = TacticalUiFactory.CreatePanel("BlueTeamBox", panel.transform, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(22f, -72f), new Vector2(-32f, -96f), new Color(0.10f, 0.20f, 0.34f, 0.65f));
            TacticalUiFactory.CreateText("BlueHdr", blueCol.transform, "BLUE TEAM (PLAYER                K / D / CAP)", 20f, new Color(0.42f, 0.80f, 1f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(-32f, 32f));
            _blueBoardRows = TacticalUiFactory.CreateText("BlueRows", blueCol.transform, "", 20f, Color.white, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0f, 1f), new Vector2(16f, -54f), new Vector2(-32f, -66f), false);
            _blueBoardRows.horizontalOverflow = HorizontalWrapMode.Wrap;

            var redCol = TacticalUiFactory.CreatePanel("RedTeamBox", panel.transform, new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(10f, -72f), new Vector2(-32f, -96f), new Color(0.32f, 0.11f, 0.11f, 0.65f));
            TacticalUiFactory.CreateText("RedHdr", redCol.transform, "RED TEAM (PLAYER                 K / D / CAP)", 20f, new Color(1f, 0.45f, 0.40f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(16f, -12f), new Vector2(-32f, 32f));
            _redBoardRows = TacticalUiFactory.CreateText("RedRows", redCol.transform, "", 20f, Color.white, TextAnchor.UpperLeft, Vector2.zero, Vector2.one, new Vector2(0f, 1f), new Vector2(16f, -54f), new Vector2(-32f, -66f), false);
            _redBoardRows.horizontalOverflow = HorizontalWrapMode.Wrap;

            _scoreboardRoot.SetActive(false);
        }

        private void BuildPauseModal(Transform root)
        {
            var overlay = TacticalUiFactory.CreatePanel("PauseOverlay", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.04f, 0.78f));
            _pauseRoot = overlay.gameObject;

            var box = TacticalUiFactory.CreatePanel("PauseBox", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 430f), new Color(0.11f, 0.13f, 0.16f, 0.96f));
            TacticalUiFactory.CreateText("PauseTitle", box.transform, "MATCH PAUSED", 32f, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(0f, 44f));

            _sensValueText = TacticalUiFactory.CreateText("SensLabel", box.transform, $"MOUSE SENSITIVITY: {PlayerProfile.Data.mouseSensitivity:F2}", 20f, new Color(0.82f, 0.86f, 0.90f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -95f), new Vector2(420f, 30f));

            // Simple clean sensitivity slider
            var sliderBg = TacticalUiFactory.CreatePanel("SensSliderBg", box.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -135f), new Vector2(360f, 22f), new Color(0.22f, 0.25f, 0.30f, 1f));
            var fillArea = TacticalUiFactory.CreateRect("FillArea", sliderBg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-8f, -6f));
            var fillImg = TacticalUiFactory.CreatePanel("Fill", fillArea, Vector2.zero, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.95f, 0.62f, 0.16f, 1f));
            _sensSlider = sliderBg.gameObject.AddComponent<Slider>();
            _sensSlider.fillRect = fillImg.rectTransform;
            _sensSlider.minValue = 0.04f;
            _sensSlider.maxValue = 0.50f;
            _sensSlider.value = PlayerProfile.Data.mouseSensitivity;
            _sensSlider.onValueChanged.AddListener(v =>
            {
                PlayerProfile.Data.mouseSensitivity = v;
                PlayerProfile.Save();
                _sensValueText.text = $"MOUSE SENSITIVITY: {v:F2}";
            });

            TacticalUiFactory.CreateButton("BtnResume", box.transform, "RESUME MATCH", 22f, new Color(0.18f, 0.62f, 0.28f), Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 175f), new Vector2(340f, 54f), () => match?.SetPaused(false));
            TacticalUiFactory.CreateButton("BtnRestart", box.transform, "RESTART MATCH", 22f, new Color(0.22f, 0.46f, 0.76f), Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 106f), new Vector2(340f, 54f), () => match?.RestartMatch());
            TacticalUiFactory.CreateButton("BtnLobby", box.transform, "EXIT TO MAIN LOBBY", 22f, new Color(0.68f, 0.22f, 0.20f), Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 38f), new Vector2(340f, 54f), () => match?.ReturnToMainMenu());

            _pauseRoot.SetActive(false);
        }

        private void BuildEndMatchModal(Transform root)
        {
            var overlay = TacticalUiFactory.CreatePanel("MatchEndOverlay", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.05f, 0.08f, 0.92f));
            _endMatchRoot = overlay.gameObject;

            var board = TacticalUiFactory.CreatePanel("EndLeaderboardBoard", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1460f, 760f), new Color(0.07f, 0.09f, 0.13f, 0.96f));

            // Top Banner (Left = Blue Total Kills, Center = VICTORY/DEFEAT/DRAW + Rewards, Right = Red Total Kills)
            var topBanner = TacticalUiFactory.CreatePanel("TopBanner", board.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 128f), new Color(0.05f, 0.07f, 0.10f, 0.98f));
            TacticalUiFactory.CreatePanel("BlueHeaderTint", topBanner.transform, new Vector2(0f, 0f), new Vector2(0.38f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.10f, 0.34f, 0.54f, 0.36f)).raycastTarget = false;
            TacticalUiFactory.CreatePanel("RedHeaderTint", topBanner.transform, new Vector2(0.62f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.58f, 0.14f, 0.12f, 0.36f)).raycastTarget = false;
            TacticalUiFactory.CreatePanel("BannerDivider", topBanner.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(0f, 2f), new Color(0.32f, 0.38f, 0.46f, 0.65f)).raycastTarget = false;

            _endBlueKillsText = TacticalUiFactory.CreateText("BlueTotalKills", topBanner.transform, "0", 54f, new Color(0.38f, 0.84f, 1f), TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(44f, 8f), new Vector2(180f, 68f));
            _endBlueFlagsText = TacticalUiFactory.CreateText("BlueFlagsSub", topBanner.transform, "BLUE TEAM  |  FLAGS: 0", 16f, new Color(0.62f, 0.86f, 0.98f), TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(44f, 12f), new Vector2(300f, 26f), false);

            _endTitleText = TacticalUiFactory.CreateText("EndTitle", topBanner.transform, "VICTORY!", 46f, new Color(0.98f, 0.80f, 0.22f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -14f), new Vector2(620f, 56f));
            _endSummaryText = TacticalUiFactory.CreateText("EndSummary", topBanner.transform, "", 18f, new Color(0.84f, 0.88f, 0.94f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(720f, 32f), false);

            _endRedKillsText = TacticalUiFactory.CreateText("RedTotalKills", topBanner.transform, "0", 54f, new Color(1f, 0.40f, 0.32f), TextAnchor.MiddleRight, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-44f, 8f), new Vector2(180f, 68f));
            _endRedFlagsText = TacticalUiFactory.CreateText("RedFlagsSub", topBanner.transform, "FLAGS: 0  |  RED TEAM", 16f, new Color(0.98f, 0.66f, 0.60f), TextAnchor.MiddleRight, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-44f, 12f), new Vector2(300f, 26f), false);

            // Side-by-Side Team Columns (Blue Left, Red Right)
            _endBlueRowsRoot = BuildEndTeamColumn(board.transform, "BlueColumn", true, new Vector2(0f, 0f), new Vector2(0.5f, 1f), new Vector2(22f, 96f), new Vector2(-10f, -142f));
            _endRedRowsRoot = BuildEndTeamColumn(board.transform, "RedColumn", false, new Vector2(0.5f, 0f), new Vector2(1f, 1f), new Vector2(10f, 96f), new Vector2(-22f, -142f));

            // Bottom Action Buttons
            TacticalUiFactory.CreateButton("BtnPlayAgain", board.transform, "PLAY AGAIN", 22f, new Color(0.95f, 0.74f, 0.10f), new Color(0.08f, 0.08f, 0.08f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-24f, 20f), new Vector2(240f, 56f), () => match?.RestartMatch());
            TacticalUiFactory.CreateButton("BtnReturnMenu", board.transform, "MAIN LOBBY", 22f, new Color(0.22f, 0.52f, 0.82f), Color.white, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-280f, 20f), new Vector2(240f, 56f), () => match?.ReturnToMainMenu());

            _endMatchRoot.SetActive(false);
        }

        private static Transform BuildEndTeamColumn(Transform parent, string name, bool isBlue, Vector2 anchorMin, Vector2 anchorMax, Vector2 offsetMin, Vector2 offsetMax)
        {
            var colBg = TacticalUiFactory.CreatePanel(name, parent, anchorMin, anchorMax, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, isBlue ? new Color(0.08f, 0.16f, 0.26f, 0.72f) : new Color(0.26f, 0.09f, 0.10f, 0.72f));
            var colRt = colBg.rectTransform;
            colRt.offsetMin = offsetMin;
            colRt.offsetMax = offsetMax;

            // Column Header Bar
            var hdr = TacticalUiFactory.CreatePanel("ColHeader", colRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 40f), isBlue ? new Color(0.11f, 0.24f, 0.38f, 0.92f) : new Color(0.38f, 0.12f, 0.13f, 0.92f));
            Color hdrCol = isBlue ? new Color(0.62f, 0.88f, 1f) : new Color(1f, 0.70f, 0.65f);
            TacticalUiFactory.CreateText("H_Player", hdr.transform, isBlue ? "BLUE SQUAD" : "RED SQUAD", 17f, hdrCol, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(280f, 0f), false);
            TacticalUiFactory.CreateText("H_Elims", hdr.transform, "ELIMS", 16f, hdrCol, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-280f, 0f), new Vector2(82f, 0f), false);
            TacticalUiFactory.CreateText("H_Deaths", hdr.transform, "DEATHS", 16f, hdrCol, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-190f, 0f), new Vector2(82f, 0f), false);
            TacticalUiFactory.CreateText("H_KD", hdr.transform, "K/D", 16f, hdrCol, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-102f, 0f), new Vector2(80f, 0f), false);
            TacticalUiFactory.CreateText("H_Caps", hdr.transform, "CAPS", 16f, hdrCol, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-16f, 0f), new Vector2(76f, 0f), false);

            var rowsRt = TacticalUiFactory.CreateRect("RowsContainer", colRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 1f), Vector2.zero, Vector2.zero);
            rowsRt.offsetMin = new Vector2(10f, 10f);
            rowsRt.offsetMax = new Vector2(-10f, -48f);

            var vlg = rowsRt.gameObject.AddComponent<VerticalLayoutGroup>();
            vlg.spacing = 8f;
            vlg.childAlignment = TextAnchor.UpperCenter;
            vlg.childControlWidth = true;
            vlg.childControlHeight = false;
            vlg.childForceExpandWidth = true;
            vlg.childForceExpandHeight = false;

            return rowsRt;
        }

        private void PopulateEndMatchLeaderboard()
        {
            var blueActors = new List<CombatActor>();
            var redActors = new List<CombatActor>();
            int blueTotalKills = 0;
            int redTotalKills = 0;

            for (int i = 0; i < CombatActor.ActiveActors.Count; i++)
            {
                var a = CombatActor.ActiveActors[i];
                if (a == null) continue;
                if (a.team == Team.Blue)
                {
                    blueActors.Add(a);
                    blueTotalKills += a.kills;
                }
                else
                {
                    redActors.Add(a);
                    redTotalKills += a.kills;
                }
            }

            int CompareActor(CombatActor x, CombatActor y)
            {
                int cmp = y.kills.CompareTo(x.kills);
                if (cmp != 0) return cmp;
                cmp = y.captures.CompareTo(x.captures);
                if (cmp != 0) return cmp;
                return x.deaths.CompareTo(y.deaths);
            }

            blueActors.Sort(CompareActor);
            redActors.Sort(CompareActor);

            if (_endBlueKillsText != null) _endBlueKillsText.text = blueTotalKills.ToString();
            if (_endRedKillsText != null) _endRedKillsText.text = redTotalKills.ToString();
            if (_endBlueFlagsText != null && match != null) _endBlueFlagsText.text = $"BLUE TEAM  |  FLAGS: {match.BlueScore}";
            if (_endRedFlagsText != null && match != null) _endRedFlagsText.text = $"FLAGS: {match.RedScore}  |  RED TEAM";

            RebuildTeamLeaderboardRows(_endBlueRowsRoot, blueActors, true);
            RebuildTeamLeaderboardRows(_endRedRowsRoot, redActors, false);
        }

        private static void RebuildTeamLeaderboardRows(Transform container, List<CombatActor> actors, bool isBlue)
        {
            if (container == null) return;
            for (int i = container.childCount - 1; i >= 0; i--)
                Destroy(container.GetChild(i).gameObject);

            for (int i = 0; i < actors.Count; i++)
            {
                var a = actors[i];
                bool isMvp = i == 0 && (a.kills > 0 || a.captures > 0);
                bool isLocal = a.isLocalPlayer;

                Color rowBgCol = isLocal
                    ? new Color(0.24f, 0.30f, 0.16f, 0.94f)
                    : (isBlue ? new Color(0.11f, 0.16f, 0.24f, 0.88f) : new Color(0.24f, 0.12f, 0.13f, 0.88f));

                var rowImg = TacticalUiFactory.CreatePanel($"Row_{i}_{a.displayName}", container, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(0f, 74f), rowBgCol);
                var le = rowImg.gameObject.AddComponent<LayoutElement>();
                le.preferredHeight = 74f;
                le.minHeight = 74f;

                if (isLocal || isMvp)
                {
                    var accentCol = isLocal ? new Color(0.98f, 0.80f, 0.18f, 1f) : new Color(0.92f, 0.68f, 0.22f, 0.95f);
                    TacticalUiFactory.CreatePanel("LeftAccent", rowImg.transform, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), Vector2.zero, new Vector2(5f, 0f), accentCol).raycastTarget = false;
                }

                // Rank badge (#1, #2, ...)
                var rankBg = TacticalUiFactory.CreatePanel("RankBadge", rowImg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(14f, 0f), new Vector2(44f, 44f), isMvp ? new Color(0.86f, 0.64f, 0.14f, 0.96f) : new Color(0.16f, 0.19f, 0.25f, 0.96f));
                TacticalUiFactory.CreateText("RankNum", rankBg.transform, $"#{i + 1}", 19f, isMvp ? new Color(0.08f, 0.08f, 0.08f) : Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

                // Optional MVP Gold Pill
                float nameStartX = 68f;
                if (isMvp)
                {
                    var mvpPill = TacticalUiFactory.CreatePanel("MvpPill", rowImg.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(66f, 0f), new Vector2(56f, 26f), new Color(0.96f, 0.76f, 0.14f, 1f));
                    TacticalUiFactory.CreateText("MvpTxt", mvpPill.transform, "MVP", 15f, new Color(0.08f, 0.08f, 0.08f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                    nameStartX = 130f;
                }

                string display = isLocal ? $"{a.displayName} (YOU)" : a.displayName;
                Color nameCol = isLocal ? new Color(1f, 0.90f, 0.36f) : Color.white;
                TacticalUiFactory.CreateText("Name", rowImg.transform, display, 20f, nameCol, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(nameStartX, 0f), new Vector2(240f, 0f), false);

                float kd = a.deaths > 0 ? (float)a.kills / a.deaths : a.kills;
                TacticalUiFactory.CreateText("Kills", rowImg.transform, a.kills.ToString(), 25f, isMvp || isLocal ? new Color(1f, 0.86f, 0.30f) : Color.white, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-270f, 0f), new Vector2(82f, 0f));
                TacticalUiFactory.CreateText("Deaths", rowImg.transform, a.deaths.ToString(), 20f, new Color(0.76f, 0.80f, 0.86f), TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-180f, 0f), new Vector2(82f, 0f), false);
                TacticalUiFactory.CreateText("KD", rowImg.transform, kd.ToString("F1"), 20f, new Color(0.60f, 0.90f, 1f), TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-92f, 0f), new Vector2(80f, 0f), false);
                TacticalUiFactory.CreateText("Caps", rowImg.transform, a.captures.ToString(), 20f, new Color(0.54f, 0.96f, 0.62f), TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(76f, 0f), false);
            }
        }

        private void BindEvents()
        {
            if (_health != null)
            {
                _health.OnStatsChanged += HandleStatsChanged;
                _health.OnDamagedFrom += HandleDamagedFrom;
            }
            if (_weapons != null)
            {
                _weapons.OnAmmoChanged += HandleAmmoChanged;
                _weapons.OnSlotChanged += HandleSlotChanged;
                _weapons.OnGrenadesChanged += HandleGrenadesChanged;
            }
            if (match != null)
            {
                match.OnPhaseChanged += HandlePhaseChanged;
                match.OnScoreChanged += HandleScoreChanged;
                match.OnMatchFeedEvent += PushFeedMessage;
            }
            PlayerHealth.OnAnyActorKilled += HandleKillFeed;
            FPSWeaponController.OnLocalHitConfirmed += HandleHitConfirmed;
        }

        private void UnbindEvents()
        {
            if (_health != null)
            {
                _health.OnStatsChanged -= HandleStatsChanged;
                _health.OnDamagedFrom -= HandleDamagedFrom;
            }
            if (_weapons != null)
            {
                _weapons.OnAmmoChanged -= HandleAmmoChanged;
                _weapons.OnSlotChanged -= HandleSlotChanged;
                _weapons.OnGrenadesChanged -= HandleGrenadesChanged;
            }
            if (match != null)
            {
                match.OnPhaseChanged -= HandlePhaseChanged;
                match.OnScoreChanged -= HandleScoreChanged;
                match.OnMatchFeedEvent -= PushFeedMessage;
            }
            PlayerHealth.OnAnyActorKilled -= HandleKillFeed;
            FPSWeaponController.OnLocalHitConfirmed -= HandleHitConfirmed;
        }

        private void RefreshInitialState()
        {
            if (_health != null) HandleStatsChanged(_health.Health, _health.Armor);
            if (_weapons != null)
            {
                HandleSlotChanged(_weapons.ActiveSlotIndex, _weapons.PrimarySlot?.config, _weapons.SecondarySlot?.config);
                if (_weapons.ActiveSlot != null)
                    HandleAmmoChanged(_weapons.ActiveSlot.mag, _weapons.ActiveSlot.reserve, _weapons.IsReloading);
                HandleGrenadesChanged(_weapons.GrenadesLeft);
            }
            if (match != null)
            {
                HandleScoreChanged(match.BlueScore, match.RedScore);
                HandlePhaseChanged(match.Phase);
            }
            RefreshLocalKillsHud(false);
        }

        private void HandlePhaseChanged(MatchPhase phase)
        {
            if (_introBannerRoot != null) _introBannerRoot.SetActive(phase == MatchPhase.IntroFlyover);
            if (_gameplayHudRoot != null) _gameplayHudRoot.SetActive(phase == MatchPhase.InProgress);
            if (_endMatchRoot != null)
            {
                bool ended = phase == MatchPhase.Ended;
                _endMatchRoot.SetActive(ended);
                if (ended && match != null)
                {
                    bool isRed = localPlayer != null && localPlayer.team == Team.Red;
                    bool won = isRed ? (match.RedScore > match.BlueScore) : (match.BlueScore > match.RedScore);
                    bool draw = match.BlueScore == match.RedScore;
                    if (draw)
                    {
                        _endTitleText.text = "DRAW MATCH";
                        _endTitleText.color = new Color(0.92f, 0.92f, 0.94f);
                    }
                    else
                    {
                        _endTitleText.text = won ? (isRed ? "RED TEAM VICTORY!" : "BLUE TEAM VICTORY!") : "DEFEAT";
                        _endTitleText.color = won ? new Color(0.98f, 0.78f, 0.20f) : new Color(1f, 0.36f, 0.32f);
                    }
                    int k = localPlayer != null ? localPlayer.kills : 0;
                    int d = localPlayer != null ? localPlayer.deaths : 0;
                    int c = localPlayer != null ? localPlayer.captures : 0;
                    int rewardCash = (won ? 450 : 200) + c * 100;
                    _endSummaryText.text =
                        $"YOUR STATS:  {k} ELIMS  |  {d} DEATHS  |  {c} CAPS   |   REWARDS: +${rewardCash} CASH  +{(won ? 85 : 45)} XP";
                    PopulateEndMatchLeaderboard();
                }
            }
        }

        private void HandleScoreChanged(int blue, int red)
        {
            if (_blueScoreText != null) _blueScoreText.text = blue.ToString();
            if (_redScoreText != null) _redScoreText.text = red.ToString();
        }

        private void HandleStatsChanged(int hp, int armor)
        {
            float maxHp = _health != null && _health.maxHealth > 0 ? _health.maxHealth : 100f;
            float maxArm = _health != null && _health.maxArmor > 0 ? _health.maxArmor : 100f;
            _targetHealthFill = Mathf.Clamp01(hp / maxHp);
            _targetArmorFill = Mathf.Clamp01(armor / maxArm);

            if (_healthBarFill != null)
            {
                if (_targetHealthFill > 0.60f)
                    _healthBarFill.color = new Color(0.24f, 0.86f, 0.42f, 1f);
                else if (_targetHealthFill > 0.30f)
                    _healthBarFill.color = new Color(0.96f, 0.68f, 0.16f, 1f);
                else
                    _healthBarFill.color = new Color(0.96f, 0.24f, 0.20f, 1f);
            }
        }

        private void RefreshLocalKillsHud(bool pop)
        {
            if (_killsCountText == null) return;
            int k = localPlayer != null ? localPlayer.kills : 0;
            _killsCountText.text = $"KILLS  {k}";
            if (pop)
            {
                _killsPopTimer = 0.32f;
            }
        }

        private void HandleDamagedFrom(Vector3 srcPos, float dmg)
        {
            _damageFlashAlpha = Mathf.Clamp(0.45f + dmg * 0.005f, 0.25f, 0.75f);
        }

        private void HandleAmmoChanged(int mag, int reserve, bool reloading)
        {
            if (_ammoText == null) return;
            Color magCol = mag == 0 ? new Color(1f, 0.32f, 0.26f) : new Color(0.96f, 0.60f, 0.18f);
            string hex = ColorUtility.ToHtmlStringRGB(magCol);
            _ammoText.text = $"<color=#{hex}>{mag}</color> <color=#8A8E94>|</color> <color=#E4E7EC>{reserve}</color>";
        }

        private void HandleSlotChanged(int activeIdx, WeaponConfig slot0, WeaponConfig slot1)
        {
            Color activeCol = new Color(0.96f, 0.58f, 0.16f, 1f);
            Color idleCol = new Color(0.92f, 0.94f, 0.96f, 0.82f);

            if (_slot1Icon != null)
            {
                if (slot0 != null && slot0.hudIcon != null) _slot1Icon.sprite = slot0.hudIcon;
                _slot1Icon.color = activeIdx == 0 ? activeCol : idleCol;
            }
            if (_slot1Num != null) _slot1Num.color = activeIdx == 0 ? activeCol : idleCol;

            if (_slot2Icon != null)
            {
                if (slot1 != null && slot1.hudIcon != null) _slot2Icon.sprite = slot1.hudIcon;
                _slot2Icon.color = activeIdx == 1 ? activeCol : idleCol;
            }
            if (_slot2Num != null) _slot2Num.color = activeIdx == 1 ? activeCol : idleCol;
        }

        private void HandleGrenadesChanged(int count)
        {
            if (_grenadeCountText != null) _grenadeCountText.text = count.ToString();
        }

        private void HandleHitConfirmed(bool headshot)
        {
            _hitmarkerAlpha = 1f;
            if (_hitmarkerImg != null)
                _hitmarkerImg.color = headshot ? new Color(1f, 0.22f, 0.18f, 1f) : Color.white;
        }

        private void HandleKillFeed(CombatActor victim, CombatActor killer, string weapon, bool headshot)
        {
            if (victim == null) return;
            string kName = killer != null ? killer.displayName : "World";
            string kHex = (killer != null && killer.team == Team.Blue) ? "48A8FF" : "FF584D";
            string vHex = victim.team == Team.Blue ? "48A8FF" : "FF584D";
            string hsTag = headshot ? " <color=#FFD24A>[HS]</color>" : "";
            PushFeedMessage($"<color=#{kHex}>{kName}</color>  <color=#E6E8EC>[{weapon}]</color>{hsTag}  <color=#{vHex}>{victim.displayName}</color>", Color.white);

            if (localPlayer != null && killer == localPlayer)
            {
                RefreshLocalKillsHud(true);
            }
        }

        public void PushFeedMessage(string richText, Color tint)
        {
            if (_feedContainer == null) return;

            var rowGo = new GameObject("FeedEntry", typeof(RectTransform), typeof(CanvasGroup));
            rowGo.transform.SetParent(_feedContainer, false);
            var rt = rowGo.GetComponent<RectTransform>();
            rt.sizeDelta = new Vector2(520f, 26f);

            var le = rowGo.AddComponent<LayoutElement>();
            le.preferredHeight = 26f;

            var tmp = rowGo.AddComponent<Text>();
            tmp.font = TacticalUiFactory.GetBuiltinFont();
            tmp.supportRichText = true;
            tmp.text = richText;
            tmp.fontSize = 19;
            tmp.color = tint;
            tmp.alignment = TextAnchor.MiddleLeft;
            tmp.raycastTarget = false;

            _feedItems.Add(new FeedItem { go = rowGo, cg = rowGo.GetComponent<CanvasGroup>(), expireAt = Time.time + 6.5f });

            while (_feedItems.Count > 7)
            {
                if (_feedItems[0].go != null) Destroy(_feedItems[0].go);
                _feedItems.RemoveAt(0);
            }
        }

        private void Update()
        {
            // Timer update
            if (match != null && _timerText != null)
            {
                int sec = Mathf.Max(0, Mathf.CeilToInt(match.TimeRemaining));
                _timerText.text = $"{sec / 60:00}:{sec % 60:00}";
            }

            // Objective prompt update
            if (match != null && _objectiveText != null && localPlayer != null)
            {
                if (localPlayer.team == Team.Red && match.blueFlag != null && match.blueFlag.Carrier == localPlayer)
                {
                    _objectiveText.text = match.redFlag != null && match.redFlag.IsAtHome
                        ? "RETURN BLUE FLAG TO YOUR RED RING!"
                        : "RECOVER YOUR RED FLAG TO SCORE!";
                    _objectiveText.color = new Color(0.35f, 0.92f, 0.55f);
                }
                else if (localPlayer.team == Team.Blue && match.redFlag != null && match.redFlag.Carrier == localPlayer)
                {
                    _objectiveText.text = match.blueFlag != null && match.blueFlag.IsAtHome
                        ? "RETURN RED FLAG TO YOUR BLUE RING!"
                        : "RECOVER YOUR BLUE FLAG TO SCORE!";
                    _objectiveText.color = new Color(0.35f, 0.92f, 0.55f);
                }
                else
                {
                    _objectiveText.text = "CAPTURE THE FLAG";
                    _objectiveText.color = new Color(0.92f, 0.94f, 0.96f, 0.90f);
                }
            }

            // Respawn countdown
            if (_respawnBannerText != null && match != null)
            {
                if (localPlayer != null && _health != null && _health.IsDead && match.Phase == MatchPhase.InProgress)
                    _respawnBannerText.text = $"RESPAWNING IN {Mathf.CeilToInt(match.LocalRespawnRemaining)}...";
                else if (_weapons != null && _weapons.IsReloading)
                    _respawnBannerText.text = "RELOADING...";
                else
                    _respawnBannerText.text = "";
            }

            // Smooth top health & armor bars
            float barT = 1f - Mathf.Exp(-14f * Time.unscaledDeltaTime);
            if (_healthBarFill != null)
                _healthBarFill.fillAmount = Mathf.Lerp(_healthBarFill.fillAmount, _targetHealthFill, barT);
            if (_armorBarFill != null)
                _armorBarFill.fillAmount = Mathf.Lerp(_armorBarFill.fillAmount, _targetArmorFill, barT);

            // Real-time kill counter pop feedback
            if (_killsPopTimer > 0f && _killsBadgeRt != null)
            {
                _killsPopTimer = Mathf.Max(0f, _killsPopTimer - Time.unscaledDeltaTime);
                float s = 1f + 0.16f * (_killsPopTimer / 0.32f);
                _killsBadgeRt.localScale = new Vector3(s, s, 1f);
            }
            else if (_killsBadgeRt != null && _killsBadgeRt.localScale.x != 1f)
            {
                _killsBadgeRt.localScale = Vector3.one;
            }

            // Dynamic crosshair gap expansion (hidden during ADS so Reflex Red-Dot sight is crystal clear)
            if (_weapons != null && _chTop != null)
            {
                bool showHipCrosshair = !_weapons.IsAiming;
                if (_crosshairBarsRoot != null && _crosshairBarsRoot.activeSelf != showHipCrosshair)
                    _crosshairBarsRoot.SetActive(showHipCrosshair);

                if (showHipCrosshair)
                {
                    float gap = 11f + _weapons.CurrentSpread * 7.5f;
                    _chTop.anchoredPosition = new Vector2(0f, gap);
                    _chBottom.anchoredPosition = new Vector2(0f, -gap);
                    _chLeft.anchoredPosition = new Vector2(-gap, 0f);
                    _chRight.anchoredPosition = new Vector2(gap, 0f);
                }
            }

            // Hitmarker fade
            if (_hitmarkerAlpha > 0f)
            {
                _hitmarkerAlpha = Mathf.MoveTowards(_hitmarkerAlpha, 0f, 6.5f * Time.unscaledDeltaTime);
                if (_hitmarkerImg != null)
                {
                    Color c = _hitmarkerImg.color;
                    c.a = _hitmarkerAlpha;
                    _hitmarkerImg.color = c;
                }
            }

            // Damage flash + low-health pulse
            if (_damageFlashOverlay != null)
            {
                _damageFlashAlpha = Mathf.MoveTowards(_damageFlashAlpha, 0f, 1.8f * Time.unscaledDeltaTime);
                float lowHpPulse = (_health != null && !_health.IsDead && _health.Health <= 30)
                    ? (0.12f + 0.08f * Mathf.Sin(Time.time * 6f))
                    : 0f;
                Color c = _damageFlashOverlay.color;
                c.a = Mathf.Max(_damageFlashAlpha, lowHpPulse);
                _damageFlashOverlay.color = c;
            }

            // Expire old feed items
            for (int i = _feedItems.Count - 1; i >= 0; i--)
            {
                var item = _feedItems[i];
                float rem = item.expireAt - Time.time;
                if (rem <= 0f)
                {
                    if (item.go != null) Destroy(item.go);
                    _feedItems.RemoveAt(i);
                }
                else if (rem < 1.0f && item.cg != null)
                {
                    item.cg.alpha = rem;
                }
            }

            // Pause modal visibility
            if (_pauseRoot != null && match != null)
            {
                if (_pauseRoot.activeSelf != match.IsPaused)
                    _pauseRoot.SetActive(match.IsPaused);
            }

            // Scoreboard [Tab]
            if (_scoreboardRoot != null && _input != null && match != null)
            {
                bool showBoard = _input.ScoreboardHeld && match.Phase == MatchPhase.InProgress && !match.IsPaused;
                if (_scoreboardRoot.activeSelf != showBoard)
                    _scoreboardRoot.SetActive(showBoard);
                if (showBoard)
                    RefreshScoreboardText();
            }
        }

        private void RefreshScoreboardText()
        {
            var blueSb = new System.Text.StringBuilder();
            var redSb = new System.Text.StringBuilder();
            for (int i = 0; i < CombatActor.ActiveActors.Count; i++)
            {
                var a = CombatActor.ActiveActors[i];
                if (a == null) continue;
                string tag = a.isLocalPlayer ? " (YOU)" : "";
                string line = $"{(a.displayName + tag),-24} {a.kills,2} / {a.deaths,2} / {a.captures,2}\n";
                if (a.team == Team.Blue) blueSb.Append(line);
                else redSb.Append(line);
            }
            if (_blueBoardRows != null) _blueBoardRows.text = blueSb.ToString();
            if (_redBoardRows != null) _redBoardRows.text = redSb.ToString();
        }
    }
}

