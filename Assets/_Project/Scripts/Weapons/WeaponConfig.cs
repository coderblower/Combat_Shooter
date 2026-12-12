using UnityEngine;

namespace CombatStrike.Weapons
{
    public enum WeaponFireMode
    {
        Auto = 0,
        Semi = 1
    }

    [CreateAssetMenu(menuName = "CombatStrike/WeaponConfig")]
    public class WeaponConfig : ScriptableObject
    {
        [Header("Identity")]
        public string weaponId = "MCX";
        public string displayName = "MCX TACTICAL";
        public string subtitle = "Scoped Assault Carbine";
        public bool isPrimary = true;
        public int unlockPrice = 0;
        public Sprite hudIcon;
        public GameObject modelPrefab;
        public bool hasOpticScope = true;

        [Header("Ballistics")]
        public WeaponFireMode fireMode = WeaponFireMode.Auto;
        public float damage = 29f;
        public float range = 95f;
        public float roundsPerMinute = 650f;
        public int magazineSize = 30;
        public int reserveAmmo = 90;
        public float reloadDuration = 2.15f;
        public float adsFov = 52f;

        [Header("Spread (Degrees)")]
        public float hipSpread = 0.55f;
        public float adsSpread = 0.14f;
        public float moveSpreadBonus = 1.85f;
        public float airSpreadBonus = 3.8f;
        public float spreadPerShot = 0.24f;
        public float maxSpread = 4.6f;
        public float spreadRecovery = 6.5f;

        [Header("Recoil")]
        public float recoilUp = 0.85f;
        public float recoilSide = 0.32f;
        public Vector2[] recoilPattern;

        [Header("ViewModel Pose Tuning")]
        public Vector3 hipLocalPos = new Vector3(0.24f, -0.23f, 0.46f);
        public Vector3 adsLocalPos = new Vector3(0.0f, -0.155f, 0.38f);
        public Vector3 modelLocalEuler = Vector3.zero;
        public float targetModelLength = 0.72f;

        [Header("Audio & VFX")]
        public AudioClip[] fireClips;
        public AudioClip reloadClip;
        public AudioClip emptyClip;
        public GameObject muzzleFlashPrefab;
        public GameObject wallImpactPrefab;
        public GameObject bloodImpactPrefab;
    }
}

