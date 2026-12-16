using CombatStrike.Weapons;
using UnityEngine;
using UnityEngine.UI;

namespace CombatStrike.UI
{
    [CreateAssetMenu(menuName = "CombatStrike/UiSpriteCatalog")]
    public class UiSpriteCatalog : ScriptableObject
    {
        public Sprite rifleIcon;
        public Sprite akIcon;
        public Sprite smgIcon;
        public Sprite pistolIcon;
        public Sprite grenadeIcon;
        public Sprite armorIcon;
        public Sprite flagIcon;
        public Sprite cashIcon;
        public Sprite circleMask;
        public Sprite circleRing;
        public Sprite minimapPlayerCone;
        public Sprite hitmarkerSprite;

        public WeaponConfig[] allWeapons;
    }

    public static class TacticalUiFactory
    {
        private static Font _builtinFont;

        public static Font GetBuiltinFont()
        {
            if (_builtinFont == null)
                _builtinFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            return _builtinFont;
        }

        public static RectTransform CreateRect(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 anchoredPos, Vector2 sizeDelta)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        public static Image CreatePanel(string name, Transform parent, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, Color color, Sprite sprite = null)
        {
            var rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            var img = rt.gameObject.AddComponent<Image>();
            img.color = color;
            if (sprite != null)
            {
                img.sprite = sprite;
                img.preserveAspect = false;
            }
            return img;
        }

        public static Text CreateText(string name, Transform parent, string text, float fontSize, Color color, TextAnchor align, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, bool bold = true)
        {
            var rt = CreateRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            var uiText = rt.gameObject.AddComponent<Text>();
            uiText.font = GetBuiltinFont();
            uiText.text = text;
            uiText.fontSize = Mathf.RoundToInt(fontSize);
            uiText.color = color;
            uiText.alignment = align;
            uiText.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            uiText.supportRichText = true;
            uiText.horizontalOverflow = HorizontalWrapMode.Overflow;
            uiText.verticalOverflow = VerticalWrapMode.Overflow;
            uiText.raycastTarget = false;

            var sh = rt.gameObject.AddComponent<Shadow>();
            sh.effectColor = new Color(0f, 0f, 0f, 0.72f);
            sh.effectDistance = new Vector2(1.3f, -1.3f);
            return uiText;
        }

        public static Button CreateButton(string name, Transform parent, string label, float fontSize, Color bgColor, Color textColor, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size, UnityEngine.Events.UnityAction onClick)
        {
            var img = CreatePanel(name, parent, anchorMin, anchorMax, pivot, pos, size, bgColor);
            var btn = img.gameObject.AddComponent<Button>();
            btn.targetGraphic = img;

            var colors = btn.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1.12f, 1.12f, 1.12f, 1f);
            colors.pressedColor = new Color(0.82f, 0.82f, 0.82f, 1f);
            btn.colors = colors;

            if (onClick != null) btn.onClick.AddListener(onClick);

            CreateText("Label", img.transform, label, fontSize, textColor, TextAnchor.MiddleCenter, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero, true);
            return btn;
        }

        public static InputField CreateInputField(string name, Transform parent, string defaultText, string placeholder, float fontSize, Color bgColor, Color textColor, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 pos, Vector2 size)
        {
            var bg = CreatePanel(name, parent, anchorMin, anchorMax, pivot, pos, size, bgColor);
            bg.raycastTarget = true;

            var phRt = CreateRect("Placeholder", bg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-20f, -8f));
            var phTxt = phRt.gameObject.AddComponent<Text>();
            phTxt.font = GetBuiltinFont();
            phTxt.text = placeholder;
            phTxt.fontSize = Mathf.RoundToInt(fontSize);
            phTxt.color = new Color(textColor.r, textColor.g, textColor.b, 0.42f);
            phTxt.alignment = TextAnchor.MiddleLeft;
            phTxt.fontStyle = FontStyle.Italic;
            phTxt.supportRichText = false;
            phTxt.raycastTarget = false;

            var txtRt = CreateRect("Text", bg.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(-20f, -8f));
            var txt = txtRt.gameObject.AddComponent<Text>();
            txt.font = GetBuiltinFont();
            txt.text = defaultText;
            txt.fontSize = Mathf.RoundToInt(fontSize);
            txt.color = textColor;
            txt.alignment = TextAnchor.MiddleLeft;
            txt.supportRichText = false;
            txt.raycastTarget = false;

            var input = bg.gameObject.AddComponent<InputField>();
            input.targetGraphic = bg;
            input.textComponent = txt;
            input.placeholder = phTxt;
            input.text = defaultText ?? "";
            return input;
        }
    }
}
