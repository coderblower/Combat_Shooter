using UnityEngine;

namespace CombatStrike.Core
{
    public class SoundPlayer : MonoBehaviour
    {
        public static SoundPlayer Instance { get; private set; }
        public AudioBank bank;
        private AudioSource _uiSource;

        private void Awake()
        {
            Instance = this;
            _uiSource = GetComponent<AudioSource>();
            if (_uiSource == null) _uiSource = gameObject.AddComponent<AudioSource>();
            _uiSource.spatialBlend = 0f;
            _uiSource.playOnAwake = false;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public static void Play2D(AudioClip clip, float volume = 0.85f, float pitchJitter = 0.04f)
        {
            if (clip == null || Instance == null) return;
            Instance._uiSource.pitch = 1f + Random.Range(-pitchJitter, pitchJitter);
            Instance._uiSource.PlayOneShot(clip, volume);
        }

        public static void Play3D(AudioClip clip, Vector3 position, float volume = 0.85f, float maxDist = 48f)
        {
            if (clip == null) return;
            var temp = new GameObject("SFX_3D");
            temp.transform.position = position;
            var src = temp.AddComponent<AudioSource>();
            src.spatialBlend = 0.88f;
            src.rolloffMode = AudioRolloffMode.Linear;
            src.minDistance = 2.5f;
            src.maxDistance = maxDist;
            src.pitch = Random.Range(0.94f, 1.06f);
            src.PlayOneShot(clip, volume);
            Destroy(temp, clip.length + 0.15f);
        }

        public static void PlayUiClick()
        {
            if (Instance != null && Instance.bank != null)
                Play2D(Instance.bank.uiClickClip, 0.65f, 0.02f);
        }
    }
}
