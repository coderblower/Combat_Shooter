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
        private GameObject _hpBarBgGo;
        private Image _hpBarFill;

        private void Start()
        {
            if (actor != null && actor.health != null)
                actor.health.OnDamagedFrom += (_, __) => _enemyRevealUntil = Time.time + 2.2f;
            EnsureOverheadHealthBar();
        }

        private void EnsureOverheadHealthBar()
        {
            if (_hpBarFill != null || billboardRoot == null) return;
            var bgGo = new GameObject("EnemyHpBarBg", typeof(RectTransform), typeof(Image));
            bgGo.transform.SetParent(billboardRoot, false);
            var bgRt = bgGo.GetComponent<RectTransform>();
            bgRt.anchorMin = new Vector2(0.5f, 0f);
            bgRt.anchorMax = new Vector2(0.5f, 0f);
            bgRt.pivot = new Vector2(0.5f, 0f);
            bgRt.anchoredPosition = new Vector2(0f, -10f);
            bgRt.sizeDelta = new Vector2(210f, 16f);
            var bgImg = bgGo.GetComponent<Image>();
            bgImg.color = new Color(0.06f, 0.07f, 0.09f, 0.85f);
            bgImg.raycastTarget = false;

            var fillGo = new GameObject("EnemyHpBarFill", typeof(RectTransform), typeof(Image));
            fillGo.transform.SetParent(bgGo.transform, false);
            var fillRt = fillGo.GetComponent<RectTransform>();
            fillRt.anchorMin = Vector2.zero;
            fillRt.anchorMax = Vector2.one;
            fillRt.offsetMin = new Vector2(2f, 2f);
            fillRt.offsetMax = new Vector2(-2f, -2f);
            var fillImg = fillGo.GetComponent<Image>();
            fillImg.color = new Color(0.95f, 0.24f, 0.20f, 0.98f);
            fillImg.type = Image.Type.Filled;
            fillImg.fillMethod = Image.FillMethod.Horizontal;
            fillImg.fillOrigin = (int)Image.OriginHorizontal.Left;
            fillImg.fillAmount = 1f;
            fillImg.raycastTarget = false;

            _hpBarBgGo = bgGo;
            _hpBarFill = fillImg;
            _hpBarBgGo.SetActive(false);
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
                labelText.text = $"v {actor.displayName}";
                if (_hpBarBgGo != null && _hpBarBgGo.activeSelf) _hpBarBgGo.SetActive(false);
            }
            else
            {
                labelText.color = new Color(1f, 0.36f, 0.32f, 0.95f);
                labelText.text = actor.displayName;
                if (_hpBarBgGo != null)
                {
                    if (!_hpBarBgGo.activeSelf) _hpBarBgGo.SetActive(true);
                    if (_hpBarFill != null)
                    {
                        float maxHp = actor.health.maxHealth > 0 ? actor.health.maxHealth : 100f;
                        _hpBarFill.fillAmount = Mathf.Clamp01(actor.health.Health / maxHp);
                    }
                }
            }
        }
    }
}
