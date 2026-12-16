using CombatStrike.Modes;
using CombatStrike.Player;
using UnityEngine;
using UnityEngine.UI;

namespace CombatStrike.AI
{
    /// <summary>
    /// Renders clean tactical overhead indicator: always visible for Blue teammates,
    /// and briefly visible for Red enemies only when aimed at or damaged (no wallhack!).
    /// </summary>
    public class BotOverheadTag : MonoBehaviour
    {
        public CombatActor actor;
        public Text labelText;
        public Transform billboardRoot;

        private float _enemyRevealUntil;

        private void Start()
        {
            if (actor != null && actor.health != null)
                actor.health.OnDamagedFrom += (_, __) => _enemyRevealUntil = Time.time + 2.2f;
        }

        private void LateUpdate()
        {
            if (actor == null || actor.health == null || billboardRoot == null || labelText == null) return;
            if (actor.health.IsDead)
            {
                billboardRoot.gameObject.SetActive(false);
                return;
            }

            Camera cam = Camera.main;
            if (cam == null) return;

            Team viewerTeam = (CaptureTheFlagMatch.Instance != null && CaptureTheFlagMatch.Instance.localPlayer != null)
                ? CaptureTheFlagMatch.Instance.localPlayer.team
                : Team.Blue;
            bool isAlly = actor.team == viewerTeam;
            bool show = isAlly;

            if (!isAlly)
            {
                if (Time.time < _enemyRevealUntil)
                {
                    show = true;
                }
                else
                {
                    Vector3 toBot = (actor.GetChestPosition() - cam.transform.position);
                    float dist = toBot.magnitude;
                    if (dist < 28f && Vector3.Angle(cam.transform.forward, toBot) < 6.5f)
                    {
                        if (!Physics.Raycast(cam.transform.position, toBot.normalized, dist, LayerMask.GetMask("Environment", "Default")))
                            show = true;
                    }
                }
            }

            billboardRoot.gameObject.SetActive(show);
            if (!show) return;

            billboardRoot.rotation = Quaternion.LookRotation(billboardRoot.position - cam.transform.position);
            if (isAlly)
            {
                labelText.color = new Color(0.38f, 0.80f, 1f, 0.92f);
                labelText.text = $"▼ {actor.displayName}";
            }
            else
            {
                labelText.color = new Color(1f, 0.36f, 0.32f, 0.95f);
                labelText.text = $"{actor.displayName} [{actor.health.Health}]";
            }
        }
    }
}
