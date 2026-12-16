using System;
using CombatStrike.Core;
using CombatStrike.Networking;
using CombatStrike.Player;
using UnityEngine;

namespace CombatStrike.Modes
{
    public class CTFFlag : MonoBehaviour
    {
        public Team flagTeam = Team.Blue;
        public Transform homeAnchor;
        public Transform flagClothMesh;
        public float autoReturnSeconds = 12f;

        public CombatActor Carrier { get; private set; }
        public bool IsAtHome { get; private set; } = true;
        public float DroppedTimeRemaining => (!IsAtHome && Carrier == null) ? Mathf.Max(0f, (_droppedAt + autoReturnSeconds) - Time.time) : 0f;

        private float _droppedAt;
        private Vector3 _clothBaseEuler;

        public static event Action<string, Color> OnFlagAnnouncement;

        private void Start()
        {
            if (flagClothMesh != null)
                _clothBaseEuler = flagClothMesh.localEulerAngles;
            SnapHome();
        }

        private void Update()
        {
            // Gentle desert wind wave on flag cloth
            if (flagClothMesh != null)
            {
                float waveY = Mathf.Sin(Time.time * 5.2f + (flagTeam == Team.Blue ? 0f : 1.7f)) * 9f;
                float waveZ = Mathf.Cos(Time.time * 3.8f) * 3.5f;
                flagClothMesh.localRotation = Quaternion.Euler(_clothBaseEuler.x, _clothBaseEuler.y + waveY, _clothBaseEuler.z + waveZ);
            }

            if (Carrier != null)
            {
                if (Carrier.health == null || Carrier.health.IsDead)
                {
                    if (!LanSessionManager.IsClientInMultiplayer)
                        DropFlag();
                    return;
                }
                // Ride on carrier's back so both FPS player and bots carry visibly without blocking FPS camera
                Vector3 backOffset = -Carrier.transform.forward * 0.36f + Vector3.up * 0.65f;
                transform.position = Carrier.transform.position + backOffset;
                transform.rotation = Carrier.transform.rotation;
                return;
            }

            if (LanSessionManager.IsClientInMultiplayer) return;

            // Host-side proximity check so remote kinematic players also pick up/return flags reliably
            if (LanSessionManager.IsHostInMultiplayer && CaptureTheFlagMatch.Instance != null && CaptureTheFlagMatch.Instance.Phase == MatchPhase.InProgress)
            {
                for (int i = 0; i < CombatActor.ActiveActors.Count; i++)
                {
                    var a = CombatActor.ActiveActors[i];
                    if (a == null || a.health == null || a.health.IsDead) continue;
                    if (Vector3.Distance(transform.position, a.transform.position) <= 1.85f)
                    {
                        TryInteractActor(a);
                        if (Carrier != null || IsAtHome) break;
                    }
                }
            }

            if (!IsAtHome && Time.time >= _droppedAt + autoReturnSeconds)
            {
                ReturnToHome(null);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            TryInteract(other);
        }

        private void OnTriggerStay(Collider other)
        {
            if (Carrier == null) TryInteract(other);
        }

        private void TryInteract(Collider other)
        {
            if (LanSessionManager.IsClientInMultiplayer) return;
            var actor = other.GetComponentInParent<CombatActor>();
            TryInteractActor(actor);
        }

        private void TryInteractActor(CombatActor actor)
        {
            if (CaptureTheFlagMatch.Instance != null && CaptureTheFlagMatch.Instance.Phase != MatchPhase.InProgress)
                return;
            if (Carrier != null) return;
            if (actor == null || actor.health == null || actor.health.IsDead) return;

            if (actor.team != flagTeam)
            {
                // Enemy stole this flag!
                Carrier = actor;
                IsAtHome = false;
                Carrier.health.OnKilled += HandleCarrierKilled;

                if (SoundPlayer.Instance != null && SoundPlayer.Instance.bank != null)
                    SoundPlayer.Play2D(SoundPlayer.Instance.bank.flagCaptureClip, 0.7f, 0.02f);

                string flagLabel = flagTeam == Team.Blue ? "BLUE FLAG" : "RED FLAG";
                Color c = actor.team == Team.Blue ? new Color(0.35f, 0.75f, 1f) : new Color(1f, 0.42f, 0.38f);
                string announcement = $"{actor.displayName} picked up the {flagLabel}!";
                OnFlagAnnouncement?.Invoke(announcement, c);
                LanSessionManager.Instance?.NotifyHostFlagEvent(announcement, actor.team, true);
            }
            else if (!IsAtHome)
            {
                // Teammate touched dropped own flag -> instant return!
                ReturnToHome(actor);
            }
        }

        private void HandleCarrierKilled(CombatActor victim, CombatActor killer, string weapon, bool hs)
        {
            DropFlag();
        }

        public void DropFlag()
        {
            if (Carrier != null)
            {
                if (Carrier.health != null)
                    Carrier.health.OnKilled -= HandleCarrierKilled;
                Vector3 dropPos = Carrier.transform.position;
                if (Physics.Raycast(dropPos + Vector3.up * 1.2f, Vector3.down, out RaycastHit hit, 5f, LayerMask.GetMask("Environment", "Default")))
                    dropPos = hit.point;
                transform.position = dropPos;
                transform.rotation = Quaternion.identity;
                Carrier = null;
            }

            IsAtHome = false;
            _droppedAt = Time.time;

            string flagLabel = flagTeam == Team.Blue ? "BLUE FLAG" : "RED FLAG";
            string dropMsg = $"{flagLabel} was dropped!";
            OnFlagAnnouncement?.Invoke(dropMsg, new Color(1f, 0.85f, 0.35f));
            LanSessionManager.Instance?.NotifyHostFlagEvent(dropMsg, flagTeam, false);
        }

        public void ReturnToHome(CombatActor returner)
        {
            ClearCarrierSubscription();
            SnapHome();

            string flagLabel = flagTeam == Team.Blue ? "BLUE FLAG" : "RED FLAG";
            string msg = returner != null
                ? $"{returner.displayName} returned the {flagLabel}!"
                : $"{flagLabel} returned to base.";
            OnFlagAnnouncement?.Invoke(msg, new Color(0.75f, 0.88f, 1f));
            LanSessionManager.Instance?.NotifyHostFlagEvent(msg, flagTeam, false);
        }

        public void CompleteCapture()
        {
            ClearCarrierSubscription();
            SnapHome();
        }

        public void NetworkSetHome()
        {
            ClearCarrierSubscription();
            SnapHome();
        }

        public void NetworkSetCarried(CombatActor carrier)
        {
            if (Carrier == carrier && !IsAtHome) return;
            ClearCarrierSubscription();
            Carrier = carrier;
            IsAtHome = false;
        }

        public void NetworkSetDropped(Vector3 worldPos)
        {
            ClearCarrierSubscription();
            IsAtHome = false;
            transform.SetPositionAndRotation(worldPos, Quaternion.identity);
        }

        private void ClearCarrierSubscription()
        {
            if (Carrier != null && Carrier.health != null)
                Carrier.health.OnKilled -= HandleCarrierKilled;
            Carrier = null;
        }

        private void SnapHome()
        {
            IsAtHome = true;
            if (homeAnchor != null)
                transform.SetPositionAndRotation(homeAnchor.position, homeAnchor.rotation);
        }
    }
}
