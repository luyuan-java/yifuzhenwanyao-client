using System.Collections.Generic;
using UnityEngine;

namespace YifuGame.Game
{
    /// <summary>
    /// 轻量程序化道家音效总线（audio-design 规范）：
    /// - 0 外部音频二进制资源膨胀，按音调包络实时合成铜铃/符咒/命中/雷音/升级音效；
    /// - 主音量 / 战斗音效 / UI 音效采用平方法近似对数 dB 曲线映射，-80dB 静音持久化。
    /// </summary>
    public sealed class YifuAudioManager : MonoBehaviour
    {
        private const string PrefMaster = "yifu_audio_master";
        private const string PrefSfx = "yifu_audio_sfx";
        private const string PrefUi = "yifu_audio_ui";
        private const string PrefMuted = "yifu_audio_muted";
        private const int PoolSize = 8;
        private const int SampleRate = 22050;

        public float MasterLinear { get; private set; } = 0.85f;
        public float SfxLinear { get; private set; } = 0.85f;
        public float UiLinear { get; private set; } = 0.85f;
        public bool Muted { get; private set; }

        private AudioSource[] pool;
        private int poolCursor;
        private readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
        private readonly Dictionary<string, float> lastPlayAt = new Dictionary<string, float>();

        public static float LinearToDb(float linear)
        {
            return linear <= 0.001f ? -80f : 20f * Mathf.Log10(linear);
        }

        private float EffectiveGain(float busLinear)
        {
            if (Muted) return 0f;
            float clamped = Mathf.Clamp01(MasterLinear) * Mathf.Clamp01(busLinear);
            // 人耳响度感知近似（a^2 映射约等于 36-40 dB 可用衰减范围，末端滑零静音）
            return clamped <= 0.001f ? 0f : clamped * clamped;
        }

        private void Awake()
        {
            MasterLinear = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefMaster, 0.85f));
            SfxLinear = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefSfx, 0.85f));
            UiLinear = Mathf.Clamp01(PlayerPrefs.GetFloat(PrefUi, 0.85f));
            Muted = PlayerPrefs.GetInt(PrefMuted, 0) == 1;

            pool = new AudioSource[PoolSize];
            for (int i = 0; i < PoolSize; i++)
            {
                var src = gameObject.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.spatialBlend = 0f;
                pool[i] = src;
            }

            clips["ui_click"] = CreateToneClip("ui_click", 0.07f, 784f, 1046f, false);
            clips["cast"] = CreateToneClip("cast", 0.09f, 523f, 659f, true);
            clips["hit"] = CreateToneClip("hit", 0.08f, 210f, 110f, true);
            clips["hit_boss"] = CreateToneClip("hit_boss", 0.11f, 330f, 145f, true);
            clips["kill"] = CreateToneClip("kill", 0.12f, 659f, 987f, false);
            clips["hurt"] = CreateToneClip("hurt", 0.16f, 165f, 72f, true);
            clips["level_up"] = CreateArpeggioClip("level_up", new[] { 523.25f, 659.25f, 783.99f, 1046.5f }, 0.09f);
            clips["victory"] = CreateArpeggioClip("victory", new[] { 523.25f, 659.25f, 783.99f, 1318.5f }, 0.12f);
            clips["evolution"] = CreateArpeggioClip("evolution", new[] { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f, 1567.98f }, 0.065f);
            clips["taunt_gong"] = CreateToneClip("taunt_gong", 0.34f, 440f, 196f, true);
            clips["coin"] = CreateToneClip("coin", 0.08f, 1318.5f, 1760f, false);
        }

        public void SetVolumes(float master, float sfx, float ui, bool muted)
        {
            MasterLinear = Mathf.Clamp01(master);
            SfxLinear = Mathf.Clamp01(sfx);
            UiLinear = Mathf.Clamp01(ui);
            Muted = muted;
            PlayerPrefs.SetFloat(PrefMaster, MasterLinear);
            PlayerPrefs.SetFloat(PrefSfx, SfxLinear);
            PlayerPrefs.SetFloat(PrefUi, UiLinear);
            PlayerPrefs.SetInt(PrefMuted, Muted ? 1 : 0);
            PlayerPrefs.Save();
        }

        public void PlayUiClick() => Play("ui_click", UiLinear, 0.35f, 0.04f, 0.04f);
        public void PlayCast() => Play("cast", SfxLinear, 0.18f, 0.09f, 0.08f);
        public void PlayHit(bool boss) => Play(boss ? "hit_boss" : "hit", SfxLinear, boss ? 0.36f : 0.24f, 0.055f, 0.07f);
        public void PlayKill() => Play("kill", SfxLinear, 0.28f, 0.07f, 0.07f);
        public void PlayHurt() => Play("hurt", SfxLinear, 0.50f, 0.15f, 0.04f);
        public void PlayLevelUp() => Play("level_up", UiLinear, 0.45f, 0.25f, 0f);
        public void PlayVictory() => Play("victory", UiLinear, 0.50f, 0.40f, 0f);
        public void PlayEvolution() => Play("evolution", UiLinear, 0.52f, 0.35f, 0f);
        public void PlayTauntGong() => Play("taunt_gong", SfxLinear, 0.52f, 0.30f, 0.03f);
        public void PlayCoin() => Play("coin", SfxLinear, 0.22f, 0.06f, 0.06f);

        private void Play(string key, float busLinear, float relWeight, float cooldownSec, float pitchJitter)
        {
            if (pool == null || !clips.TryGetValue(key, out var clip) || clip == null) return;
            float gain = EffectiveGain(busLinear) * relWeight;
            if (gain <= 0.001f) return;

            float now = Time.unscaledTime;
            if (cooldownSec > 0f && lastPlayAt.TryGetValue(key, out float prev) && now - prev < cooldownSec) return;
            lastPlayAt[key] = now;

            var src = pool[poolCursor];
            poolCursor = (poolCursor + 1) % pool.Length;
            src.pitch = pitchJitter > 0f ? 1f + Random.Range(-pitchJitter, pitchJitter) : 1f;
            src.PlayOneShot(clip, gain);
        }

        private static AudioClip CreateToneClip(string name, float duration, float startHz, float endHz, bool withNoise)
        {
            int count = Mathf.Max(64, Mathf.RoundToInt(SampleRate * duration));
            var data = new float[count];
            float phase = 0f;
            uint rng = 2463534242u;
            for (int i = 0; i < count; i++)
            {
                float t = (float)i / count;
                float env = Mathf.Sin(Mathf.Min(1f, t * 8f) * Mathf.PI * 0.5f) * Mathf.Pow(1f - t, 1.8f);
                float freq = Mathf.Lerp(startHz, endHz, t);
                phase += (2f * Mathf.PI * freq) / SampleRate;
                float tone = Mathf.Sin(phase) * 0.72f + Mathf.Sin(phase * 2f) * 0.18f;
                if (withNoise)
                {
                    rng ^= rng << 13; rng ^= rng >> 17; rng ^= rng << 5;
                    float n = ((rng & 0xffff) / 32768f) - 1f;
                    tone += n * 0.22f * (1f - t);
                }
                data[i] = Mathf.Clamp(tone * env * 0.65f, -1f, 1f);
            }
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateArpeggioClip(string name, float[] notesHz, float stepSec)
        {
            int stepSamples = Mathf.Max(64, Mathf.RoundToInt(SampleRate * stepSec));
            int count = stepSamples * notesHz.Length;
            var data = new float[count];
            float phase = 0f;
            for (int n = 0; n < notesHz.Length; n++)
            {
                float hz = notesHz[n];
                for (int i = 0; i < stepSamples; i++)
                {
                    float t = (float)i / stepSamples;
                    float env = Mathf.Sin(Mathf.Min(1f, t * 6f) * Mathf.PI * 0.5f) * (1f - t * 0.65f);
                    phase += (2f * Mathf.PI * hz) / SampleRate;
                    data[n * stepSamples + i] = Mathf.Clamp((Mathf.Sin(phase) + Mathf.Sin(phase * 2f) * 0.2f) * env * 0.45f, -1f, 1f);
                }
            }
            var clip = AudioClip.Create(name, count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private void OnDestroy()
        {
            foreach (var kv in clips)
            {
                if (kv.Value != null) Destroy(kv.Value);
            }
            clips.Clear();
        }
    }
}
