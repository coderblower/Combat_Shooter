using UnityEngine;

namespace CombatStrike.Core
{
    [CreateAssetMenu(menuName = "CombatStrike/AudioBank")]
    public class AudioBank : ScriptableObject
    {
        [Header("Weapons")]
        public AudioClip[] rifleFireClips;
        public AudioClip[] pistolFireClips;
        public AudioClip rifleReloadClip;
        public AudioClip pistolReloadClip;
        public AudioClip emptyClickClip;
        public AudioClip weaponDrawClip;
        public AudioClip aimInClip;

        [Header("Impacts & Explosions")]
        public AudioClip[] bulletImpactClips;
        public AudioClip[] explosionClips;

        [Header("Combat & UI Feedback")]
        public AudioClip hitmarkerClip;
        public AudioClip headshotClip;
        public AudioClip flagCaptureClip;
        public AudioClip uiClickClip;
        public AudioClip[] footstepClips;

        public static AudioClip Pick(AudioClip[] arr)
        {
            if (arr == null || arr.Length == 0) return null;
            return arr[Random.Range(0, arr.Length)];
        }
    }
}
