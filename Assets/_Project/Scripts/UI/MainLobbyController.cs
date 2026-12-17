using System.Collections;
using System.Collections.Generic;
using CombatStrike.Core;
using CombatStrike.Networking;
using CombatStrike.Weapons;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace CombatStrike.UI
{
    public class MainLobbyController : MonoBehaviour
    {
        [Header("Scene References")]
        public UiSpriteCatalog sprites;
        public Camera lobbyCamera;
        public Transform soldierWeaponSocket;
        public string matchSceneName = "Map_DesertTown";

        // Dynamic UI bindings
        private Text _cashText;
        private Text _seasonTitleText;
        private Text _seasonXpText;
        private Image _seasonFillBar;
        private Text _playerNameText;
        private Image _equippedGunPreviewIcon;
        private Text _chatLineText;
        private Text _modeBtnLabel;
        private Text _toastText;
        private float _toastTimer;

        private readonly Text[] _missionProgTexts = new Text[3];
        private readonly Image[] _missionProgBars = new Image[3];
        private readonly Text[] _missionRewardLabels = new Text[3];

        // Modals
        private GameObject _dailyRewardModal;
        private readonly Image[] _dailyCardBorders = new Image[7];
        private Button _dailyClaimButton;
        private Text _dailyStatusText;

        private GameObject _arsenalModal;
        private RectTransform _arsenalListRoot;

        private GameObject _joinLobbyModal;
        private GameObject _createLobbyModal;
        private Text _diffBtnText;
        private Text _timeBtnText;
        private Text _scoreBtnText;
        private InputField _joinIpInput;
        private InputField _joinNameInput;
        private Text _joinLanStatusText;
        private InputField _hostNameInput;
        private Text _hostLanStatusText;
        private Text _hostLanBtnText;

        private GameObject _loadingOverlay;
        private RectTransform _spinnerRing;

        private GameObject _spawnedSoldierGun;
        private Vector3 _camBasePos;
        private int _selectedModeIdx;
        private readonly string[] _modeNames = { "RANDOM", "CAPTURE THE FLAG" };
        private readonly string[] _lobbyChatLines =
        {
            "<color=#D99B52>Player 9173:</color> Ready for Desert Town CTF?",
            "<color=#6EB5FF>GiganticFox:</color> Rush underpass tunnel for blue flag!",
            "<color=#E07A5F>My Birthday:</color> Watch the rooftop sniper lane!",
            "<color=#8CD790>Player 5529:</color> Need 1 more win for Season 1 mission!"
        };
        private int _chatIdx;
        private float _nextChatAt;

        private void Start()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            PlayerProfile.Load();
            EnsureEventSystem();

            if (lobbyCamera != null)
                _camBasePos = lobbyCamera.transform.position;

            BuildLobbyUi();
            PlayerProfile.OnProfileChanged += RefreshLobbyUi;
            var lan = LanSessionManager.Instance;
            lan.OnStatusChanged += HandleLanStatusChanged;
            lan.OnErrorReceived += HandleLanError;
            lan.OnLobbyReadyToLaunch += HandleLanReadyToLaunch;
            RefreshLobbyUi();
            Refresh3DSoldierWeapon();

            // Open 7-Day Daily Reward modal automatically when claimable (matches video frame 00:00!)
            if (PlayerProfile.CanClaimDailyReward() && _dailyRewardModal != null)
            {
                _dailyRewardModal.SetActive(true);
            }

            _nextChatAt = Time.time + 4.0f;
        }

        private void OnDestroy()
        {
            PlayerProfile.OnProfileChanged -= RefreshLobbyUi;
            if (LanSessionManager.HasInstance)
            {
                var lan = LanSessionManager.Instance;
                lan.OnStatusChanged -= HandleLanStatusChanged;
                lan.OnErrorReceived -= HandleLanError;
                lan.OnLobbyReadyToLaunch -= HandleLanReadyToLaunch;
            }
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var esGo = new GameObject("EventSystem");
            esGo.AddComponent<EventSystem>();
            esGo.AddComponent<InputSystemUIInputModule>();
        }

        private void Update()
        {
            // Subtle cinematic camera breathing
            if (lobbyCamera != null)
            {
                float dx = Mathf.Sin(Time.time * 0.45f) * 0.045f;
                float dy = Mathf.Cos(Time.time * 0.35f) * 0.02f;
                lobbyCamera.transform.position = _camBasePos + new Vector3(dx, dy, 0f);
            }

            // Live lobby chat ticker
            if (Time.time >= _nextChatAt && _chatLineText != null)
            {
                _nextChatAt = Time.time + 4.5f;
                _chatIdx = (_chatIdx + 1) % _lobbyChatLines.Length;
                _chatLineText.text = _lobbyChatLines[_chatIdx];
            }

            // Loading spinner rotation (matches frames 00:03-00:07!)
            if (_loadingOverlay != null && _loadingOverlay.activeSelf && _spinnerRing != null)
            {
                _spinnerRing.Rotate(0f, 0f, -260f * Time.unscaledDeltaTime);
            }

            // Toast notification fade
            if (_toastTimer > 0f && _toastText != null)
            {
                _toastTimer -= Time.deltaTime;
                if (_toastTimer <= 0f) _toastText.text = "";
            }

            // Allow Escape key to dismiss any open lobby modal
            if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                if (_dailyRewardModal != null && _dailyRewardModal.activeSelf)
                {
                    _dailyRewardModal.SetActive(false);
                }
                else if (_arsenalModal != null && _arsenalModal.activeSelf)
                {
                    _arsenalModal.SetActive(false);
                }
                else if (_joinLobbyModal != null && _joinLobbyModal.activeSelf)
                {
                    if (LanSessionManager.HasInstance && LanSessionManager.Instance.SessionState != LanSessionState.InMatch)
                        LanSessionManager.Instance.Disconnect();
                    _joinLobbyModal.SetActive(false);
                }
                else if (_createLobbyModal != null && _createLobbyModal.activeSelf)
                {
                    if (LanSessionManager.HasInstance && LanSessionManager.Instance.SessionState != LanSessionState.InMatch)
                        LanSessionManager.Instance.Disconnect();
                    _createLobbyModal.SetActive(false);
                    RefreshHostButtonLabel();
                }
            }
        }

        private void BuildLobbyUi()
        {
            var canvasGo = new GameObject("Canvas_MainLobby");
            canvasGo.transform.SetParent(transform, false);
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 10;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            canvasGo.AddComponent<GraphicRaycaster>();
            Transform root = canvasGo.transform;

            // --- TOP-LEFT: DAILY REWARD Widget (matches 00:01-00:07) ---
            var dailyBtnBg = TacticalUiFactory.CreatePanel("DailyRewardWidget", root, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -155f), new Vector2(150f, 130f), new Color(0.10f, 0.11f, 0.12f, 0.45f));
            var dailyBtn = dailyBtnBg.gameObject.AddComponent<Button>();
            dailyBtn.targetGraphic = dailyBtnBg;
            dailyBtn.onClick.AddListener(() =>
            {
                SoundPlayer.PlayUiClick();
                _dailyRewardModal.SetActive(true);
                RefreshLobbyUi();
            });
            if (sprites != null && sprites.cashIcon != null)
            {
                var ci = TacticalUiFactory.CreatePanel("CashIcon", dailyBtnBg.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(68f, 60f), Color.white, sprites.cashIcon);
                ci.preserveAspect = true;
            }
            TacticalUiFactory.CreateText("DailyLbl", dailyBtnBg.transform, "DAILY REWARD", 15f, new Color(0.9f, 0.92f, 0.94f), TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 34f), new Vector2(0f, 24f));
            TacticalUiFactory.CreateText("DailyAmt", dailyBtnBg.transform, "$2500", 20f, new Color(0.55f, 0.95f, 0.58f), TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(0f, 26f));

            // --- TOP-RIGHT: Currency ("1250") + SEASON 1 Card + 3 Missions (matches 00:01-00:02) ---
            var cashBadge = TacticalUiFactory.CreatePanel("CurrencyBar", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -16f), new Vector2(180f, 48f), new Color(0.08f, 0.09f, 0.11f, 0.55f));
            if (sprites != null && sprites.cashIcon != null)
            {
                var cIcon = TacticalUiFactory.CreatePanel("Icon", cashBadge.transform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(10f, 0f), new Vector2(36f, 36f), Color.white, sprites.cashIcon);
                cIcon.preserveAspect = true;
            }
            _cashText = TacticalUiFactory.CreateText("CashText", cashBadge.transform, "1250", 30f, Color.white, TextAnchor.MiddleRight, Vector2.zero, Vector2.one, new Vector2(1f, 0.5f), new Vector2(-14f, 0f), new Vector2(-54f, 0f));

            // Season 1 Banner
            var seasonCard = TacticalUiFactory.CreatePanel("SeasonCard", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -76f), new Vector2(368f, 146f), new Color(0.11f, 0.12f, 0.15f, 0.86f));
            TacticalUiFactory.CreatePanel("TopGoldBorder", seasonCard.transform, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(0f, 3f), new Color(0.86f, 0.72f, 0.24f));
            _seasonTitleText = TacticalUiFactory.CreateText("SeasonTitle", seasonCard.transform, "SEASON 1\n<size=24>1/28</size>", 30f, new Color(0.95f, 0.86f, 0.34f), TextAnchor.UpperRight, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -14f), new Vector2(-24f, -44f));
            _seasonTitleText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var xpBg = TacticalUiFactory.CreatePanel("XpBarBg", seasonCard.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(0f, 32f), new Color(0.18f, 0.14f, 0.26f, 0.95f));
            _seasonFillBar = TacticalUiFactory.CreatePanel("XpBarFill", xpBg.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.58f, 0.24f, 0.86f, 0.95f));
            _seasonFillBar.type = Image.Type.Filled;
            _seasonFillBar.fillMethod = Image.FillMethod.Horizontal;
            _seasonXpText = TacticalUiFactory.CreateText("XpText", xpBg.transform, "31/200", 19f, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            // 3 Mission Cards right below Season 1
            for (int i = 0; i < 3; i++)
            {
                int idx = i;
                float yOff = -234f - i * 94f;
                var mCard = TacticalUiFactory.CreatePanel($"MissionCard_{i}", root, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, yOff), new Vector2(368f, 84f), new Color(0.14f, 0.15f, 0.17f, 0.80f));
                var mBtn = mCard.gameObject.AddComponent<Button>();
                mBtn.targetGraphic = mCard;
                mBtn.onClick.AddListener(() =>
                {
                    if (PlayerProfile.TryClaimMission(idx))
                    {
                        SoundPlayer.PlayUiClick();
                        ShowToast("Mission Reward Claimed!");
                    }
                });

                var titleTxt = TacticalUiFactory.CreateText("Title", mCard.transform, "Mission", 20f, new Color(0.94f, 0.95f, 0.96f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(16f, -10f), new Vector2(-96f, 28f), false);
                titleTxt.name = "MissionTitle";

                var pBg = TacticalUiFactory.CreatePanel("ProgBg", mCard.transform, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(16f, 14f), new Vector2(-106f, 22f), new Color(0.08f, 0.09f, 0.11f, 0.9f));
                var pFill = TacticalUiFactory.CreatePanel("ProgFill", pBg.transform, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.88f, 0.64f, 0.16f, 0.9f));
                pFill.type = Image.Type.Filled;
                pFill.fillMethod = Image.FillMethod.Horizontal;
                _missionProgBars[i] = pFill;

                _missionProgTexts[i] = TacticalUiFactory.CreateText("ProgTxt", pBg.transform, "0/1", 16f, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                _missionRewardLabels[i] = TacticalUiFactory.CreateText("RewardTxt", mCard.transform, "$300", 19f, new Color(0.65f, 0.95f, 0.68f), TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-10f, 0f), new Vector2(76f, 0f));
            }

            // --- BOTTOM-LEFT: Chat Preview + Green "ARSENAL" Button (matches 00:01-00:07) ---
            var chatBox = TacticalUiFactory.CreatePanel("LobbyChatBox", root, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 125f), new Vector2(450f, 64f), new Color(0.07f, 0.08f, 0.10f, 0.55f));
            var badge = TacticalUiFactory.CreatePanel("ChatBadge", chatBox.transform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(8f, -8f), new Vector2(36f, 24f), new Color(0.88f, 0.45f, 0.14f));
            TacticalUiFactory.CreateText("Cnt", badge.transform, "11", 15f, Color.white, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            _chatLineText = TacticalUiFactory.CreateText("ChatMsg", chatBox.transform, _lobbyChatLines[0], 18f, new Color(0.9f, 0.92f, 0.95f), TextAnchor.MiddleLeft, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f), new Vector2(54f, 0f), new Vector2(-64f, 0f), false);

            TacticalUiFactory.CreateButton("BtnArsenal", root, "ARSENAL", 28f, new Color(0.24f, 0.68f, 0.24f), Color.white, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(28f, 26f), new Vector2(256f, 80f), () =>
            {
                SoundPlayer.PlayUiClick();
                RebuildArsenalCards();
                _arsenalModal.SetActive(true);
            });

            // --- BOTTOM-CENTER: "PLAYER 1818" + Rifle / Grenade(4) / Armor(50) Loadout Bar ---
            var loadoutStrip = TacticalUiFactory.CreatePanel("LoadoutStrip", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(30f, 22f), new Vector2(540f, 72f), new Color(0.06f, 0.07f, 0.09f, 0.48f));
            _playerNameText = TacticalUiFactory.CreateText("PlayerName", loadoutStrip.transform, "PLAYER 1818", 26f, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(220f, 0f), false);

            _equippedGunPreviewIcon = TacticalUiFactory.CreatePanel("GunIcon", loadoutStrip.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(26f, 0f), new Vector2(118f, 48f), new Color(0.86f, 0.89f, 0.94f), sprites != null ? sprites.rifleIcon : null);
            _equippedGunPreviewIcon.preserveAspect = true;

            if (sprites != null && sprites.grenadeIcon != null)
            {
                var gi = TacticalUiFactory.CreatePanel("GrenIcon", loadoutStrip.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-95f, 4f), new Vector2(40f, 40f), new Color(0.45f, 0.72f, 0.98f), sprites.grenadeIcon);
                gi.preserveAspect = true;
                TacticalUiFactory.CreateText("GrenCnt", loadoutStrip.transform, "4", 18f, Color.white, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-102f, 2f), new Vector2(28f, 24f));
            }
            if (sprites != null && sprites.armorIcon != null)
            {
                var ai = TacticalUiFactory.CreatePanel("ArmorIcon", loadoutStrip.transform, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 4f), new Vector2(42f, 42f), new Color(0.45f, 0.72f, 0.98f), sprites.armorIcon);
                ai.preserveAspect = true;
                TacticalUiFactory.CreateText("ArmorVal", loadoutStrip.transform, "50", 18f, Color.white, TextAnchor.MiddleCenter, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-28f, 2f), new Vector2(36f, 24f));
            }

            // --- BOTTOM-RIGHT: JOIN LOBBY / CREATE LOBBY / RANDOM / Yellow PLAY (matches 00:01-00:02!) ---
            TacticalUiFactory.CreateButton("BtnJoinLobby", root, "JOIN LOBBY", 25f, new Color(0.22f, 0.54f, 0.80f), Color.white, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 250f), new Vector2(276f, 70f), () =>
            {
                SoundPlayer.PlayUiClick();
                if (_joinNameInput != null) _joinNameInput.text = PlayerProfile.Data.playerName;
                if (_joinLanStatusText != null)
                {
                    _joinLanStatusText.color = new Color(0.86f, 0.92f, 0.96f);
                    _joinLanStatusText.text = $"Enter Host LAN IP (port {LanSessionManager.DefaultWsPort}) and click JOIN 1v1.";
                }
                _joinLobbyModal.SetActive(true);
            });

            TacticalUiFactory.CreateButton("BtnCreateLobby", root, "CREATE LOBBY", 25f, new Color(0.22f, 0.54f, 0.80f), Color.white, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 170f), new Vector2(276f, 70f), () =>
            {
                SoundPlayer.PlayUiClick();
                if (_hostNameInput != null) _hostNameInput.text = PlayerProfile.Data.playerName;
                if (_hostLanStatusText != null)
                {
                    string lanIp = LanWebSocketClient.GetLocalLanIPv4();
                    _hostLanStatusText.text = $"LAN 1v1 (No Bots): Friend opens http://{lanIp}/game (or :8080/game)\nClick HOST 1v1 LAN below and wait for your friend to join.";
                }
                RefreshHostButtonLabel();
                _createLobbyModal.SetActive(true);
            });

            var modeBtn = TacticalUiFactory.CreateButton("BtnModeSelect", root, "RANDOM              v", 20f, new Color(0.88f, 0.89f, 0.91f), new Color(0.10f, 0.11f, 0.13f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 118f), new Vector2(276f, 42f), () =>
            {
                SoundPlayer.PlayUiClick();
                _selectedModeIdx = (_selectedModeIdx + 1) % _modeNames.Length;
                if (_modeBtnLabel != null) _modeBtnLabel.text = $"{_modeNames[_selectedModeIdx]}   v";
            });
            _modeBtnLabel = modeBtn.GetComponentInChildren<Text>();

            TacticalUiFactory.CreateButton("BtnPlay", root, "PLAY", 32f, new Color(0.96f, 0.78f, 0.04f), new Color(0.08f, 0.08f, 0.08f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-18f, 26f), new Vector2(276f, 82f), StartOfflineMatchTransition);

            // Toast notification banner at top-center
            _toastText = TacticalUiFactory.CreateText("ToastBanner", root, "", 24f, new Color(0.55f, 1f, 0.62f), TextAnchor.MiddleCenter, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(680f, 42f));

            // Modals & Overlays
            BuildDailyRewardModal(root);
            BuildArsenalModal(root);
            BuildJoinLobbyModal(root);
            BuildCreateLobbyModal(root);
            BuildLoadingOverlay(root);
        }

        private void BuildDailyRewardModal(Transform root)
        {
            // Exact 7-Day Daily Reward Modal matching frame 00:00 of the screencast!
            var overlay = TacticalUiFactory.CreatePanel("DailyRewardModal", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.05f, 0.62f));
            _dailyRewardModal = overlay.gameObject;
            var backdropBtn = overlay.gameObject.AddComponent<Button>();
            backdropBtn.transition = Selectable.Transition.None;
            backdropBtn.onClick.AddListener(() =>
            {
                SoundPlayer.PlayUiClick();
                _dailyRewardModal.SetActive(false);
            });

            var board = TacticalUiFactory.CreateRect("RewardGridBoard", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-20f, 10f), new Vector2(1060f, 680f));

            string[] dayTitles = { "DAY 1", "DAY 2", "DAY 3", "DAY 4", "DAY 5", "DAY 6", "DAY 7" };
            string[] subTypes = { "CASH", "AVATAR", "CASH", "MGL", "CASH", "FRAME", "WEAPON" };
            string[] bottomVals = { "$ 2500", "AVATAR", "$ 5000", "5", "$ 5000", "FRAME", "AKM HEAVY" };

            for (int i = 0; i < 7; i++)
            {
                Vector2 pos, size;
                if (i < 6)
                {
                    int col = i % 3;
                    int row = i / 3;
                    pos = new Vector2(col * 255f, -row * 335f);
                    size = new Vector2(240f, 318f);
                }
                else
                {
                    // Tall DAY 7 card on the right (matches frame 00:00!)
                    pos = new Vector2(3 * 255f, 0f);
                    size = new Vector2(265f, 653f);
                }

                var border = TacticalUiFactory.CreatePanel($"DayCardBorder_{i + 1}", board, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), pos, size, new Color(0.32f, 0.34f, 0.36f, 0.92f));
                _dailyCardBorders[i] = border;

                var card = TacticalUiFactory.CreatePanel("Inner", border.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-6f, -6f), i == 6 ? new Color(0.52f, 0.34f, 0.18f, 0.94f) : new Color(0.25f, 0.27f, 0.28f, 0.94f));

                TacticalUiFactory.CreateText("DayHdr", card.transform, dayTitles[i], 26f, new Color(0.92f, 0.94f, 0.96f), TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(0f, 36f), false);

                Sprite icon = null;
                if (sprites != null)
                {
                    if (i == 0 || i == 2 || i == 4) icon = sprites.cashIcon;
                    else if (i == 3) icon = sprites.grenadeIcon;
                    else if (i == 6) icon = sprites.akIcon;
                    else icon = sprites.armorIcon;
                }
                if (icon != null)
                {
                    var ic = TacticalUiFactory.CreatePanel("Icon", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 22f), i == 6 ? new Vector2(210f, 110f) : new Vector2(120f, 96f), Color.white, icon);
                    ic.preserveAspect = true;
                }

                TacticalUiFactory.CreateText("SubType", card.transform, subTypes[i], 20f, new Color(0.82f, 0.85f, 0.88f), TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 72f), new Vector2(0f, 28f), false);

                Color valCol = (i == 1 || i == 5 || i == 6) ? new Color(1f, 0.56f, 0.16f) : new Color(0.52f, 0.96f, 0.58f);
                TacticalUiFactory.CreateText("ValTxt", card.transform, bottomVals[i], 28f, valCol, TextAnchor.MiddleCenter, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(0f, 40f));
            }

            _dailyClaimButton = TacticalUiFactory.CreateButton("BtnClaimDaily", overlay.transform, "CLAIM TODAY'S REWARD", 23f, new Color(0.22f, 0.72f, 0.30f), Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-110f, 48f), new Vector2(360f, 64f), () =>
            {
                SoundPlayer.PlayUiClick();
                string msg = PlayerProfile.ClaimDailyReward();
                ShowToast(msg);
                RefreshLobbyUi();
                _dailyRewardModal.SetActive(false);
            });

            TacticalUiFactory.CreateButton("BtnCloseDailyBottom", overlay.transform, "CLOSE", 23f, new Color(0.72f, 0.22f, 0.20f), Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(180f, 48f), new Vector2(180f, 64f), () =>
            {
                SoundPlayer.PlayUiClick();
                _dailyRewardModal.SetActive(false);
            });

            _dailyStatusText = TacticalUiFactory.CreateText("DailyStatus", overlay.transform, "", 20f, new Color(0.85f, 0.90f, 0.95f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(520f, 28f), false);

            // Top-right X close button (ASCII "X" so WebGL LegacyRuntime.ttf always renders it)
            TacticalUiFactory.CreateButton("BtnCloseDaily", board, "X", 28f, new Color(0.75f, 0.20f, 0.18f, 0.98f), Color.white, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-12f, 20f), new Vector2(52f, 52f), () =>
            {
                SoundPlayer.PlayUiClick();
                _dailyRewardModal.SetActive(false);
            });

            _dailyRewardModal.SetActive(false);
        }

        private void BuildArsenalModal(Transform root)
        {
            var overlay = TacticalUiFactory.CreatePanel("ArsenalModal", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.06f, 0.86f));
            _arsenalModal = overlay.gameObject;

            var win = TacticalUiFactory.CreatePanel("ArsenalWindow", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1180f, 660f), new Color(0.10f, 0.12f, 0.15f, 0.97f));
            TacticalUiFactory.CreateText("Title", win.transform, "TACTICAL ARSENAL & LOADOUT", 32f, new Color(0.96f, 0.78f, 0.18f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(32f, -22f), new Vector2(-140f, 44f));

            TacticalUiFactory.CreateButton("BtnCloseArsenal", win.transform, "X", 28f, new Color(0.75f, 0.20f, 0.18f), Color.white, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-20f, -18f), new Vector2(54f, 54f), () =>
            {
                SoundPlayer.PlayUiClick();
                _arsenalModal.SetActive(false);
            });

            _arsenalListRoot = TacticalUiFactory.CreateRect("CardsContainer", win.transform, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -24f), new Vector2(-64f, -120f));
            var hlg = _arsenalListRoot.gameObject.AddComponent<HorizontalLayoutGroup>();
            hlg.spacing = 22f;
            hlg.childAlignment = TextAnchor.MiddleCenter;
            hlg.childControlWidth = true;
            hlg.childControlHeight = true;
            hlg.childForceExpandWidth = true;
            hlg.childForceExpandHeight = true;

            _arsenalModal.SetActive(false);
        }

        private void RebuildArsenalCards()
        {
            if (_arsenalListRoot == null || sprites == null || sprites.allWeapons == null) return;
            for (int i = _arsenalListRoot.childCount - 1; i >= 0; i--)
                Destroy(_arsenalListRoot.GetChild(i).gameObject);

            foreach (var w in sprites.allWeapons)
            {
                if (w == null) continue;
                WeaponConfig cfg = w;
                bool unlocked = PlayerProfile.IsWeaponUnlocked(cfg.weaponId);
                bool equipped = (cfg.isPrimary ? PlayerProfile.Data.equippedPrimary : PlayerProfile.Data.equippedSecondary) == cfg.weaponId;

                var card = TacticalUiFactory.CreatePanel($"Weapon_{cfg.weaponId}", _arsenalListRoot, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(260f, 480f), equipped ? new Color(0.16f, 0.28f, 0.20f, 0.96f) : new Color(0.15f, 0.17f, 0.21f, 0.95f));

                TacticalUiFactory.CreateText("Name", card.transform, cfg.displayName, 24f, Color.white, TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(-16f, 34f));
                TacticalUiFactory.CreateText("Sub", card.transform, cfg.subtitle, 16f, new Color(0.72f, 0.76f, 0.82f), TextAnchor.MiddleCenter, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -52f), new Vector2(-16f, 24f), false);

                if (cfg.hudIcon != null)
                {
                    var ic = TacticalUiFactory.CreatePanel("Preview", card.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -105f), new Vector2(200f, 92f), Color.white, cfg.hudIcon);
                    ic.preserveAspect = true;
                }

                string stats =
                    $"SLOT: {(cfg.isPrimary ? "PRIMARY (1)" : "SECONDARY (2)")}\n" +
                    $"DAMAGE: {cfg.damage:F0}   |   RPM: {cfg.roundsPerMinute:F0}\n" +
                    $"AMMO: {cfg.magazineSize} | {cfg.reserveAmmo}\n" +
                    $"OPTIC SCOPE: {(cfg.hasOpticScope ? "YES" : "IRON SIGHTS")}";

                var st = TacticalUiFactory.CreateText("Stats", card.transform, stats, 17f, new Color(0.86f, 0.89f, 0.93f), TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 108f), new Vector2(-32f, 130f), false);
                st.horizontalOverflow = HorizontalWrapMode.Wrap;

                string btnTxt = equipped ? "EQUIPPED" : (unlocked ? "EQUIP" : $"BUY  ${cfg.unlockPrice}");
                Color btnCol = equipped ? new Color(0.22f, 0.55f, 0.30f) : (unlocked ? new Color(0.22f, 0.54f, 0.84f) : new Color(0.92f, 0.68f, 0.12f));

                TacticalUiFactory.CreateButton("ActionBtn", card.transform, btnTxt, 21f, btnCol, Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(210f, 54f), () =>
                {
                    SoundPlayer.PlayUiClick();
                    if (PlayerProfile.TryBuyOrEquipWeapon(cfg.weaponId, cfg.unlockPrice, cfg.isPrimary))
                    {
                        ShowToast($"{cfg.displayName} Equipped!");
                        Refresh3DSoldierWeapon();
                        RebuildArsenalCards();
                    }
                    else
                    {
                        ShowToast($"Need ${cfg.unlockPrice} Cash! Claim Daily Reward or play a match.");
                    }
                });
            }
        }

        private void BuildJoinLobbyModal(Transform root)
        {
            var overlay = TacticalUiFactory.CreatePanel("JoinLobbyModal", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.06f, 0.84f));
            _joinLobbyModal = overlay.gameObject;

            var win = TacticalUiFactory.CreatePanel("JoinBox", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(840f, 590f), new Color(0.11f, 0.13f, 0.17f, 0.97f));
            TacticalUiFactory.CreateText("Hdr", win.transform, "JOIN LAN 1v1 OR OFFLINE BOT ROOM", 28f, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(28f, -20f), new Vector2(-120f, 40f));
            TacticalUiFactory.CreateButton("Close", win.transform, "X", 28f, new Color(0.75f, 0.20f, 0.18f), Color.white, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(48f, 48f), () =>
            {
                if (LanSessionManager.HasInstance && LanSessionManager.Instance.SessionState != LanSessionState.InMatch)
                    LanSessionManager.Instance.Disconnect();
                _joinLobbyModal.SetActive(false);
            });

            // --- LAN 1v1 REAL PLAYER JOIN PANEL ---
            var lanBox = TacticalUiFactory.CreatePanel("LanJoinBox", win.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -84f), new Vector2(784f, 176f), new Color(0.14f, 0.20f, 0.28f, 0.96f));
            TacticalUiFactory.CreateText("LanHdr", lanBox.transform, "LAN 1v1 REAL PLAYER (NO BOTS)", 21f, new Color(0.45f, 0.85f, 1f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(18f, -10f), new Vector2(-36f, 28f));

            TacticalUiFactory.CreateText("IpLbl", lanBox.transform, "HOST IP:", 17f, new Color(0.84f, 0.88f, 0.92f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(18f, -50f), new Vector2(90f, 36f));
            _joinIpInput = TacticalUiFactory.CreateInputField("InputHostIp", lanBox.transform, LanWebSocketClient.GetDefaultHostAddress(), "e.g. 10.10.10.179", 19f, new Color(0.07f, 0.09f, 0.12f), Color.white, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(110f, -48f), new Vector2(215f, 40f));

            TacticalUiFactory.CreateText("NameLbl", lanBox.transform, "NAME:", 17f, new Color(0.84f, 0.88f, 0.92f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(342f, -50f), new Vector2(74f, 36f));
            _joinNameInput = TacticalUiFactory.CreateInputField("InputJoinName", lanBox.transform, PlayerProfile.Data.playerName, "Your Name", 19f, new Color(0.07f, 0.09f, 0.12f), Color.white, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(416f, -48f), new Vector2(170f, 40f));

            TacticalUiFactory.CreateButton("BtnJoinLan1v1", lanBox.transform, "JOIN 1v1", 21f, new Color(0.22f, 0.72f, 0.34f), Color.white, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-16f, -44f), new Vector2(172f, 48f), () =>
            {
                SoundPlayer.PlayUiClick();
                string ip = _joinIpInput != null ? _joinIpInput.text.Trim() : LanWebSocketClient.GetDefaultHostAddress();
                string pname = _joinNameInput != null ? _joinNameInput.text.Trim() : PlayerProfile.Data.playerName;
                if (!string.IsNullOrEmpty(pname))
                {
                    PlayerProfile.Data.playerName = pname;
                    PlayerProfile.Save();
                }
                LanSessionManager.Instance.Join1v1(ip, PlayerProfile.Data.playerName);
            });

            _joinLanStatusText = TacticalUiFactory.CreateText("LanJoinStatus", lanBox.transform, $"Enter Host LAN IP (port {LanSessionManager.DefaultWsPort}) and click JOIN 1v1.", 17f, new Color(0.86f, 0.92f, 0.96f), TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 0f), new Vector2(18f, 14f), new Vector2(-36f, 34f), false);

            // --- OFFLINE AI ROOMS ---
            TacticalUiFactory.CreateText("BotsHdr", win.transform, "OFFLINE PRACTICE ROOMS (5v5 AI BOTS)", 19f, new Color(0.76f, 0.80f, 0.86f), TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(28f, -276f), new Vector2(-56f, 28f));

            string[] rooms =
            {
                "DESERT TOWN #1  —  CAPTURE THE FLAG  (9/10 Players)   [Normal AI]",
                "SANDSTONE OPS #2  —  CAPTURE THE FLAG  (9/10 Players)   [Hard AI]",
                "RECRUIT ARENA #3  —  CAPTURE THE FLAG  (9/10 Players)   [Easy AI]"
            };
            int[] diffs = { 1, 2, 0 };

            for (int i = 0; i < rooms.Length; i++)
            {
                int d = diffs[i];
                var row = TacticalUiFactory.CreatePanel($"Room_{i}", win.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -312f - i * 86f), new Vector2(784f, 74f), new Color(0.16f, 0.19f, 0.24f, 0.95f));
                TacticalUiFactory.CreateText("Info", row.transform, rooms[i], 19f, new Color(0.90f, 0.93f, 0.96f), TextAnchor.MiddleLeft, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(0f, 0.5f), new Vector2(20f, 0f), new Vector2(-180f, 0f), false);
                TacticalUiFactory.CreateButton("JoinBtn", row.transform, "PLAY", 21f, new Color(0.24f, 0.56f, 0.82f), Color.white, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(130f, 48f), () =>
                {
                    PlayerProfile.Data.botDifficulty = d;
                    PlayerProfile.Save();
                    _joinLobbyModal.SetActive(false);
                    StartOfflineMatchTransition();
                });
            }

            _joinLobbyModal.SetActive(false);
        }

        private void BuildCreateLobbyModal(Transform root)
        {
            var overlay = TacticalUiFactory.CreatePanel("CreateLobbyModal", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.03f, 0.04f, 0.06f, 0.84f));
            _createLobbyModal = overlay.gameObject;

            var win = TacticalUiFactory.CreatePanel("CreateBox", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(720f, 580f), new Color(0.11f, 0.13f, 0.17f, 0.97f));
            TacticalUiFactory.CreateText("Hdr", win.transform, "CREATE MATCH (LAN 1v1 OR OFFLINE 5v5)", 26f, Color.white, TextAnchor.MiddleLeft, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1f), new Vector2(26f, -20f), new Vector2(-110f, 40f));
            TacticalUiFactory.CreateButton("Close", win.transform, "X", 28f, new Color(0.75f, 0.20f, 0.18f), Color.white, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-18f, -18f), new Vector2(48f, 48f), () =>
            {
                if (LanSessionManager.HasInstance && LanSessionManager.Instance.SessionState != LanSessionState.InMatch)
                    LanSessionManager.Instance.Disconnect();
                _createLobbyModal.SetActive(false);
                RefreshHostButtonLabel();
            });

            TacticalUiFactory.CreateText("HostNameLbl", win.transform, "PLAYER NAME:", 18f, new Color(0.84f, 0.88f, 0.92f), TextAnchor.MiddleLeft, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(-260f, -82f), new Vector2(160f, 38f));
            _hostNameInput = TacticalUiFactory.CreateInputField("InputHostName", win.transform, PlayerProfile.Data.playerName, "Your Name", 19f, new Color(0.07f, 0.09f, 0.12f), Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(-95f, -80f), new Vector2(355f, 42f));

            string[] diffNames = { "EASY", "NORMAL", "HARD" };
            var b1 = TacticalUiFactory.CreateButton("BtnDiff", win.transform, $"BOT DIFFICULTY (5v5 ONLY): {diffNames[Mathf.Clamp(PlayerProfile.Data.botDifficulty, 0, 2)]}", 19f, new Color(0.20f, 0.24f, 0.30f), Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -138f), new Vector2(520f, 48f), () =>
            {
                SoundPlayer.PlayUiClick();
                PlayerProfile.Data.botDifficulty = (PlayerProfile.Data.botDifficulty + 1) % 3;
                PlayerProfile.Save();
                _diffBtnText.text = $"BOT DIFFICULTY (5v5 ONLY): {diffNames[PlayerProfile.Data.botDifficulty]}";
            });
            _diffBtnText = b1.GetComponentInChildren<Text>();

            var b2 = TacticalUiFactory.CreateButton("BtnTime", win.transform, $"MATCH TIMER: {PlayerProfile.Data.matchMinutes}:00", 20f, new Color(0.20f, 0.24f, 0.30f), Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -198f), new Vector2(520f, 48f), () =>
            {
                SoundPlayer.PlayUiClick();
                PlayerProfile.Data.matchMinutes = PlayerProfile.Data.matchMinutes == 4 ? 6 : (PlayerProfile.Data.matchMinutes == 6 ? 3 : 4);
                PlayerProfile.Save();
                _timeBtnText.text = $"MATCH TIMER: {PlayerProfile.Data.matchMinutes}:00";
            });
            _timeBtnText = b2.GetComponentInChildren<Text>();

            var b3 = TacticalUiFactory.CreateButton("BtnScore", win.transform, $"FLAGS TO WIN: {PlayerProfile.Data.scoreToWin}", 20f, new Color(0.20f, 0.24f, 0.30f), Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -258f), new Vector2(520f, 48f), () =>
            {
                SoundPlayer.PlayUiClick();
                PlayerProfile.Data.scoreToWin = PlayerProfile.Data.scoreToWin == 3 ? 5 : (PlayerProfile.Data.scoreToWin == 5 ? 1 : 3);
                PlayerProfile.Save();
                _scoreBtnText.text = $"FLAGS TO WIN: {PlayerProfile.Data.scoreToWin}";
            });
            _scoreBtnText = b3.GetComponentInChildren<Text>();

            // LAN 1v1 Info & Status Banner
            string lanIp = LanWebSocketClient.GetLocalLanIPv4();
            var lanInfoBox = TacticalUiFactory.CreatePanel("HostLanStatusBox", win.transform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -326f), new Vector2(640f, 96f), new Color(0.14f, 0.20f, 0.28f, 0.95f));
            _hostLanStatusText = TacticalUiFactory.CreateText("HostLanStatus", lanInfoBox.transform,
                $"LAN 1v1 (No Bots): Friend opens http://{lanIp}/game (or :8080/game)\nClick HOST 1v1 LAN below and wait for your friend to join.",
                17f, new Color(0.75f, 0.92f, 1f), TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-24f, -10f), false);
            _hostLanStatusText.horizontalOverflow = HorizontalWrapMode.Wrap;

            var hostBtn = TacticalUiFactory.CreateButton("BtnHostLan1v1", win.transform, "HOST 1v1 LAN", 22f, new Color(0.22f, 0.68f, 0.34f), Color.white, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(1f, 0f), new Vector2(-12f, 34f), new Vector2(305f, 68f), () =>
            {
                SoundPlayer.PlayUiClick();
                var lan = LanSessionManager.Instance;
                if (lan.SessionState == LanSessionState.HostingWaiting || lan.SessionState == LanSessionState.Connecting)
                {
                    lan.Disconnect();
                    RefreshHostButtonLabel();
                    return;
                }
                string pname = _hostNameInput != null ? _hostNameInput.text.Trim() : PlayerProfile.Data.playerName;
                if (!string.IsNullOrEmpty(pname))
                {
                    PlayerProfile.Data.playerName = pname;
                    PlayerProfile.Save();
                }
#if UNITY_WEBGL && !UNITY_EDITOR
                string hostTarget = LanWebSocketClient.GetDefaultHostAddress();
#else
                string hostTarget = "127.0.0.1";
#endif
                lan.StartHosting1v1(hostTarget, PlayerProfile.Data.playerName, PlayerProfile.Data.matchMinutes, PlayerProfile.Data.scoreToWin);
                RefreshHostButtonLabel();
            });
            _hostLanBtnText = hostBtn.GetComponentInChildren<Text>();

            TacticalUiFactory.CreateButton("BtnLaunchCustom", win.transform, "OFFLINE 5v5 BOTS", 22f, new Color(0.96f, 0.78f, 0.04f), new Color(0.08f, 0.08f, 0.08f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(12f, 34f), new Vector2(305f, 68f), () =>
            {
                _createLobbyModal.SetActive(false);
                StartOfflineMatchTransition();
            });

            _createLobbyModal.SetActive(false);
        }

        private void RefreshHostButtonLabel()
        {
            if (_hostLanBtnText == null) return;
            bool waiting = LanSessionManager.HasInstance &&
                (LanSessionManager.Instance.SessionState == LanSessionState.HostingWaiting ||
                 LanSessionManager.Instance.SessionState == LanSessionState.Connecting);
            _hostLanBtnText.text = waiting ? "CANCEL HOST" : "HOST 1v1 LAN";
        }

        private void HandleLanStatusChanged(string status)
        {
            if (_joinLanStatusText != null) _joinLanStatusText.text = status;
            if (_hostLanStatusText != null && !string.IsNullOrEmpty(status))
                _hostLanStatusText.text = status;
            RefreshHostButtonLabel();
        }

        private void HandleLanError(string errorMsg)
        {
            ShowToast(errorMsg);
            if (_joinLanStatusText != null)
            {
                _joinLanStatusText.text = errorMsg;
                _joinLanStatusText.color = new Color(1f, 0.45f, 0.40f);
            }
            if (_hostLanStatusText != null)
            {
                _hostLanStatusText.text = errorMsg;
            }
            RefreshHostButtonLabel();
        }

        private void HandleLanReadyToLaunch()
        {
            if (_joinLobbyModal != null) _joinLobbyModal.SetActive(false);
            if (_createLobbyModal != null) _createLobbyModal.SetActive(false);
            StartMatchTransition();
        }

        private void BuildLoadingOverlay(Transform root)
        {
            // Matches frames 00:03-00:07 of video: dark translucent dim + 12-dot circular spinner + "Loading..."
            var overlay = TacticalUiFactory.CreatePanel("LoadingOverlay", root, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, new Color(0.02f, 0.03f, 0.04f, 0.72f));
            _loadingOverlay = overlay.gameObject;

            _spinnerRing = TacticalUiFactory.CreateRect("SpinnerDots", overlay.transform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 22f), new Vector2(90f, 90f));
            for (int i = 0; i < 10; i++)
            {
                float ang = i * (360f / 10f) * Mathf.Deg2Rad;
                Vector2 p = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * 32f;
                float a = Mathf.Lerp(0.22f, 1f, i / 9f);
                var dot = TacticalUiFactory.CreatePanel($"Dot_{i}", _spinnerRing, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), p, new Vector2(13f, 13f), new Color(1f, 1f, 1f, a), sprites != null ? sprites.circleMask : null);
                dot.raycastTarget = false;
            }

            TacticalUiFactory.CreateText("LoadingText", overlay.transform, "Loading...", 42f, Color.white, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-120f, -52f), new Vector2(360f, 58f), false);

            _loadingOverlay.SetActive(false);
        }

        public void RefreshLobbyUi()
        {
            var d = PlayerProfile.Data;
            if (_cashText != null) _cashText.text = d.cash.ToString();
            if (_playerNameText != null) _playerNameText.text = d.playerName;
            if (_seasonTitleText != null) _seasonTitleText.text = $"SEASON 1\n<size=24>{d.seasonLevel}/28</size>";
            if (_seasonXpText != null) _seasonXpText.text = $"{d.seasonXp}/200";
            if (_seasonFillBar != null) _seasonFillBar.fillAmount = Mathf.Clamp01(d.seasonXp / 200f);

            // Equipped gun icon
            if (_equippedGunPreviewIcon != null && sprites != null && sprites.allWeapons != null)
            {
                foreach (var w in sprites.allWeapons)
                {
                    if (w != null && w.weaponId == d.equippedPrimary && w.hudIcon != null)
                    {
                        _equippedGunPreviewIcon.sprite = w.hudIcon;
                        break;
                    }
                }
            }

            // Missions
            for (int i = 0; i < 3 && i < d.missions.Count; i++)
            {
                var m = d.missions[i];
                Transform card = _missionProgTexts[i] != null ? _missionProgTexts[i].transform.parent.parent : null;
                if (card != null)
                {
                    var t = card.Find("MissionTitle")?.GetComponent<Text>();
                    if (t != null) t.text = m.title;
                }
                if (_missionProgTexts[i] != null) _missionProgTexts[i].text = $"{m.current}/{m.target}";
                if (_missionProgBars[i] != null) _missionProgBars[i].fillAmount = m.target > 0 ? Mathf.Clamp01((float)m.current / m.target) : 1f;
                if (_missionRewardLabels[i] != null)
                {
                    if (m.claimed)
                    {
                        _missionRewardLabels[i].text = "DONE";
                        _missionRewardLabels[i].color = new Color(0.55f, 0.85f, 0.60f);
                    }
                    else if (m.current >= m.target)
                    {
                        _missionRewardLabels[i].text = $"CLAIM\n${m.cashReward}";
                        _missionRewardLabels[i].color = new Color(1f, 0.85f, 0.20f);
                    }
                    else
                    {
                        _missionRewardLabels[i].text = $"${m.cashReward}";
                        _missionRewardLabels[i].color = new Color(0.75f, 0.95f, 0.78f);
                    }
                }
            }

            // Daily reward card highlights
            bool canClaim = PlayerProfile.CanClaimDailyReward();
            for (int i = 0; i < 7; i++)
            {
                if (_dailyCardBorders[i] == null) continue;
                if (i < d.dailyRewardIndex)
                    _dailyCardBorders[i].color = new Color(0.22f, 0.55f, 0.28f, 0.85f);
                else if (i == d.dailyRewardIndex && canClaim)
                    _dailyCardBorders[i].color = new Color(0.35f, 0.98f, 0.45f, 1f); // Bright green active border matching 00:00!
                else
                    _dailyCardBorders[i].color = new Color(0.32f, 0.34f, 0.36f, 0.90f);
            }
            if (_dailyClaimButton != null) _dailyClaimButton.interactable = canClaim;
            if (_dailyStatusText != null)
                _dailyStatusText.text = canClaim ? $"Day {d.dailyRewardIndex + 1} reward is ready to claim!" : "Come back tomorrow for your next Daily Reward!";
        }

        public void Refresh3DSoldierWeapon()
        {
            if (soldierWeaponSocket == null || sprites == null || sprites.allWeapons == null) return;
            if (_spawnedSoldierGun != null)
            {
                if (Application.isPlaying) Destroy(_spawnedSoldierGun);
                else DestroyImmediate(_spawnedSoldierGun);
            }
            for (int i = soldierWeaponSocket.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(soldierWeaponSocket.GetChild(i).gameObject);
                else DestroyImmediate(soldierWeaponSocket.GetChild(i).gameObject);
            }

            WeaponConfig chosen = null;
            foreach (var w in sprites.allWeapons)
            {
                if (w != null && w.weaponId == PlayerProfile.Data.equippedPrimary)
                {
                    chosen = w;
                    break;
                }
            }
            if (chosen == null && sprites.allWeapons.Length > 0) chosen = sprites.allWeapons[0];

            if (chosen != null && chosen.modelPrefab != null)
            {
                _spawnedSoldierGun = Instantiate(chosen.modelPrefab, soldierWeaponSocket);
                _spawnedSoldierGun.transform.localPosition = Vector3.zero;
                _spawnedSoldierGun.transform.localRotation = Quaternion.identity;
                // Hide FPS-only arms child if present on ViewModel prefab so third-person SWAT holds just the rifle!
                Transform arms = _spawnedSoldierGun.transform.Find("TacticalForearms");
                if (arms != null) arms.gameObject.SetActive(false);
            }
        }

        private void ShowToast(string msg)
        {
            if (_toastText != null)
            {
                _toastText.text = msg;
                _toastTimer = 3.2f;
            }
        }

        public void StartOfflineMatchTransition()
        {
            if (LanSessionManager.HasInstance && LanSessionManager.Instance.SessionState != LanSessionState.InMatch)
            {
                LanSessionManager.Instance.Disconnect();
            }
            StartMatchTransition();
        }

        public void StartMatchTransition()
        {
            SoundPlayer.PlayUiClick();
            if (_loadingOverlay != null && !_loadingOverlay.activeSelf)
            {
                _loadingOverlay.SetActive(true);
                StartCoroutine(LoadMatchAsyncRoutine());
            }
        }

        private IEnumerator LoadMatchAsyncRoutine()
        {
            // Show smooth spinning loader for ~0.9s just like frames 00:03-00:07, then activate match scene
            float minDisplay = 0.85f;
            float start = Time.unscaledTime;
            AsyncOperation op = SceneManager.LoadSceneAsync(matchSceneName);
            if (op == null) yield break;
            op.allowSceneActivation = false;

            while (op.progress < 0.9f || (Time.unscaledTime - start) < minDisplay)
            {
                yield return null;
            }

            op.allowSceneActivation = true;
        }
    }
}

