using System;
using System.Collections;
using CombatStrike.AI;
using CombatStrike.Core;
using CombatStrike.Modes;
using CombatStrike.Player;
using CombatStrike.Weapons;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace CombatStrike.Networking
{
    public enum LanRole
    {
        None = 0,
        Host = 1,
        Client = 2
    }

    public enum LanSessionState
    {
        Offline = 0,
        Connecting = 1,
        HostingWaiting = 2,
        JoinedWaitingStart = 3,
        InMatch = 4
    }

    /// <summary>
    /// Persistent LAN 1v1 session coordinator.
    /// Runs alongside offline Single-Player 5v5 mode without modifying Map_DesertTown.unity.
    /// </summary>
    public class LanSessionManager : MonoBehaviour
    {
        public const int DefaultWsPort = 7777;
        public const string MatchSceneName = "Map_DesertTown";

        private static LanSessionManager _instance;
        public static LanSessionManager Instance
        {
            get
            {
                if (_instance == null)
                {
                    var go = new GameObject("LanSessionManager");
                    _instance = go.AddComponent<LanSessionManager>();
                    DontDestroyOnLoad(go);
                }
                return _instance;
            }
        }

        public static bool HasInstance => _instance != null;
        public static bool IsMultiplayerActive => _instance != null && _instance.Role != LanRole.None && _instance.SessionState == LanSessionState.InMatch;
        public static bool IsHostInMultiplayer => IsMultiplayerActive && _instance.Role == LanRole.Host;
        public static bool IsClientInMultiplayer => IsMultiplayerActive && _instance.Role == LanRole.Client;

        public LanRole Role { get; private set; } = LanRole.None;
        public LanSessionState SessionState { get; private set; } = LanSessionState.Offline;
        public Team LocalTeam => Role == LanRole.Client ? Team.Red : Team.Blue;
        public Team RemoteTeam => Role == LanRole.Client ? Team.Blue : Team.Red;

        public string HostIp { get; private set; } = "127.0.0.1";
        public string PeerName { get; private set; } = "OPPONENT";
        public string StatusMessage { get; private set; } = "";
        public string[] ServerLanIps { get; private set; } = Array.Empty<string>();
        public int MatchMinutes { get; private set; } = 4;
        public int ScoreToWin { get; private set; } = 3;

        public event Action<string> OnStatusChanged;
        public event Action<string> OnErrorReceived;
        public event Action OnLobbyReadyToLaunch;

        private LanWebSocketClient _ws;
        private LanRole _pendingRole;
        private string _pendingName;
        private int _pendingMinutes;
        private int _pendingScoreToWin;

        // Active match references
        private CombatActor _localActor;
        private PlayerMotor _localMotor;
        private PlayerLook _localLook;
        private PlayerHealth _localHealth;
        private FPSWeaponController _localWeapons;
        private CaptureTheFlagMatch _match;
        private RemoteNetworkPlayer _remotePlayer;
        private GameObject _templateBotBlue;
        private GameObject _templateBotRed;

        private float _nextStateSendAt;
        private float _nextMatchSyncAt;
        private float _nextFlagSyncAt;
        private float _nextPingAt;
        private int _lastSentBlueState = -1;
        private int _lastSentRedState = -1;
        private bool _sceneHooked;

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }
            _instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnhookMatchObjects();
            _ws?.Dispose();
            if (_instance == this) _instance = null;
        }

        public void StartHosting1v1(string hostIp, string playerName, int matchMinutes, int scoreToWin)
        {
            Disconnect();
            HostIp = string.IsNullOrWhiteSpace(hostIp) ? "127.0.0.1" : hostIp.Trim();
            _pendingRole = LanRole.Host;
            _pendingName = string.IsNullOrWhiteSpace(playerName) ? "PLAYER 1818" : playerName.Trim();
            _pendingMinutes = Mathf.Clamp(matchMinutes, 2, 10);
            _pendingScoreToWin = Mathf.Clamp(scoreToWin, 1, 10);

            Role = LanRole.Host;
            MatchMinutes = _pendingMinutes;
            ScoreToWin = _pendingScoreToWin;

            ConnectWebSocket($"ws://{HostIp}:{DefaultWsPort}", "Connecting to local 1v1 server...");
        }

        public void Join1v1(string hostIp, string playerName)
        {
            Disconnect();
            HostIp = string.IsNullOrWhiteSpace(hostIp) ? LanWebSocketClient.GetDefaultHostAddress() : hostIp.Trim();
            _pendingRole = LanRole.Client;
            _pendingName = string.IsNullOrWhiteSpace(playerName) ? "CHALLENGER" : playerName.Trim();

            Role = LanRole.Client;
            ConnectWebSocket($"ws://{HostIp}:{DefaultWsPort}", $"Connecting to {HostIp}:{DefaultWsPort}...");
        }

        public void Disconnect()
        {
            UnhookMatchObjects();
            if (_ws != null)
            {
                if (_ws.State == WsConnectionState.Open)
                {
                    _ws.Send("{\"type\":\"leave\"}");
                }
                _ws.OnOpened -= HandleWsOpened;
                _ws.OnMessage -= HandleWsMessage;
                _ws.OnError -= HandleWsError;
                _ws.OnClosed -= HandleWsClosed;
                _ws.Close();
                _ws.Dispose();
                _ws = null;
            }

            Role = LanRole.None;
            _pendingRole = LanRole.None;
            SessionState = LanSessionState.Offline;
            PeerName = "OPPONENT";
            SetStatus("Disconnected.");
        }

        private void ConnectWebSocket(string url, string status)
        {
            SessionState = LanSessionState.Connecting;
            SetStatus(status);

            _ws = new LanWebSocketClient();
            _ws.OnOpened += HandleWsOpened;
            _ws.OnMessage += HandleWsMessage;
            _ws.OnError += HandleWsError;
            _ws.OnClosed += HandleWsClosed;
            _ws.Connect(url);
        }

        private void HandleWsOpened()
        {
            _nextPingAt = Time.unscaledTime + 5f;
            if (_pendingRole == LanRole.Host)
            {
                var msg = new NetHostCreateMsg
                {
                    name = _pendingName,
                    matchMinutes = _pendingMinutes,
                    scoreToWin = _pendingScoreToWin
                };
                _ws.Send(JsonUtility.ToJson(msg));
            }
            else if (_pendingRole == LanRole.Client)
            {
                var msg = new NetJoinRoomMsg { name = _pendingName };
                _ws.Send(JsonUtility.ToJson(msg));
            }
        }

        private void HandleWsError(string err)
        {
            string msg = string.IsNullOrEmpty(err)
                ? $"Could not reach 1v1 server at {HostIp}:{DefaultWsPort}."
                : err;
            SessionState = LanSessionState.Offline;
            Role = LanRole.None;
            SetStatus("Connection failed.");
            OnErrorReceived?.Invoke(msg);
        }

        private void HandleWsClosed()
        {
            if (SessionState != LanSessionState.Offline)
            {
                bool wasInMatch = SessionState == LanSessionState.InMatch;
                SessionState = LanSessionState.Offline;
                Role = LanRole.None;
                SetStatus("Disconnected from 1v1 server.");
                if (wasInMatch && _match != null)
                {
                    _match.EmitFeed("LAN connection lost!", new Color(1f, 0.42f, 0.36f));
                }
            }
        }

        private void Update()
        {
            if (_ws == null) return;
            _ws.Poll();

            if (_ws != null && _ws.State == WsConnectionState.Open && Time.unscaledTime >= _nextPingAt)
            {
                _nextPingAt = Time.unscaledTime + 5f;
                _ws.Send("{\"type\":\"ping\"}");
            }

            if (SessionState == LanSessionState.InMatch && _sceneHooked && _localActor != null && _ws != null && _ws.State == WsConnectionState.Open)
            {
                if (Time.unscaledTime >= _nextStateSendAt)
                {
                    _nextStateSendAt = Time.unscaledTime + (1f / 30f);
                    SendLocalState();
                }

                if (Role == LanRole.Host && _match != null)
                {
                    if (Time.unscaledTime >= _nextMatchSyncAt)
                    {
                        _nextMatchSyncAt = Time.unscaledTime + 0.5f;
                        SendMatchSync();
                    }
                    if (Time.unscaledTime >= _nextFlagSyncAt)
                    {
                        _nextFlagSyncAt = Time.unscaledTime + 0.2f;
                        CheckAndSendFlagSync(null, -1, false);
                    }
                }
            }
        }

        private void HandleWsMessage(string raw)
        {
            NetBaseMsg baseMsg;
            try
            {
                baseMsg = JsonUtility.FromJson<NetBaseMsg>(raw);
            }
            catch
            {
                return;
            }
            if (baseMsg == null || string.IsNullOrEmpty(baseMsg.type)) return;

            switch (baseMsg.type)
            {
                case "pong":
                    return;

                case "error":
                    SetStatus(baseMsg.message);
                    OnErrorReceived?.Invoke(baseMsg.message);
                    Disconnect();
                    return;

                case "hosted":
                    SessionState = LanSessionState.HostingWaiting;
                    ServerLanIps = baseMsg.lanIps ?? Array.Empty<string>();
                    string ipLabel = ServerLanIps.Length > 0 ? ServerLanIps[0] : HostIp;
                    SetStatus($"1v1 Lobby Ready (1/2) — Share: http://{ipLabel}/game");
                    return;

                case "joined":
                    SessionState = LanSessionState.JoinedWaitingStart;
                    PeerName = string.IsNullOrEmpty(baseMsg.hostName) ? "HOST" : baseMsg.hostName;
                    MatchMinutes = Mathf.Clamp(baseMsg.matchMinutes, 2, 10);
                    ScoreToWin = Mathf.Clamp(baseMsg.scoreToWin, 1, 10);
                    SetStatus($"Joined {PeerName}'s 1v1 lobby! Starting match...");
                    return;

                case "peer_joined":
                    PeerName = string.IsNullOrEmpty(baseMsg.peerName) ? "CHALLENGER" : baseMsg.peerName;
                    SetStatus($"{PeerName} joined! Launching 1v1 match...");
                    return;

                case "start_match":
                    MatchMinutes = Mathf.Clamp(baseMsg.matchMinutes, 2, 10);
                    ScoreToWin = Mathf.Clamp(baseMsg.scoreToWin, 1, 10);
                    PeerName = Role == LanRole.Host
                        ? (string.IsNullOrEmpty(baseMsg.clientName) ? "CHALLENGER" : baseMsg.clientName)
                        : (string.IsNullOrEmpty(baseMsg.hostName) ? "HOST" : baseMsg.hostName);
                    SessionState = LanSessionState.InMatch;
                    SetStatus($"1v1 Match Starting vs {PeerName}!");
                    OnLobbyReadyToLaunch?.Invoke();
                    return;

                case "peer_left":
                    if (SessionState == LanSessionState.InMatch && _match != null)
                    {
                        _match.EmitFeed($"{PeerName} left the 1v1 match.", new Color(1f, 0.45f, 0.35f));
                        if (_remotePlayer != null) _remotePlayer.gameObject.SetActive(false);
                    }
                    else
                    {
                        SetStatus(string.IsNullOrEmpty(baseMsg.message) ? "Opponent disconnected." : baseMsg.message);
                    }
                    return;

                case "state":
                    if (_remotePlayer != null)
                    {
                        var st = JsonUtility.FromJson<NetPlayerStateMsg>(raw);
                        if (st != null) _remotePlayer.ApplyState(st);
                    }
                    return;

                case "fire":
                    if (_remotePlayer != null)
                    {
                        var fm = JsonUtility.FromJson<NetFireMsg>(raw);
                        if (fm != null) _remotePlayer.PlayRemoteFire(fm);
                    }
                    return;

                case "reload":
                    _remotePlayer?.PlayRemoteReload();
                    return;

                case "hit":
                    ApplyIncomingHit(JsonUtility.FromJson<NetHitMsg>(raw));
                    return;

                case "hp":
                    ApplyIncomingHp(JsonUtility.FromJson<NetHpMsg>(raw));
                    return;

                case "kill":
                    ApplyIncomingKill(JsonUtility.FromJson<NetKillMsg>(raw));
                    return;

                case "grenade":
                    SpawnRemoteGrenade(JsonUtility.FromJson<NetGrenadeMsg>(raw));
                    return;

                case "flag":
                    if (Role == LanRole.Client)
                        ApplyIncomingFlagSync(JsonUtility.FromJson<NetFlagSyncMsg>(raw));
                    return;

                case "match_sync":
                    if (Role == LanRole.Client)
                        ApplyIncomingMatchSync(JsonUtility.FromJson<NetMatchSyncMsg>(raw));
                    return;

                case "rematch":
                    if (_match != null && SceneManager.GetActiveScene().name == MatchSceneName)
                    {
                        Time.timeScale = 1f;
                        ObjectPool.ClearAll();
                        SceneManager.LoadScene(MatchSceneName);
                    }
                    return;
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            UnhookMatchObjects();

            if (scene.name != MatchSceneName)
            {
                if (scene.name == "MainMenu" && Role != LanRole.None)
                {
                    Disconnect();
                }
                return;
            }

            if (Role == LanRole.None || SessionState != LanSessionState.InMatch)
                return;

            Setup1v1ArenaImmediate();
        }

        private void Setup1v1ArenaImmediate()
        {
            _match = CaptureTheFlagMatch.Instance ?? FindAnyObjectByType<CaptureTheFlagMatch>();
            if (_match == null || _match.localPlayer == null)
            {
                Debug.LogError("[LanSessionManager] Map_DesertTown missing CaptureTheFlagMatch or localPlayer.");
                return;
            }

            _localActor = _match.localPlayer;
            _localMotor = _localActor.GetComponent<PlayerMotor>();
            _localLook = _localActor.GetComponent<PlayerLook>();
            _localHealth = _localActor.GetComponent<PlayerHealth>();
            _localWeapons = _localActor.GetComponent<FPSWeaponController>();

            // Apply synced match duration & score target
            _match.ConfigureMultiplayerRules(MatchMinutes * 60f, ScoreToWin);

            // Configure local player team (Host=Blue, Client=Red) & position at team spawn
            Team myTeam = LocalTeam;
            _localActor.team = myTeam;
            Transform mySpawn = (myTeam == Team.Blue ? _match.blueSpawnPoints : _match.redSpawnPoints)?[0];
            if (mySpawn != null && _localHealth != null)
            {
                _localHealth.RespawnAt(mySpawn.position, mySpawn.rotation, 0f);
            }

            // Pick a Blue bot & Red bot as templates BEFORE disabling all 9 AI bots
            var bots = FindObjectsByType<TacticalBotAI>();
            _templateBotBlue = null;
            _templateBotRed = null;
            foreach (var b in bots)
            {
                var ba = b.GetComponent<CombatActor>();
                if (ba != null)
                {
                    if (ba.team == Team.Blue && _templateBotBlue == null) _templateBotBlue = b.gameObject;
                    if (ba.team == Team.Red && _templateBotRed == null) _templateBotRed = b.gameObject;
                }
            }

            // Clone remote real-player SWAT avatar from opposing team template
            Team oppTeam = RemoteTeam;
            GameObject template = oppTeam == Team.Blue ? _templateBotBlue : _templateBotRed;
            if (template == null) template = _templateBotRed ?? _templateBotBlue;

            // Disable all 9 AI bots for Pure 1v1 Duel
            foreach (var b in bots)
            {
                b.gameObject.SetActive(false);
            }

            if (template != null)
            {
                GameObject remoteGo = Instantiate(template);
                remoteGo.name = $"RemotePlayer_{oppTeam}_{PeerName}";
                Transform gpBots = template.transform.parent;
                if (gpBots != null) remoteGo.transform.SetParent(gpBots, true);

                Transform oppSpawn = (oppTeam == Team.Blue ? _match.blueSpawnPoints : _match.redSpawnPoints)?[0];
                if (oppSpawn != null)
                    remoteGo.transform.SetPositionAndRotation(oppSpawn.position, oppSpawn.rotation);

                remoteGo.SetActive(true);
                _remotePlayer = remoteGo.AddComponent<RemoteNetworkPlayer>();
                _remotePlayer.InitializeFromClonedBot(
                    PeerName,
                    oppTeam,
                    _localWeapons != null ? _localWeapons.availableWeapons : null,
                    _localWeapons != null ? _localWeapons.tracerMaterial : null,
                    _localWeapons != null ? _localWeapons.bulletDecalPrefab : null);
            }

            HookMatchObjects();
            _sceneHooked = true;
            _lastSentBlueState = -1;
            _lastSentRedState = -1;
            _nextStateSendAt = 0f;
            _nextMatchSyncAt = 0f;
            _nextFlagSyncAt = 0f;

            _match.EmitFeed($"LAN 1v1 DUEL: {_localActor.displayName} ({myTeam}) vs {PeerName} ({oppTeam})", new Color(0.98f, 0.82f, 0.30f));
        }

        private void HookMatchObjects()
        {
            if (_localWeapons != null)
            {
                _localWeapons.OnLocalWeaponFired += HandleLocalWeaponFired;
                _localWeapons.OnLocalReloadStarted += HandleLocalReloadStarted;
                _localWeapons.OnLocalGrenadeThrown += HandleLocalGrenadeThrown;
            }
            if (_localHealth != null)
            {
                _localHealth.OnStatsChanged += HandleLocalStatsChanged;
                _localHealth.OnKilled += HandleLocalPlayerKilled;
            }
        }

        private void UnhookMatchObjects()
        {
            _sceneHooked = false;
            if (_localWeapons != null)
            {
                _localWeapons.OnLocalWeaponFired -= HandleLocalWeaponFired;
                _localWeapons.OnLocalReloadStarted -= HandleLocalReloadStarted;
                _localWeapons.OnLocalGrenadeThrown -= HandleLocalGrenadeThrown;
            }
            if (_localHealth != null)
            {
                _localHealth.OnStatsChanged -= HandleLocalStatsChanged;
                _localHealth.OnKilled -= HandleLocalPlayerKilled;
            }
        }

        // --- Outbound Events ---

        private void SendLocalState()
        {
            if (_localActor == null || _localHealth == null) return;
            float yaw = _localActor.transform.eulerAngles.y;
            float pitch = _localLook != null && _localLook.cameraPivot != null
                ? _localLook.cameraPivot.localEulerAngles.x
                : 0f;
            float spd = _localMotor != null ? _localMotor.NormalizedPlanarSpeed : 0f;
            bool crouch = _localMotor != null && _localMotor.IsCrouching;
            string wpn = _localWeapons != null && _localWeapons.ActiveSlot?.config != null
                ? _localWeapons.ActiveSlot.config.weaponId
                : "MCX";

            var msg = new NetPlayerStateMsg
            {
                x = _localActor.transform.position.x,
                y = _localActor.transform.position.y,
                z = _localActor.transform.position.z,
                yaw = yaw,
                pitch = pitch,
                spd = spd,
                crouch = crouch,
                dead = _localHealth.IsDead,
                wpn = wpn,
                hp = _localHealth.Health,
                arm = _localHealth.Armor
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        private void HandleLocalWeaponFired(Vector3 muzzlePos, Vector3 endPoint, Vector3 hitNormal, bool hitEnv, string weaponId)
        {
            if (_ws == null || _ws.State != WsConnectionState.Open) return;
            var msg = new NetFireMsg
            {
                mx = muzzlePos.x, my = muzzlePos.y, mz = muzzlePos.z,
                ex = endPoint.x, ey = endPoint.y, ez = endPoint.z,
                nx = hitNormal.x, ny = hitNormal.y, nz = hitNormal.z,
                env = hitEnv,
                wpn = weaponId
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        private void HandleLocalReloadStarted()
        {
            if (_ws == null || _ws.State != WsConnectionState.Open) return;
            _ws.Send("{\"type\":\"reload\"}");
        }

        private void HandleLocalGrenadeThrown(Vector3 spawnPos, Vector3 velocity)
        {
            if (_ws == null || _ws.State != WsConnectionState.Open) return;
            var msg = new NetGrenadeMsg
            {
                sx = spawnPos.x, sy = spawnPos.y, sz = spawnPos.z,
                vx = velocity.x, vy = velocity.y, vz = velocity.z
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        public void ReportDamageDealtToRemote(float damage, HitZone zone, string weaponName, Vector3 hitPoint)
        {
            if (_ws == null || _ws.State != WsConnectionState.Open) return;
            var msg = new NetHitMsg
            {
                dmg = damage,
                zone = (int)zone,
                wpn = weaponName,
                hx = hitPoint.x, hy = hitPoint.y, hz = hitPoint.z
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        private void HandleLocalStatsChanged(int hp, int armor)
        {
            if (_ws == null || _ws.State != WsConnectionState.Open || _localHealth == null) return;
            var msg = new NetHpMsg
            {
                hp = hp,
                arm = armor,
                dead = _localHealth.IsDead
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        private void HandleLocalPlayerKilled(CombatActor victim, CombatActor killer, string weaponName, bool headshot)
        {
            if (_ws == null || _ws.State != WsConnectionState.Open) return;
            var msg = new NetKillMsg
            {
                wpn = string.IsNullOrEmpty(weaponName) ? "RIFLE" : weaponName,
                hs = headshot
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        public void NotifyHostFlagEvent(string announcement, Team eventTeam, bool captureSfx)
        {
            if (!IsHostInMultiplayer || _ws == null || _ws.State != WsConnectionState.Open) return;
            CheckAndSendFlagSync(announcement, (int)eventTeam, captureSfx, force: true);
        }

        public void RequestRematch()
        {
            if (!IsMultiplayerActive || _ws == null || _ws.State != WsConnectionState.Open) return;
            _ws.Send("{\"type\":\"rematch\"}");
            Time.timeScale = 1f;
            ObjectPool.ClearAll();
            SceneManager.LoadScene(MatchSceneName);
        }

        private void SendMatchSync()
        {
            if (_match == null || _ws == null || _ws.State != WsConnectionState.Open) return;
            var msg = new NetMatchSyncMsg
            {
                phase = (int)_match.Phase,
                timeRemaining = _match.TimeRemaining,
                blueScore = _match.BlueScore,
                redScore = _match.RedScore
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        private void CheckAndSendFlagSync(string eventMsg, int eventTeam, bool playCaptureSfx, bool force = false)
        {
            if (_match == null || _match.blueFlag == null || _match.redFlag == null) return;

            int bState = EncodeFlagState(_match.blueFlag);
            int rState = EncodeFlagState(_match.redFlag);
            bool changed = force || bState != _lastSentBlueState || rState != _lastSentRedState || bState == 3 || rState == 3;
            if (!changed) return;

            _lastSentBlueState = bState;
            _lastSentRedState = rState;

            var msg = new NetFlagSyncMsg
            {
                blueState = bState,
                bx = _match.blueFlag.transform.position.x,
                by = _match.blueFlag.transform.position.y,
                bz = _match.blueFlag.transform.position.z,
                redState = rState,
                rx = _match.redFlag.transform.position.x,
                ry = _match.redFlag.transform.position.y,
                rz = _match.redFlag.transform.position.z,
                eventMsg = eventMsg ?? "",
                eventTeam = eventTeam,
                playCaptureSfx = playCaptureSfx
            };
            _ws.Send(JsonUtility.ToJson(msg));
        }

        private static int EncodeFlagState(CTFFlag f)
        {
            if (f.IsAtHome) return 0;
            if (f.Carrier != null) return f.Carrier.team == Team.Blue ? 1 : 2;
            return 3;
        }

        // --- Inbound Handlers ---

        private void ApplyIncomingHit(NetHitMsg msg)
        {
            if (msg == null || _localHealth == null || _localHealth.IsDead) return;
            CombatActor attacker = _remotePlayer != null ? _remotePlayer.Actor : null;
            HitZone zone = (HitZone)Mathf.Clamp(msg.zone, 0, 2);
            Vector3 hitPt = new Vector3(msg.hx, msg.hy, msg.hz);
            _localHealth.TakeDamage(msg.dmg, zone, attacker, string.IsNullOrEmpty(msg.wpn) ? "RIFLE" : msg.wpn, hitPt);
        }

        private void ApplyIncomingHp(NetHpMsg msg)
        {
            if (msg == null || _remotePlayer == null || _remotePlayer.Health == null) return;
            _remotePlayer.Health.SetNetworkHealth(msg.hp, msg.arm);
        }

        private void ApplyIncomingKill(NetKillMsg msg)
        {
            if (msg == null || _remotePlayer == null || _remotePlayer.Health == null) return;
            _remotePlayer.Health.ForceNetworkKill(_localActor, msg.wpn, msg.hs);
            if (_localActor != null)
                PlayerProfile.RecordPlayerKill();
        }

        private void SpawnRemoteGrenade(NetGrenadeMsg msg)
        {
            if (msg == null || _localWeapons == null || _localWeapons.grenadePrefab == null) return;
            Vector3 pos = new Vector3(msg.sx, msg.sy, msg.sz);
            Vector3 vel = new Vector3(msg.vx, msg.vy, msg.vz);
            FragGrenade g = Instantiate(_localWeapons.grenadePrefab, pos, Quaternion.identity);
            g.remoteVisualOnly = true;
            g.Arm(_remotePlayer != null ? _remotePlayer.Actor : null, vel);
        }

        private void ApplyIncomingMatchSync(NetMatchSyncMsg msg)
        {
            if (msg == null || _match == null) return;
            _match.ApplyNetworkMatchSync((MatchPhase)msg.phase, msg.timeRemaining, msg.blueScore, msg.redScore);
        }

        private void ApplyIncomingFlagSync(NetFlagSyncMsg msg)
        {
            if (msg == null || _match == null) return;
            ApplySingleFlagState(_match.blueFlag, msg.blueState, new Vector3(msg.bx, msg.by, msg.bz));
            ApplySingleFlagState(_match.redFlag, msg.redState, new Vector3(msg.rx, msg.ry, msg.rz));

            if (!string.IsNullOrEmpty(msg.eventMsg))
            {
                Color col = msg.eventTeam == 0
                    ? new Color(0.35f, 0.78f, 1f)
                    : (msg.eventTeam == 1 ? new Color(1f, 0.42f, 0.36f) : new Color(0.95f, 0.85f, 0.40f));
                _match.EmitFeed(msg.eventMsg, col);
            }

            if (msg.playCaptureSfx && SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
            {
                SoundPlayer.Play2D(SoundPlayer.Instance.bank.flagCaptureClip, 0.85f, 0.02f);
            }
        }

        private void ApplySingleFlagState(CTFFlag flag, int state, Vector3 pos)
        {
            if (flag == null) return;
            if (state == 0)
            {
                flag.NetworkSetHome();
            }
            else if (state == 1)
            {
                CombatActor carrier = LocalTeam == Team.Blue ? _localActor : _remotePlayer?.Actor;
                flag.NetworkSetCarried(carrier);
            }
            else if (state == 2)
            {
                CombatActor carrier = LocalTeam == Team.Red ? _localActor : _remotePlayer?.Actor;
                flag.NetworkSetCarried(carrier);
            }
            else
            {
                flag.NetworkSetDropped(pos);
            }
        }

        private void SetStatus(string msg)
        {
            StatusMessage = msg;
            OnStatusChanged?.Invoke(msg);
        }
    }
}
