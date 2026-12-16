using CombatStrike.Networking;
using CombatStrike.Player;
using UnityEngine;

namespace CombatStrike.Modes
{
    public class CTFFlagBase : MonoBehaviour
    {
        public Team baseTeam = Team.Blue;
        public CTFFlag ownFlag;
        public CTFFlag enemyFlag;
        public Renderer ringRenderer;

        private Color _baseRingColor;

        private void Start()
        {
            _baseRingColor = baseTeam == Team.Blue
                ? new Color(0.20f, 0.62f, 1.0f, 0.85f)
                : new Color(1.0f, 0.28f, 0.24f, 0.85f);
        }

        private void Update()
        {
            if (ringRenderer != null && ringRenderer.material != null)
            {
                float pulse = 0.72f + 0.28f * Mathf.Sin(Time.time * 3.2f);
                Color c = _baseRingColor;
                c.a = _baseRingColor.a * pulse;
                if (ringRenderer.material.HasProperty("_BaseColor"))
                    ringRenderer.material.SetColor("_BaseColor", c);
            }

            if (LanSessionManager.IsHostInMultiplayer && enemyFlag != null && enemyFlag.Carrier != null)
            {
                if (Vector3.Distance(transform.position, enemyFlag.Carrier.transform.position) <= 2.25f)
                {
                    TryCaptureForActor(enemyFlag.Carrier);
                }
            }
        }

        private void OnTriggerEnter(Collider other) => CheckCapture(other);
        private void OnTriggerStay(Collider other) => CheckCapture(other);

        private void CheckCapture(Collider other)
        {
            if (LanSessionManager.IsClientInMultiplayer) return;
            var actor = other.GetComponentInParent<CombatActor>();
            TryCaptureForActor(actor);
        }

        private void TryCaptureForActor(CombatActor actor)
        {
            if (CaptureTheFlagMatch.Instance == null || CaptureTheFlagMatch.Instance.Phase != MatchPhase.InProgress)
                return;
            if (ownFlag == null || enemyFlag == null) return;
            if (!ownFlag.IsAtHome || enemyFlag.Carrier == null) return;

            if (actor == null || actor.team != baseTeam) return;
            if (actor.health == null || actor.health.IsDead) return;

            if (enemyFlag.Carrier == actor)
            {
                enemyFlag.CompleteCapture();
                actor.captures++;
                CaptureTheFlagMatch.Instance.AddFlagCapture(baseTeam, actor);
                LanSessionManager.Instance?.NotifyHostFlagEvent("", baseTeam, true);
            }
        }
    }
}

