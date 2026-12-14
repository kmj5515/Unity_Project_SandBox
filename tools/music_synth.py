"""배경음악 임시곡 합성기 (외부 음원 없음, numpy).

    python tools/music_synth.py            # 두 곡을 Originals/SFX/Music/에 쓴다
    python tools/music_synth.py --out DIR  # 다른 곳에 쓴다

  Music_Title.wav    F장조 76 BPM, 16마디. 패드 + 오르골 선율 + 낮은 베이스. 잔잔한 타이틀.
  Music_Village.wav  C장조 100 BPM, 16마디. 뜯는 줄 아르페지오 + 마림바 선율 + 플루트 긴 음 + 셰이커.

둘 다 끝과 처음이 이어지는 반복곡이다. 잔향 꼬리를 곡 앞쪽에 겹쳐 넣어서(wrap) Wwise에서 무한 반복해도 이음매가 들리지 않는다.
48 kHz 16비트 스테레오, 피크 -3 dBFS. Suno 등으로 만든 곡이 생기면 같은 이름 wav로 덮어쓰고 사운드뱅크만 다시 생성하면 된다.
"""
import argparse
import os
import wave

import numpy as np
from scipy.signal import butter, lfilter

SR = 48000
RNG = np.random.default_rng(5515)


def hz(midi):
    return 440.0 * 2.0 ** ((midi - 69) / 12.0)


# ---------------------------------------------------------------- 악기

def adsr(n, a, d, s, r, sr=SR):
    """n 샘플 길이 음(노트 오프는 n - r). 초 단위 a/d/r, s는 0~1."""
    a, d, r = int(a * sr), int(d * sr), int(r * sr)
    env = np.zeros(n)
    hold = max(n - r, 1)
    t = np.arange(n)
    env = np.where(t < a, t / max(a, 1), 1.0)
    dec = (t >= a) & (t < a + d)
    env = np.where(dec, 1.0 - (1.0 - s) * (t - a) / max(d, 1), env)
    env = np.where(t >= a + d, s, env)
    rel = t >= hold
    level_at_release = env[min(hold, n - 1)]
    env = np.where(rel, level_at_release * (1.0 - (t - hold) / max(r, 1)), env)
    return np.clip(env, 0.0, 1.0)


def lowpass(x, cutoff, order=2):
    b, a = butter(order, cutoff / (SR / 2), btype="low")
    return lfilter(b, a, x)


def highpass(x, cutoff, order=2):
    b, a = butter(order, cutoff / (SR / 2), btype="high")
    return lfilter(b, a, x)


def pad(midi, dur):
    """따뜻한 패드: 살짝 어긋난 톱니 세 개를 낮게 걸러 느리게 부풀린다."""
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    x = np.zeros(n)
    for detune in (-0.06, 0.0, 0.07):
        ph = (f * 2 ** (detune / 12)) * t + RNG.random()
        x += 2.0 * (ph % 1.0) - 1.0
    x = lowpass(x / 3, 900 + f * 0.8)
    return x * adsr(n, 1.2, 0.5, 0.8, 1.6) * 0.22


def music_box(midi, dur):
    """오르골: 사인 + 비정수 배음, 빠른 감쇠."""
    n = int(max(dur, 1.8) * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    x = np.sin(2 * np.pi * f * t) * np.exp(-t * 2.2)
    x += 0.35 * np.sin(2 * np.pi * f * 2.0 * t) * np.exp(-t * 4.0)
    x += 0.18 * np.sin(2 * np.pi * f * 5.43 * t) * np.exp(-t * 9.0)
    x *= adsr(n, 0.003, 0.0, 1.0, 0.05)
    return x * 0.28


def marimba(midi, dur):
    n = int(max(dur, 1.0) * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    x = np.sin(2 * np.pi * f * t) * np.exp(-t * 5.0)
    x += 0.25 * np.sin(2 * np.pi * f * 4.0 * t) * np.exp(-t * 14.0)
    x += 0.08 * np.sin(2 * np.pi * f * 9.9 * t) * np.exp(-t * 30.0)
    x *= adsr(n, 0.002, 0.0, 1.0, 0.04)
    return x * 0.32


def pluck(midi, dur):
    """뜯는 줄(Karplus-Strong)."""
    n = int(max(dur, 1.2) * SR)
    period = int(SR / hz(midi))
    buf = RNG.uniform(-1, 1, period)
    buf = lowpass(buf, 3500)
    out = np.empty(n)
    idx = 0
    for i in range(n):
        out[i] = buf[idx]
        nxt = (idx + 1) % period
        buf[idx] = 0.996 * 0.5 * (buf[idx] + buf[nxt])
        idx = nxt
    out *= adsr(n, 0.002, 0.0, 1.0, 0.08)
    return out * 0.22


def flute(midi, dur):
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    vib = 1 + 0.004 * np.sin(2 * np.pi * 5.0 * t) * np.clip(t / 0.6, 0, 1)
    ph = np.cumsum(f * vib) / SR
    x = np.sin(2 * np.pi * ph) + 0.12 * np.sin(4 * np.pi * ph)
    breath = lowpass(RNG.normal(0, 1, n), 2500) * 0.03
    return (x + breath) * adsr(n, 0.25, 0.2, 0.85, 0.5) * 0.16


def bass(midi, dur):
    n = int(dur * SR)
    t = np.arange(n) / SR
    f = hz(midi)
    x = np.sin(2 * np.pi * f * t) + 0.2 * np.sin(4 * np.pi * f * t)
    return x * adsr(n, 0.02, 0.3, 0.7, 0.3) * 0.30


def shaker(dur=0.09):
    n = int(dur * SR)
    x = highpass(RNG.normal(0, 1, n), 6000)
    t = np.arange(n) / SR
    return x * np.exp(-t * 45) * 0.05


def soft_kick():
    n = int(0.25 * SR)
    t = np.arange(n) / SR
    f = 55 + 60 * np.exp(-t * 30)
    return np.sin(2 * np.pi * np.cumsum(f) / SR) * np.exp(-t * 14) * 0.22


# ---------------------------------------------------------------- 믹스

class Track:
    def __init__(self, bpm, bars, tail=6.0):
        self.beat = 60.0 / bpm
        self.loop_len = int(bars * 4 * self.beat * SR)
        self.buf = np.zeros((self.loop_len + int(tail * SR), 2))

    def add(self, sound, beat, pan=0.0, gain=1.0):
        start = int(beat * self.beat * SR)
        end = min(start + len(sound), len(self.buf))
        s = sound[: end - start] * gain
        left = np.cos((pan + 1) * np.pi / 4)
        right = np.sin((pan + 1) * np.pi / 4)
        self.buf[start:end, 0] += s * left * np.sqrt(2)
        self.buf[start:end, 1] += s * right * np.sqrt(2)

    def render(self, wet=0.25):
        dry = self.buf
        rev = np.stack([reverb(dry[:, 0], 0), reverb(dry[:, 1], 23)], axis=1)
        mix = dry * (1 - wet) + rev * wet
        # 꼬리를 앞으로 접어 넣어 반복 이음매를 없앤다.
        out = mix[: self.loop_len].copy()
        tail = mix[self.loop_len:]
        out[: len(tail)] += tail
        out = highpass(out.T, 30).T
        peak = np.max(np.abs(out))
        return out / peak * 10 ** (-3 / 20)


def reverb(x, spread):
    """작은 Freeverb: 빗살 8개 + 전역통과 4개."""
    combs = [1557, 1617, 1491, 1422, 1277, 1356, 1188, 1116]
    allpasses = [225, 556, 441, 341]
    scale = SR / 44100
    out = np.zeros_like(x)
    for d in combs:
        d = int((d + spread) * scale)
        y = np.zeros_like(x)
        fb, damp = 0.84, 0.3
        # 블록 단위 재귀(지연 d 샘플이라 d개씩 벡터로 처리할 수 있다)
        store = np.zeros(d)
        for i in range(0, len(x), d):
            seg = x[i:i + d]
            prev = y[i - d:i] if i >= d else np.zeros(d)
            prev = prev[: len(seg)]
            filt = prev * (1 - damp) + store[: len(seg)] * damp
            store[: len(seg)] = filt
            y[i:i + len(seg)] = seg + filt * fb
        out += y
    out /= len(combs)
    for d in allpasses:
        d = int((d + spread) * scale)
        y = np.zeros_like(out)
        buf = np.zeros(d)
        for i in range(0, len(out), d):
            seg = out[i:i + d]
            b = buf[: len(seg)]
            y[i:i + len(seg)] = -seg + b
            buf[: len(seg)] = seg + b * 0.5
        out = y
    return out


# ---------------------------------------------------------------- 곡

F3, A3, C4, D4, E4, F4, G4, A4, Bb3, Bb4, C5, D5, E5, F5, G5, A5 = 53, 57, 60, 62, 64, 65, 67, 69, 58, 70, 72, 74, 76, 77, 79, 81


def title_theme():
    tr = Track(bpm=76, bars=16)
    # 화음(마디별): Fmaj7 Dm7 Bbmaj7 C(sus4→C)
    chords = [
        (41, [57, 60, 64, 65]),   # F
        (38, [57, 60, 62, 65]),   # Dm7
        (34, [57, 62, 65, 58]),   # Bbmaj7
        (36, [60, 65, 67, 55]),   # Csus4
    ]
    melody_a = [
        (0, C5, 1.5), (1.5, A4, .5), (2, C5, 1), (3, F5, 1),
        (4, E5, 2), (6, D5, 1), (7, C5, 1),
        (8, D5, 1.5), (9.5, C5, .5), (10, Bb4, 1), (11, A4, 1),
        (12, G4, 3),
        (16, C5, 1.5), (17.5, A4, .5), (18, C5, 1), (19, F5, 1),
        (20, A5, 2), (22, G5, 1), (23, F5, 1),
        (24, E5, 1), (25, D5, 1), (26, C5, 1), (27, D5, 1),
        (28, E5, 3),
    ]
    melody_b = [
        (0, A5, 2), (2, G5, 1), (3, F5, 1),
        (4, E5, 1.5), (5.5, F5, .5), (6, D5, 2),
        (8, D5, 1), (9, F5, 1), (10, A5, 1), (11, G5, 1),
        (12, E5, 2), (14, G5, 2),
        (16, F5, 1.5), (17.5, E5, .5), (18, D5, 1), (19, C5, 1),
        (20, D5, 2), (22, E5, 1), (23, F5, 1),
        (24, G5, 1.5), (25.5, F5, .5), (26, E5, 1), (27, D5, 1),
        (28, C5, 4),
    ]
    for bar in range(16):
        root, tones = chords[bar % 4]
        beat = bar * 4
        for i, m in enumerate(tones):
            tr.add(pad(m, 4 * tr.beat + 0.3), beat, pan=-0.5 + i / 3, gain=0.8)
        tr.add(bass(root, 3.6 * tr.beat), beat, gain=0.9)
        if bar % 4 == 3:  # sus4 → 3도로 풀기
            tr.add(pad(64, 2 * tr.beat), beat + 2, pan=0.3, gain=0.5)
        # 오르골 분산화음: 8분음표, 높은 음역, 작게
        arp = sorted(tones)
        for k, idx in enumerate([0, 2, 1, 3, 2, 1, 3, 2]):
            tr.add(music_box(arp[idx] + 12, 0.5 * tr.beat), beat + k * 0.5, pan=0.4, gain=0.25)
    for start, mel in ((0, melody_a), (32, melody_b)):
        for b, m, d in mel:
            tr.add(music_box(m, d * tr.beat), start + b, pan=-0.15, gain=0.9)
    return tr.render(wet=0.32)


def village_theme():
    tr = Track(bpm=100, bars=16)
    C3, A2, F2, G2, D3 = 48, 45, 41, 43, 50
    chords = [
        (C3, [48, 55, 60, 64]),
        (A2, [45, 52, 57, 60]),
        (F2, [41, 48, 53, 57]),
        (G2, [43, 50, 55, 59]),
        (C3, [48, 55, 60, 64]),
        (A2, [45, 52, 57, 60]),
        (D3, [50, 57, 62, 65]),
        (G2, [43, 50, 55, 59]),
    ]
    B4 = 71
    marimba_a = [
        (0, E5, .5), (.5, G5, .5), (1, E5, .5), (1.5, D5, .5), (2, C5, 1), (3, G4, 1),
        (4, A4, .5), (4.5, C5, .5), (5, E5, 1), (6, D5, .5), (6.5, C5, .5), (7, A4, 1),
        (8, A4, .5), (8.5, C5, .5), (9, F5, 1), (10, E5, .5), (10.5, D5, .5), (11, C5, 1),
        (12, D5, 1.5), (13.5, B4, .5), (14, G4, 2),
    ]
    marimba_end = [
        (0, E5, .5), (.5, G5, .5), (1, E5, .5), (1.5, D5, .5), (2, C5, 1), (3, G4, 1),
        (4, A4, .5), (4.5, C5, .5), (5, E5, 1), (6, D5, .5), (6.5, C5, .5), (7, A4, 1),
        (8, F5, .5), (8.5, E5, .5), (9, D5, .5), (9.5, C5, .5), (10, D5, 1), (11, F5, 1),
        (12, G5, 1.5), (13.5, F5, .5), (14, D5, 1), (15, B4, 1),
    ]
    flute_b = [(0, G5, 4), (4, E5, 4), (8, A5, 2), (10, G5, 2), (12, D5, 4)]

    for bar in range(16):
        root, tones = chords[bar % 8]
        beat = bar * 4
        tr.add(bass(root, 1.8 * tr.beat), beat, gain=1.0)
        tr.add(bass(root + 7, 1.8 * tr.beat), beat + 2, gain=0.8)
        for k, idx in enumerate([0, 1, 2, 1, 3, 1, 2, 1]):
            tr.add(pluck(tones[idx] + 12, 0.5 * tr.beat), beat + k * 0.5, pan=-0.35, gain=0.8)
        tr.add(soft_kick(), beat, gain=0.8)
        tr.add(soft_kick(), beat + 2, gain=0.6)
        for k in range(4):
            tr.add(shaker(), beat + k + 0.5, pan=0.45, gain=1.0)
            tr.add(shaker(0.05), beat + k + 0.75, pan=0.45, gain=0.5)
    for b, m, d in marimba_a:
        tr.add(marimba(m, d * tr.beat), b, pan=0.25)
    for b, m, d in marimba_end:
        tr.add(marimba(m, d * tr.beat), 16 + b, pan=0.25)
    for b, m, d in flute_b:
        tr.add(flute(m, d * tr.beat), 32 + b, pan=0.1)
    for b, m, d in marimba_end:
        tr.add(marimba(m, d * tr.beat), 48 + b, pan=0.25)
    return tr.render(wet=0.22)


def write_wav(path, data):
    pcm = (np.clip(data, -1, 1) * 32767).astype("<i2")
    with wave.open(path, "wb") as w:
        w.setnchannels(2)
        w.setsampwidth(2)
        w.setframerate(SR)
        w.writeframes(pcm.tobytes())
    print(f"{path}  {len(data) / SR:.1f}초")


def main():
    here = os.path.dirname(os.path.abspath(__file__))
    default_out = os.path.join(here, "..", "SandBox", "HelloWorld_WwiseProject", "Originals", "SFX", "Music")
    p = argparse.ArgumentParser()
    p.add_argument("--out", default=default_out)
    args = p.parse_args()
    os.makedirs(args.out, exist_ok=True)
    write_wav(os.path.join(args.out, "Music_Title.wav"), title_theme())
    write_wav(os.path.join(args.out, "Music_Village.wav"), village_theme())


if __name__ == "__main__":
    main()
