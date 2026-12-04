#!/usr/bin/env python3
"""
Procedural naval BGM, SFX, and radio-filtered tactical voiceover generator
for Steel Seas: Denmark Strait.
Uses numpy + wave + Windows SAPI (PowerShell) + ffmpeg.
All audio assets are 100% original synthesized/generated works.
"""
import os
import math
import wave
import subprocess
import numpy as np

SR = 44100
OUT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "Assets", "Audio"))
FFMPEG = r"C:\DaFeiYu\bin\ffmpeg.exe"


def ensure_dir(path):
    os.makedirs(path, exist_ok=True)


def write_wav_mono(path, samples):
    ensure_dir(os.path.dirname(path))
    peak = np.max(np.abs(samples)) + 1e-9
    if peak > 0.96:
        samples = samples * (0.96 / peak)
    pcm = np.clip(samples * 32767.0, -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(1)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(pcm.tobytes())


def write_wav_stereo(path, left, right):
    ensure_dir(os.path.dirname(path))
    peak = max(np.max(np.abs(left)), np.max(np.abs(right))) + 1e-9
    if peak > 0.95:
        scale = 0.95 / peak
        left = left * scale
        right = right * scale
    interleaved = np.empty(left.size * 2, dtype=np.int16)
    interleaved[0::2] = np.clip(left * 32767.0, -32768, 32767).astype(np.int16)
    interleaved[1::2] = np.clip(right * 32767.0, -32768, 32767).astype(np.int16)
    with wave.open(path, "wb") as wf:
        wf.setnchannels(2)
        wf.setsampwidth(2)
        wf.setframerate(SR)
        wf.writeframes(interleaved.tobytes())


def lowpass(x, cutoff_hz):
    rc = 1.0 / (2.0 * math.pi * cutoff_hz)
    dt = 1.0 / SR
    alpha = dt / (rc + dt)
    # Fast vectorized IIR approximation via FFT filter
    freqs = np.fft.rfftfreq(len(x), d=1.0 / SR)
    spec = np.fft.rfft(x)
    h = 1.0 / np.sqrt(1.0 + (freqs / cutoff_hz) ** 4)
    return np.fft.irfft(spec * h, n=len(x)).astype(np.float32)


def bandpass(x, low_hz, high_hz):
    freqs = np.fft.rfftfreq(len(x), d=1.0 / SR)
    spec = np.fft.rfft(x)
    h_lo = 1.0 / np.sqrt(1.0 + (low_hz / (freqs + 1e-3)) ** 4)
    h_hi = 1.0 / np.sqrt(1.0 + (freqs / high_hz) ** 4)
    return np.fft.irfft(spec * h_lo * h_hi, n=len(x)).astype(np.float32)


def add_simple_reverb(x, decay=0.35):
    y = x.copy()
    for d_ms, g in [(43, decay), (89, decay * 0.65), (157, decay * 0.4), (241, decay * 0.22)]:
        d = int(SR * d_ms / 1000.0)
        if d < len(y):
            y[d:] += x[:-d] * g
    return y


def synth_cannon_salvo(caliber_mm=380, seed=1):
    rng = np.random.default_rng(seed)
    dur = 3.2 if caliber_mm >= 350 else 2.2
    t = np.linspace(0, dur, int(SR * dur), dtype=np.float32)

    # Low chest-thumping shockwave pitch drop
    f0 = 92.0 if caliber_mm >= 350 else (110.0 if caliber_mm >= 300 else 155.0)
    f1 = 26.0 if caliber_mm >= 350 else 42.0
    freq_env = f1 + (f0 - f1) * np.exp(-t * 14.0)
    phase = 2.0 * math.pi * np.cumsum(freq_env) / SR
    sub = np.sin(phase) * np.exp(-t * (2.6 if caliber_mm >= 350 else 4.2))

    # Cordite blast crack + rolling thunder over water
    noise = rng.standard_normal(len(t)).astype(np.float32)
    crack = bandpass(noise, 220, 3200) * np.exp(-t * 16.0) * 1.15
    rumble = lowpass(noise, 190 if caliber_mm >= 350 else 280) * np.exp(-t * 1.45) * 1.25
    # Slight staggered multi-gun echo (salvo texture)
    sig = sub * 1.35 + crack + rumble
    sig2 = np.roll(sig, int(0.055 * SR)) * 0.55
    sig2[: int(0.055 * SR)] = 0.0
    sig = np.tanh((sig + sig2) * 1.4)
    return add_simple_reverb(sig, 0.28)


def generate_sfx():
    sfx_dir = os.path.join(OUT_ROOT, "SFX")
    ensure_dir(sfx_dir)
    rng = np.random.default_rng(42)

    # 1-3: Distinct caliber gun salvos
    write_wav_mono(os.path.join(sfx_dir, "Cannon_380mm.wav"), synth_cannon_salvo(380, seed=11))
    write_wav_mono(os.path.join(sfx_dir, "Cannon_356mm.wav"), synth_cannon_salvo(356, seed=12))
    write_wav_mono(os.path.join(sfx_dir, "Cannon_203mm.wav"), synth_cannon_salvo(203, seed=13))

    # 4: Distant muffled cannon thunder
    dist = lowpass(synth_cannon_salvo(380, seed=14), 260) * 0.85
    write_wav_mono(os.path.join(sfx_dir, "Cannon_Distant.wav"), dist)

    # 5: Turret hydraulic traverse loop (2.0s)
    t = np.linspace(0, 2.0, int(SR * 2.0), dtype=np.float32)
    hum = 0.35 * np.sin(2 * math.pi * 68 * t) + 0.18 * np.sin(2 * math.pi * 136 * t) + 0.10 * np.sin(2 * math.pi * 204 * t)
    gear = bandpass(rng.standard_normal(len(t)).astype(np.float32), 250, 900) * 0.18
    fade = np.minimum(1.0, np.minimum(t * 6.0, (2.0 - t) * 6.0))
    write_wav_mono(os.path.join(sfx_dir, "Turret_Traverse.wav"), (hum + gear) * fade * 0.55)

    # 6: Incoming heavy shell whistle / whoosh (1.6s)
    t = np.linspace(0, 1.6, int(SR * 1.6), dtype=np.float32)
    f_w = 1150.0 - 720.0 * (t / 1.6) ** 1.3
    whistle = np.sin(2 * math.pi * np.cumsum(f_w) / SR) * 0.25
    air = bandpass(rng.standard_normal(len(t)).astype(np.float32), 450, 2400) * 0.65
    env = np.sin(math.pi * (t / 1.6)) ** 1.4
    write_wav_mono(os.path.join(sfx_dir, "Shell_Flyby.wav"), (whistle + air) * env)

    # 7: Huge water column splash (2.8s)
    t = np.linspace(0, 2.8, int(SR * 2.8), dtype=np.float32)
    n = rng.standard_normal(len(t)).astype(np.float32)
    thump = lowpass(n, 160) * np.exp(-t * 4.5) * 1.3
    spray = bandpass(n, 320, 4800) * (1.0 - np.exp(-t * 25.0)) * np.exp(-t * 1.35) * 0.9
    cascade = bandpass(n, 600, 3200) * np.exp(-((t - 0.85) ** 2) / 0.45) * 0.45
    write_wav_mono(os.path.join(sfx_dir, "Splash_Heavy.wav"), np.tanh((thump + spray + cascade) * 1.1))

    # 8: AP armor hit & internal explosion (2.4s)
    t = np.linspace(0, 2.4, int(SR * 2.4), dtype=np.float32)
    n = rng.standard_normal(len(t)).astype(np.float32)
    clang = (np.sin(2 * math.pi * 410 * t) + 0.7 * np.sin(2 * math.pi * 785 * t) + 0.5 * np.sin(2 * math.pi * 1240 * t)) * np.exp(-t * 9.5) * 0.75
    boom = lowpass(n, 240) * np.exp(-np.maximum(0.0, t - 0.06) * 2.1) * (t >= 0.06) * 1.4
    shrap = bandpass(n, 700, 5000) * np.exp(-t * 5.0) * 0.55
    write_wav_mono(os.path.join(sfx_dir, "Hit_AP_Explosion.wav"), np.tanh(clang + boom + shrap))

    # 9: HE deck explosion (2.2s)
    t = np.linspace(0, 2.2, int(SR * 2.2), dtype=np.float32)
    n = rng.standard_normal(len(t)).astype(np.float32)
    he = lowpass(n, 320) * np.exp(-t * 2.3) * 1.3 + bandpass(n, 400, 4200) * np.exp(-t * 4.2) * 0.85
    write_wav_mono(os.path.join(sfx_dir, "Hit_HE_Blast.wav"), np.tanh(he * 1.25))

    # 10: Ricochet metallic whine (1.1s)
    t = np.linspace(0, 1.1, int(SR * 1.1), dtype=np.float32)
    f_r = 1650 * np.exp(-t * 1.8) + 280
    rico = np.sin(2 * math.pi * np.cumsum(f_r) / SR) * np.exp(-t * 3.8) * 0.75
    write_wav_mono(os.path.join(sfx_dir, "Hit_Ricochet.wav"), rico)

    # 11: North Atlantic Ocean wind & waves loop (8.0s stereo seamless)
    dur = 8.0
    t = np.linspace(0, dur, int(SR * dur), endpoint=False, dtype=np.float32)
    nL = rng.standard_normal(len(t)).astype(np.float32)
    nR = rng.standard_normal(len(t)).astype(np.float32)
    swell_L = 0.65 + 0.35 * np.sin(2 * math.pi * (1.0 / dur) * t)
    swell_R = 0.65 + 0.35 * np.sin(2 * math.pi * (1.0 / dur) * t + 1.1)
    ocean_L = lowpass(nL, 420) * swell_L * 0.65 + bandpass(nL, 500, 1800) * swell_L * 0.16
    ocean_R = lowpass(nR, 420) * swell_R * 0.65 + bandpass(nR, 500, 1800) * swell_R * 0.16
    # Low turbine engine thrum
    eng = 0.08 * np.sin(2 * math.pi * 44 * t) + 0.05 * np.sin(2 * math.pi * 88 * t)
    write_wav_stereo(os.path.join(sfx_dir, "Ambience_NorthAtlantic.wav"), ocean_L + eng, ocean_R + eng)

    # 12: Fire & Flooding naval klaxon alarm (2.0s)
    t = np.linspace(0, 2.0, int(SR * 2.0), dtype=np.float32)
    pulse = ((t % 0.5) < 0.32).astype(np.float32)
    klax = (np.sin(2 * math.pi * 520 * t) + 0.45 * np.sin(2 * math.pi * 1040 * t) + 0.25 * np.sin(2 * math.pi * 1560 * t)) * pulse * 0.48
    write_wav_mono(os.path.join(sfx_dir, "Alarm_Damage.wav"), klax)

    # 13: UI Click (crisp mechanical brass switch, 0.12s)
    t = np.linspace(0, 0.12, int(SR * 0.12), dtype=np.float32)
    clk = (np.sin(2 * math.pi * 1100 * t) * 0.5 + np.sin(2 * math.pi * 2400 * t) * 0.3) * np.exp(-t * 55.0)
    write_wav_mono(os.path.join(sfx_dir, "UI_Click.wav"), clk)

    # 14: Naval Bridge Telegraph / Turn Confirm Bell (1.2s)
    t = np.linspace(0, 1.2, int(SR * 1.2), dtype=np.float32)
    bell = (
        np.sin(2 * math.pi * 880 * t) * np.exp(-t * 3.2)
        + 0.6 * np.sin(2 * math.pi * 1768 * t) * np.exp(-t * 5.0)
        + 0.35 * np.sin(2 * math.pi * 2645 * t) * np.exp(-t * 7.5)
    )
    write_wav_mono(os.path.join(sfx_dir, "UI_TurnBell.wav"), bell * 0.7)


def synth_pad_chord(freqs, dur, amp=0.22):
    t = np.linspace(0, dur, int(SR * dur), endpoint=False, dtype=np.float32)
    out = np.zeros_like(t)
    for f in freqs:
        # Warm brass/strings blend with slight detune
        out += 0.45 * np.sin(2 * math.pi * f * t)
        out += 0.25 * np.sin(2 * math.pi * (f * 1.003) * t)
        out += 0.18 * np.sin(2 * math.pi * (f * 2.0) * t)
        out += 0.08 * np.sin(2 * math.pi * (f * 3.0) * t)
    env = np.minimum(1.0, np.minimum(t * 2.5, (dur - t) * 2.5))
    return lowpass(out * env * amp, 1400)


def generate_bgm():
    bgm_dir = os.path.join(OUT_ROOT, "BGM")
    ensure_dir(bgm_dir)

    # D minor somber maritime progression: Dm -> Bb -> Gm -> A7 (16s loop)
    chords_menu = [
        [73.42, 146.83, 174.61, 220.00],  # Dm
        [58.27, 116.54, 174.61, 233.08],  # Bb
        [98.00, 146.83, 196.00, 233.08],  # Gm
        [55.00, 110.00, 164.81, 220.00],  # A
    ]
    seg_dur = 4.0
    menu_buf = np.concatenate([synth_pad_chord(c, seg_dur, 0.25) for c in chords_menu])
    # Add slow solemn cello melody
    t = np.linspace(0, len(menu_buf) / SR, len(menu_buf), endpoint=False, dtype=np.float32)
    mel_notes = [(0.0, 2.0, 293.66), (2.0, 2.0, 349.23), (4.0, 3.0, 329.63), (7.0, 1.0, 293.66),
                 (8.0, 2.0, 261.63), (10.0, 2.0, 233.08), (12.0, 4.0, 220.00)]
    mel = np.zeros_like(menu_buf)
    for st, d, f in mel_notes:
        i0, i1 = int(st * SR), int((st + d) * SR)
        tt = np.linspace(0, d, i1 - i0, endpoint=False, dtype=np.float32)
        env = np.minimum(1.0, np.minimum(tt * 5.0, (d - tt) * 3.0))
        mel[i0:i1] += (np.sin(2 * math.pi * f * tt) + 0.35 * np.sin(4 * math.pi * f * tt)) * env * 0.18
    menu_L = add_simple_reverb(menu_buf + mel, 0.35)
    menu_R = add_simple_reverb(menu_buf + np.roll(mel, 400), 0.35)
    write_wav_stereo(os.path.join(bgm_dir, "BGM_MainMenu.wav"), menu_L, menu_R)

    # Low-intensity naval tension patrol (12s loop)
    patrol_chords = [
        [73.42, 110.00, 146.83],
        [69.30, 110.00, 146.83],
        [65.41, 110.00, 146.83],
    ]
    patrol = np.concatenate([synth_pad_chord(c, 4.0, 0.18) for c in patrol_chords])
    t = np.linspace(0, 12.0, len(patrol), endpoint=False, dtype=np.float32)
    pulse = (0.5 + 0.5 * np.sin(2 * math.pi * 0.5 * t)) * 0.12 * np.sin(2 * math.pi * 73.42 * t)
    write_wav_stereo(os.path.join(bgm_dir, "BGM_BattleCalm.wav"), patrol + pulse, patrol + np.roll(pulse, 220))

    # High-intensity combat brass & timpani (12s loop)
    combat = np.concatenate([synth_pad_chord(c, 3.0, 0.24) for c in chords_menu])[: int(12 * SR)]
    t = np.linspace(0, 12.0, len(combat), endpoint=False, dtype=np.float32)
    timpani = np.zeros_like(combat)
    for beat in np.arange(0, 12.0, 0.75):
        i0 = int(beat * SR)
        d = int(0.45 * SR)
        if i0 + d < len(timpani):
            tt = np.linspace(0, 0.45, d, dtype=np.float32)
            accent = 1.0 if (int(beat / 0.75) % 4 == 0) else 0.55
            timpani[i0 : i0 + d] += np.sin(2 * math.pi * (73.42 * np.exp(-tt * 1.2)) * tt) * np.exp(-tt * 7.5) * 0.38 * accent
    write_wav_stereo(os.path.join(bgm_dir, "BGM_BattleIntense.wav"), combat + timpani, combat + timpani * 0.95)

    # Victory / Defeat stingers (5s)
    vic = np.concatenate([synth_pad_chord([146.83, 220.00, 293.66, 369.99], 2.5, 0.30), synth_pad_chord([146.83, 220.00, 293.66, 440.00], 2.5, 0.32)])
    write_wav_stereo(os.path.join(bgm_dir, "BGM_Victory.wav"), add_simple_reverb(vic, 0.35), add_simple_reverb(vic, 0.35))
    defeat = synth_pad_chord([73.42, 110.00, 130.81, 174.61], 5.0, 0.28)
    write_wav_stereo(os.path.join(bgm_dir, "BGM_Defeat.wav"), add_simple_reverb(defeat, 0.4), add_simple_reverb(defeat, 0.4))


def generate_voices():
    """Generates tactical voiceovers via Windows SAPI + FFmpeg naval intercom bandpass filter."""
    voice_dir = os.path.join(OUT_ROOT, "Voices")
    ensure_dir(voice_dir)

    # (id, voice_hint, spoken_text)
    # Royal Navy uses English. German tactical reports require a de-DE voice.
    lines = [
        ("VO_EnemySpotted_UK", "en-US", "Enemy capital ships sighted on the horizon!"),
        ("VO_SalvoFire_UK", "en-US", "All main batteries, open fire!"),
        ("VO_TargetHit_UK", "en-US", "Direct hit on enemy vessel!"),
        ("VO_Straddle_UK", "en-US", "Target straddled! Hold range and fire again."),
        ("VO_FireAboard_UK", "en-US", "Warning, fire on deck! Damage control standing by."),
        ("VO_Flooding_UK", "en-US", "Hull breach! Taking on water!"),
        ("VO_EnemySunk_UK", "en-US", "Enemy warship going down!"),
        ("VO_GunsReady_UK", "en-US", "Main battery loaded and ready."),

        ("VO_EnemySpotted_DE", "de-DE", "Feindliche Großkampfschiffe am Horizont gesichtet!"),
        ("VO_SalvoFire_DE", "de-DE", "Alle schweren Geschütze, Feuer frei!"),
        ("VO_TargetHit_DE", "de-DE", "Volltreffer auf dem feindlichen Schiff!"),
        ("VO_Straddle_DE", "de-DE", "Ziel eingegabelt! Entfernung halten und erneut feuern!"),
        ("VO_FireAboard_DE", "de-DE", "Achtung, Feuer an Deck! Brandabwehr auf Gefechtsstation!"),
        ("VO_Flooding_DE", "de-DE", "Wassereinbruch! Leckabwehr sofort einsetzen!"),
        ("VO_EnemySunk_DE", "de-DE", "Das feindliche Kriegsschiff sinkt!"),
        ("VO_GunsReady_DE", "de-DE", "Schwere Artillerie geladen und feuerbereit!"),
    ]

    ps_cmds = ["Add-Type -AssemblyName System.Speech"]
    raw_files = []
    for clip_id, culture, text in lines:
        raw_wav = os.path.join(voice_dir, f"_raw_{clip_id}.wav")
        raw_files.append((clip_id, raw_wav))
        safe_text = text.replace("'", "''")
        ps_cmds.append(
            f"$s = New-Object System.Speech.Synthesis.SpeechSynthesizer; "
            f"$v = $s.GetInstalledVoices() | Where-Object {{ $_.VoiceInfo.Culture.Name -eq '{culture}' }} | Select-Object -First 1; "
            f"if (!$v) {{ throw 'Required voice culture missing: {culture}. Use generate_german_voices.py for de-DE.' }}; $s.SelectVoice($v.VoiceInfo.Name); "
            f"$s.Rate = 1; $s.SetOutputToWaveFile('{raw_wav}'); $s.Speak('{safe_text}'); $s.Dispose();"
        )

    ps_script = "\n".join(ps_cmds)
    subprocess.run(["powershell", "-NoProfile", "-Command", ps_script], check=True)

    # Apply naval intercom / radio EQ filter using ffmpeg
    for clip_id, raw_wav in raw_files:
        final_wav = os.path.join(voice_dir, f"{clip_id}.wav")
        if os.path.exists(FFMPEG) and os.path.exists(raw_wav):
            subprocess.run(
                [
                    FFMPEG, "-y", "-loglevel", "error", "-i", raw_wav,
                    "-af", "highpass=f=380,lowpass=f=3200,acompressor=threshold=-16dB:ratio=4,volume=1.35",
                    "-ar", "22050", "-ac", "1", final_wav,
                ],
                check=True,
            )
            os.remove(raw_wav)
        elif os.path.exists(raw_wav):
            os.replace(raw_wav, final_wav)


def main():
    print("Generating naval SFX...")
    generate_sfx()
    print("Generating naval BGM...")
    generate_bgm()
    print("Generating radio-filtered tactical voices...")
    generate_voices()
    print("All audio assets generated in:", OUT_ROOT)


if __name__ == "__main__":
    main()
