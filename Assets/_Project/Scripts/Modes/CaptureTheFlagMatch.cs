using System;
using System.Collections;
using System.Collections.Generic;
using CombatStrike.Core;
using CombatStrike.Networking;
using CombatStrike.Player;
using CombatStrike.Weapons;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace CombatStrike.Modes
{
    public enum MatchPhase
    {
        IntroFlyover = 0,
        InProgress = 1,
        Ended = 2
    }

    public class CaptureTheFlagMatch : MonoBehaviour
    {
        public static CaptureTheFlagMatch Instance { get; private set; }

        [Header("Match Settings")]
        public float introFlyoverDuration = 1.9f;
        public float matchDurationSeconds = 240f;
        public int scoreToWin = 3;
        public float respawnDelay = 3.0f;

        [Header("Scene References")]
        public Camera introFlyoverCamera;
        public CombatActor localPlayer;
        public CTFFlag blueFlag;
        public CTFFlag redFlag;
        public CTFFlagBase blueBase;
        public CTFFlagBase redBase;
        public Transform[] blueSpawnPoints;
        public Transform[] redSpawnPoints;
        public Transform[] midTacticalWaypoints;

        public MatchPhase Phase { get; private set; } = MatchPhase.IntroFlyover;
        public float TimeRemaining { get; private set; }
        public int BlueScore { get; private set; }
        public int RedScore { get; private set; }
        public float LocalRespawnRemaining { get; private set; }
        public bool IsPaused { get; private set; }

        public event Action<MatchPhase> OnPhaseChanged;
        public event Action<int, int> OnScoreChanged;
        public event Action<string, Color> OnMatchFeedEvent;

        private Vector3 _flyoverStartPos;
        private Quaternion _flyoverStartRot;
        private bool _resultsRecorded;

        private void Awake()
        {
            Instance = this;
            if (localPlayer == null)
            {
                foreach (var a in FindObjectsByType<CombatActor>())
                {
                    if (a != null && a.isLocalPlayer) { localPlayer = a; break; }
                }
            }
            PlayerProfile.Load();
            matchDurationSeconds = Mathf.Clamp(PlayerProfile.Data.matchMinutes, 2, 10) * 60f;
            scoreToWin = Mathf.Clamp(PlayerProfile.Data.scoreToWin, 1, 10);
            TimeRemaining = matchDurationSeconds;
        }

        private void Start()
        {
            PlayerHealth.OnAnyActorKilled += HandleAnyActorKilled;
            CTFFlag.OnFlagAnnouncement += HandleFlagAnnouncement;

            if (localPlayer != null)
            {
                localPlayer.displayName = PlayerProfile.Data.playerName;
            }

            StartCoroutine(MatchIntroRoutine());
        }

        private void OnDestroy()
        {
            PlayerHealth.OnAnyActorKilled -= HandleAnyActorKilled;
            CTFFlag.OnFlagAnnouncement -= HandleFlagAnnouncement;
            Time.timeScale = 1f;
            if (Instance == this) Instance = null;
        }

        private IEnumerator MatchIntroRoutine()
        {
            Phase = MatchPhase.IntroFlyover;
            SetLocalPlayerControl(false);

            if (introFlyoverCamera != null)
            {
                introFlyoverCamera.gameObject.SetActive(true);
                _flyoverStartPos = introFlyoverCamera.transform.position;
                _flyoverStartRot = introFlyoverCamera.transform.rotation;
            }

            OnPhaseChanged?.Invoke(Phase);

            var actors = new List<CombatActor>(CombatActor.ActiveActors);
            if (localPlayer != null)
                EmitFeed($"{localPlayer.displayName} Joined the match", new Color(0.92f, 0.58f, 0.34f));

            float elapsed = 0f;
            int joinIdx = 0;
            while (elapsed < introFlyoverDuration)
            {
                elapsed += Time.deltaTime;
                if (introFlyoverCamera != null)
                {
                    introFlyoverCamera.transform.position = _flyoverStartPos + introFlyoverCamera.transform.right * (elapsed * 1.4f) + introFlyoverCamera.transform.forward * (elapsed * 1.8f);
                    introFlyoverCamera.transform.rotation = _flyoverStartRot;
                }

                if (joinIdx < actors.Count && elapsed > 0.25f * (joinIdx + 1))
                {
                    var a = actors[joinIdx];
                    if (a != null && a != localPlayer)
                        EmitFeed($"{a.displayName} Joined the match", new Color(0.86f, 0.88f, 0.90f));
                    joinIdx++;
                }

                yield return null;
            }

            if (introFlyoverCamera != null)
                introFlyoverCamera.gameObject.SetActive(false);

            Phase = MatchPhase.InProgress;
            SetLocalPlayerControl(true);
            LockCursor(true);
            OnPhaseChanged?.Invoke(Phase);

            while (joinIdx < actors.Count)
            {
                yield return new WaitForSeconds(0.55f);
                if (joinIdx < actors.Count && actors[joinIdx] != null && actors[joinIdx] != localPlayer)
                    EmitFeed($"{actors[joinIdx].displayName} Joined the match", new Color(0.86f, 0.88f, 0.90f));
                joinIdx++;
            }
        }

        private void Update()
        {
            if (Phase != MatchPhase.InProgress) return;

            if (localPlayer != null)
            {
                var input = localPlayer.GetComponent<PlayerInputReader>();
                if (input != null && input.PausePressed)
                {
                    SetPaused(!IsPaused);
                }
            }

            if (IsPaused) return;

            // Re-lock cursor on click in WebGL / standalone during active gameplay
            if (Cursor.lockState != CursorLockMode.Locked && Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            {
                LockCursor(true);
            }

            TimeRemaining -= Time.deltaTime;
            if (TimeRemaining <= 0f)
            {
                TimeRemaining = 0f;
                if (!LanSessionManager.IsClientInMultiplayer)
                    EndMatch();
            }
        }

        public void ConfigureMultiplayerRules(float durationSeconds, int targetScore)
        {
            matchDurationSeconds = Mathf.Max(60f, durationSeconds);
            scoreToWin = Mathf.Clamp(targetScore, 1, 10);
            TimeRemaining = matchDurationSeconds;
        }

        public void ApplyNetworkMatchSync(MatchPhase hostPhase, float hostTimeRemaining, int hostBlueScore, int hostRedScore)
        {
            TimeRemaining = Mathf.Max(0f, hostTimeRemaining);
            if (BlueScore != hostBlueScore || RedScore != hostRedScore)
            {
                BlueScore = hostBlueScore;
                RedScore = hostRedScore;
                OnScoreChanged?.Invoke(BlueScore, RedScore);
            }
            if (hostPhase == MatchPhase.Ended && Phase != MatchPhase.Ended)
            {
                EndMatch();
            }
        }

        public void SetPaused(bool paused)
        {
            if (Phase == MatchPhase.Ended) paused = false;
            IsPaused = paused;
            Time.timeScale = (paused && !LanSessionManager.IsMultiplayerActive) ? 0f : 1f;
            if (localPlayer != null)
            {
                var input = localPlayer.GetComponent<PlayerInputReader>();
                if (input != null) input.InputBlocked = paused;
            }
            LockCursor(!paused);
        }

        private void SetLocalPlayerControl(bool active)
        {
            if (localPlayer == null) return;
            var input = localPlayer.GetComponent<PlayerInputReader>();
            if (input != null) input.InputBlocked = !active;

            var look = localPlayer.GetComponent<PlayerLook>();
            if (look != null && look.worldCamera != null)
                look.worldCamera.gameObject.SetActive(active);
        }

        public static void LockCursor(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        public void AddFlagCapture(Team scoringTeam, CombatActor scorer)
        {
            if (Phase != MatchPhase.InProgress) return;

            if (scoringTeam == Team.Blue) BlueScore++;
            else RedScore++;

            if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                SoundPlayer.Play2D(SoundPlayer.Instance.bank.flagCaptureClip, 0.95f, 0.01f);

            Color c = scoringTeam == Team.Blue ? new Color(0.35f, 0.78f, 1f) : new Color(1f, 0.42f, 0.36f);
            EmitFeed($"{scorer.displayName} CAPTURED THE FLAG for {scoringTeam.ToString().ToUpper()}!", c);

            if (scorer == localPlayer)
                PlayerProfile.RecordPlayerKill();

            OnScoreChanged?.Invoke(BlueScore, RedScore);

            if (BlueScore >= scoreToWin || RedScore >= scoreToWin)
            {
                EndMatch();
            }
        }

        private void HandleFlagAnnouncement(string msg, Color col)
        {
            EmitFeed(msg, col);
        }

        private void HandleAnyActorKilled(CombatActor victim, CombatActor killer, string weapon, bool headshot)
        {
            if (killer != null && localPlayer != null && killer == localPlayer && victim != localPlayer)
            {
                PlayerProfile.RecordPlayerKill();
            }

            if (victim != null && victim.isLocalPlayer)
            {
                StartCoroutine(RespawnLocalPlayerRoutine());
            }
        }

        private IEnumerator RespawnLocalPlayerRoutine()
        {
            LocalRespawnRemaining = respawnDelay;
            var input = localPlayer.GetComponent<PlayerInputReader>();
            if (input != null) input.InputBlocked = true;

            while (LocalRespawnRemaining > 0f && Phase == MatchPhase.InProgress)
            {
                LocalRespawnRemaining -= Time.deltaTime;
                yield return null;
            }
            LocalRespawnRemaining = 0f;

            if (Phase != MatchPhase.InProgress || localPlayer == null) yield break;

            Transform sp = ChooseSafestSpawnPoint(localPlayer.team);
            localPlayer.health.RespawnAt(sp.position, sp.rotation, 2.0f);

            var wc = localPlayer.GetComponent<FPSWeaponController>();
            if (wc != null) wc.RefillAllAmmoOnRespawn();

            if (input != null && !IsPaused) input.InputBlocked = false;
        }

        public Transform ChooseSafestSpawnPoint(Team team)
        {
            Transform[] pool = team == Team.Blue ? blueSpawnPoints : redSpawnPoints;
            if (pool == null || pool.Length == 0) return transform;

            Transform best = pool[0];
            float bestMinEnemyDist = -1f;

            for (int i = 0; i < pool.Length; i++)
            {
                Transform candidate = pool[i];
                if (candidate == null) continue;

                float nearestEnemy = 999f;
                for (int k = 0; k < CombatActor.ActiveActors.Count; k++)
                {
                    var a = CombatActor.ActiveActors[k];
                    if (a == null || a.team == team || a.health == null || a.health.IsDead) continue;
                    float d = Vector3.Distance(candidate.position, a.transform.position);
                    if (d < nearestEnemy) nearestEnemy = d;
                }

                nearestEnemy += UnityEngine.Random.Range(0f, 3.5f);
                if (nearestEnemy > bestMinEnemyDist)
                {
                    bestMinEnemyDist = nearestEnemy;
                    best = candidate;
                }
            }
            return best;
        }

        public void EndMatch()
        {
            if (Phase == MatchPhase.Ended) return;
            Time.timeScale = 1f;
            IsPaused = false;
            Phase = MatchPhase.Ended;

            if (localPlayer != null)
            {
                var input = localPlayer.GetComponent<PlayerInputReader>();
                if (input != null) input.InputBlocked = true;
            }

            if (!_resultsRecorded)
            {
                _resultsRecorded = true;
                bool playerWon = localPlayer != null && localPlayer.team == Team.Red
                    ? (RedScore >= BlueScore)
                    : (BlueScore >= RedScore);
                int caps = localPlayer != null ? localPlayer.captures : 0;
                PlayerProfile.RecordMatchCompleted(playerWon, caps);
            }

            LockCursor(false);
            OnPhaseChanged?.Invoke(Phase);
        }

        public void EmitFeed(string message, Color color)
        {
            OnMatchFeedEvent?.Invoke(message, color);
        }

        public void RestartMatch()
        {
            if (LanSessionManager.IsMultiplayerActive)
            {
                LanSessionManager.Instance.RequestRematch();
                return;
            }
            Time.timeScale = 1f;
            ObjectPool.ClearAll();
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        public void ReturnToMainMenu()
        {
            if (LanSessionManager.HasInstance)
            {
                LanSessionManager.Instance.Disconnect();
            }
            Time.timeScale = 1f;
            LockCursor(false);
            ObjectPool.ClearAll();
            SceneManager.LoadScene("MainMenu");
        }
    }
}

