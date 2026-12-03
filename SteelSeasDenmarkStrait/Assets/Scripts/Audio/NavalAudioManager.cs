using System;
using System.Collections.Generic;
using UnityEngine;
using SteelSeas.Core;
using SteelSeas.Data;

namespace SteelSeas.Audio
{
    public class NavalAudioManager : MonoBehaviour
    {
        public static NavalAudioManager Instance { get; private set; }

        public event Action<string> OnSubtitleChanged;

        [Header("BGM Clips")]
        public AudioClip BgmMainMenu;
        public AudioClip BgmBattleCalm;
        public AudioClip BgmBattleIntense;
        public AudioClip BgmVictory;
        public AudioClip BgmDefeat;

        [Header("SFX Clips")]
        public AudioClip SfxCannon380;
        public AudioClip SfxCannon356;
        public AudioClip SfxCannon203;
        public AudioClip SfxCannonDistant;
        public AudioClip SfxTurretTraverse;
        public AudioClip SfxShellFlyby;
        public AudioClip SfxSplashHeavy;
        public AudioClip SfxHitAP;
        public AudioClip SfxHitHE;
        public AudioClip SfxHitRicochet;
        public AudioClip SfxAmbienceOcean;
        public AudioClip SfxAlarmDamage;
        public AudioClip SfxUiClick;
        public AudioClip SfxTurnBell;

        [Header("Voice Clips")]
        public AudioClip[] VoiceClips;

        private AudioSource _bgmSource;
        private AudioSource _ambienceSource;
        private AudioSource _voiceSource;
        private readonly List<AudioSource> _sfxPool = new List<AudioSource>();
        private readonly Dictionary<string, AudioClip> _voiceMap = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> _voiceCooldowns = new Dictionary<string, float>();

        private float _duckTimer;
        private float _subtitleTimer;
        private int _currentVoicePriority;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            SetupAudioSources();
            IndexVoices();
        }

        private void SetupAudioSources()
        {
            _bgmSource = gameObject.AddComponent<AudioSource>();
            _bgmSource.loop = true;
            _bgmSource.spatialBlend = 0f;

            _ambienceSource = gameObject.AddComponent<AudioSource>();
            _ambienceSource.loop = true;
            _ambienceSource.spatialBlend = 0f;

            _voiceSource = gameObject.AddComponent<AudioSource>();
            _voiceSource.loop = false;
            _voiceSource.spatialBlend = 0f;

            for (int i = 0; i < 12; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.spatialBlend = 0f;
                src.playOnAwake = false;
                _sfxPool.Add(src);
            }
        }

        public void IndexVoices()
        {
            _voiceMap.Clear();
            if (VoiceClips == null) return;
            foreach (var c in VoiceClips)
            {
                if (c != null) _voiceMap[c.name] = c;
            }
        }

        public void PlayBgm(AudioClip clip, bool loop = true)
        {
            if (clip == null || (_bgmSource.clip == clip && _bgmSource.isPlaying)) return;
            _bgmSource.clip = clip;
            _bgmSource.loop = loop;
            _bgmSource.Play();
        }

        public void StartOceanAmbience()
        {
            if (SfxAmbienceOcean == null || _ambienceSource.isPlaying) return;
            _ambienceSource.clip = SfxAmbienceOcean;
            _ambienceSource.Play();
        }

        public void PlayCannonSalvo(float caliberMm, bool isDistant)
        {
            AudioClip clip = isDistant
                ? SfxCannonDistant
                : (caliberMm >= 370f ? SfxCannon380 : (caliberMm >= 270f ? SfxCannon356 : SfxCannon203));
            float pitch = isDistant
                ? UnityEngine.Random.Range(0.95f, 1.05f)
                : (caliberMm >= 400f ? UnityEngine.Random.Range(0.86f, 0.93f)
                : (caliberMm <= 160f ? UnityEngine.Random.Range(1.13f, 1.22f)
                : UnityEngine.Random.Range(0.95f, 1.05f)));
            PlaySfx(clip, isDistant ? 0.65f : 1.0f, pitch);
            TriggerDuck(1.8f);
        }

        public void PlayHitSfx(HitResultType hitType)
        {
            switch (hitType)
            {
                case HitResultType.WaterSplash:
                    PlaySfx(SfxSplashHeavy, 0.85f, UnityEngine.Random.Range(0.92f, 1.08f));
                    break;
                case HitResultType.Ricochet:
                    PlaySfx(SfxHitRicochet, 0.85f, UnityEngine.Random.Range(0.95f, 1.05f));
                    break;
                case HitResultType.HEExplosion:
                    PlaySfx(SfxHitHE, 0.95f, UnityEngine.Random.Range(0.94f, 1.04f));
                    TriggerDuck(1.2f);
                    break;
                default:
                    PlaySfx(SfxHitAP, 1.0f, UnityEngine.Random.Range(0.93f, 1.04f));
                    TriggerDuck(1.4f);
                    break;
            }
        }

        public void PlayUiClick() => PlaySfx(SfxUiClick, 0.65f, 1.0f);
        public void PlayTurnBell() => PlaySfx(SfxTurnBell, 0.75f, 1.0f);
        public void PlayDamageAlarm() => PlaySfx(SfxAlarmDamage, 0.72f, 1.0f);
        public void PlayShellFlyby() => PlaySfx(SfxShellFlyby, 0.55f, UnityEngine.Random.Range(0.95f, 1.06f));

        public void PlaySfx(AudioClip clip, float volumeScale = 1f, float pitch = 1f)
        {
            if (clip == null) return;
            var settings = GameSessionSettings.EnsureInstance();
            AudioSource free = _sfxPool[0];
            foreach (var s in _sfxPool)
            {
                if (!s.isPlaying) { free = s; break; }
            }
            free.pitch = pitch;
            free.PlayOneShot(clip, settings.SfxVolume * volumeScale);
        }

        /// <summary>
        /// Plays a tactical voice report with priority, deduplication, cooldown, BGM ducking, and Chinese subtitle.
        /// </summary>
        public void PlayVoiceEvent(string eventKey, Faction faction, string subtitleCN, int priority = 1, float cooldownSeconds = 6.0f)
        {
            float now = Time.unscaledTime;
            if (_voiceCooldowns.TryGetValue(eventKey, out float nextAllowed) && now < nextAllowed)
                return;

            if (_voiceSource.isPlaying && priority <= _currentVoicePriority)
                return;

            string suffix = faction switch
            {
                Faction.German => "_DE",
                Faction.British => "_UK",
                Faction.American => "_US",
                Faction.Italian => "_IT",
                Faction.French => "_FR",
                _ => "_UK"
            };
            string clipName = $"VO_{eventKey}{suffix}";
            _voiceCooldowns[eventKey] = now + cooldownSeconds;
            _currentVoicePriority = priority;

            var settings = GameSessionSettings.EnsureInstance();
            AudioClip clip = null;
            if (!_voiceMap.TryGetValue(clipName, out clip) || clip == null)
                _voiceMap.TryGetValue($"VO_{eventKey}_UK", out clip);
            if (clip != null)
            {
                _voiceSource.Stop();
                _voiceSource.clip = clip;
                _voiceSource.volume = settings.VoiceVolume;
                _voiceSource.Play();
                TriggerDuck(clip.length + 0.4f);
                _subtitleTimer = Mathf.Max(2.8f, clip.length + 0.8f);
            }
            else
            {
                _subtitleTimer = 3.0f;
            }

            OnSubtitleChanged?.Invoke(subtitleCN);
        }

        private void TriggerDuck(float duration)
        {
            _duckTimer = Mathf.Max(_duckTimer, duration);
        }

        private void Update()
        {
            var settings = GameSessionSettings.EnsureInstance();
            if (_duckTimer > 0f) _duckTimer = Mathf.Max(0f, _duckTimer - Time.unscaledDeltaTime);

            float duckFactor = _duckTimer > 0f ? 0.32f : 1.0f;
            if (_bgmSource != null)
                _bgmSource.volume = Mathf.Lerp(_bgmSource.volume, settings.MusicVolume * duckFactor, Time.unscaledDeltaTime * 5f);
            if (_ambienceSource != null)
                _ambienceSource.volume = settings.SfxVolume * 0.42f;
            if (_voiceSource != null)
                _voiceSource.volume = settings.VoiceVolume;

            if (_subtitleTimer > 0f)
            {
                _subtitleTimer -= Time.unscaledDeltaTime;
                if (_subtitleTimer <= 0f)
                    OnSubtitleChanged?.Invoke(string.Empty);
            }
        }
    }
}
