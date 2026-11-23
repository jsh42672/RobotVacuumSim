"""
Liquid shape mask generator — 512x512 grayscale PNG, numpy only.
Usage:
  python tools/generate_liquid_masks.py          # lookdev 2종 (mask_000, mask_001)
  python tools/generate_liquid_masks.py --all    # 20종 전체 생성
각 마스크는 seed=42+index 로 고정 재현 가능.
"""
import os, sys, struct, zlib
import numpy as np

SIZE    = 512
OUT_DIR = os.path.join(os.path.dirname(os.path.abspath(__file__)),
                       "..", "Assets", "Textures", "LiquidMasks")

# ── PNG 저장 ─────────────────────────────────────────────────────────────────
def save_png_gray(path, arr):
    """arr: (H,W) uint8"""
    h, w = arr.shape
    def chunk(ctype, data):
        crc = zlib.crc32(ctype + data) & 0xFFFFFFFF
        return struct.pack(">I", len(data)) + ctype + data + struct.pack(">I", crc)
    rows = b"".join(b"\x00" + bytes(arr[r]) for r in range(h))
    png  = (b"\x89PNG\r\n\x1a\n"
            + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 0, 0, 0, 0))
            + chunk(b"IDAT", zlib.compress(rows, 6))
            + chunk(b"IEND", b""))
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(png)
    print(f"  saved {os.path.basename(path)}")

def grid():
    y, x = np.mgrid[-1:1:SIZE*1j, -1:1:SIZE*1j]
    return x.astype(np.float32), y.astype(np.float32)

def gauss(x, y, cx, cy, rx, ry, strength=1.0):
    return strength * np.exp(-(((x-cx)/rx)**2 + ((y-cy)/ry)**2))

def to_mask(field, lo=0.3, hi=0.9):
    out = np.clip((field - lo) / max(hi - lo, 1e-5), 0.0, 1.0)
    return (out * 255).astype(np.uint8)

# ── 형태 함수 (모두 rng 사용, 호출마다 다른 결과) ───────────────────────────

def make_oval_puddle(rng):
    """불규칙 타원 웅덩이 (물 대표)"""
    x, y = grid()
    rx = rng.uniform(0.42, 0.65)
    ry = rng.uniform(0.28, 0.45)
    f  = gauss(x, y, rng.uniform(-0.05,0.05), rng.uniform(-0.05,0.05), rx, ry)
    for _ in range(rng.integers(2, 5)):
        cx = rng.uniform(-0.35, 0.35)
        cy = rng.uniform(-0.25, 0.25)
        f += gauss(x, y, cx, cy,
                   rng.uniform(0.10, 0.22), rng.uniform(0.08, 0.16),
                   rng.uniform(0.25, 0.50))
    for _ in range(rng.integers(1, 3)):
        cx = rng.uniform(-0.45, 0.45)
        cy = rng.uniform(-0.35, 0.35)
        f -= gauss(x, y, cx, cy,
                   rng.uniform(0.06, 0.12), rng.uniform(0.05, 0.09),
                   rng.uniform(0.12, 0.25))
    return to_mask(np.clip(f, 0, 1), lo=rng.uniform(0.24,0.32), hi=rng.uniform(0.80,0.90))

def make_spill_streak(rng):
    """흘림·줄기 (방향성 있는 형태)"""
    x, y = grid()
    ang = rng.uniform(-0.4, 0.4)
    xr =  x*np.cos(ang) + y*np.sin(ang)
    yr = -x*np.sin(ang) + y*np.cos(ang)
    length = rng.uniform(0.55, 0.80)
    width  = rng.uniform(0.10, 0.20)
    f  = gauss(xr, yr, 0, 0, length, width)
    # 한쪽 끝 웅덩이
    f += gauss(xr, yr, rng.uniform(0.45,0.65), rng.uniform(-0.08,0.08),
               rng.uniform(0.16,0.26), rng.uniform(0.14,0.22), rng.uniform(0.45,0.70))
    # 반대쪽 얇은 끝
    f += gauss(xr, yr, rng.uniform(-0.65,-0.40), rng.uniform(-0.06,0.06),
               rng.uniform(0.08,0.16), rng.uniform(0.06,0.12), rng.uniform(0.30,0.50))
    # 방울 가지
    for _ in range(rng.integers(1, 4)):
        f += gauss(xr, yr, rng.uniform(-0.5,0.5), rng.uniform(-0.3,0.3),
                   rng.uniform(0.06,0.12), rng.uniform(0.05,0.10),
                   rng.uniform(0.18,0.35))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.20,0.28), hi=rng.uniform(0.78,0.88))

def make_branched_puddle(rng):
    """중심+가지 형태"""
    x, y = grid()
    r0 = rng.uniform(0.30, 0.48)
    f  = gauss(x, y, 0, 0, r0, r0 * rng.uniform(0.7,1.0))
    n_branch = rng.integers(3, 6)
    for i in range(n_branch):
        ang = 2*np.pi * i / n_branch + rng.uniform(-0.3, 0.3)
        r   = rng.uniform(0.22, 0.52)
        cx, cy = r*np.cos(ang), r*np.sin(ang)
        bw = rng.uniform(0.08, 0.16)
        # 가지 (줄기)
        blen = rng.uniform(r*0.3, r*0.7)
        f += gauss(x, y, cx*0.5, cy*0.5, blen*abs(np.cos(ang))+bw, blen*abs(np.sin(ang))+bw,
                   rng.uniform(0.20, 0.42))
        # 가지 끝 방울
        f += gauss(x, y, cx, cy, bw, bw*rng.uniform(0.6,1.4), rng.uniform(0.25,0.50))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.22,0.30), hi=rng.uniform(0.78,0.88))

def make_drop_cluster(rng):
    """방울 무리 (여러 개의 작은 방울)"""
    x, y = grid()
    f = np.zeros_like(x)
    n = rng.integers(4, 10)
    for _ in range(n):
        cx = rng.uniform(-0.60, 0.60)
        cy = rng.uniform(-0.45, 0.45)
        rx = rng.uniform(0.05, 0.20)
        ry = rx * rng.uniform(0.6, 1.4)
        f += gauss(x, y, cx, cy, rx, ry, rng.uniform(0.45, 1.0))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.18,0.26), hi=rng.uniform(0.76,0.86))

def make_thin_trail(rng):
    """얇은 흘림 궤적"""
    x, y = grid()
    ang = rng.uniform(-0.5, 0.5)
    xr =  x*np.cos(ang) + y*np.sin(ang)
    yr = -x*np.sin(ang) + y*np.cos(ang)
    w = rng.uniform(0.06, 0.12)
    f  = gauss(xr, yr, 0, 0, rng.uniform(0.65,0.82), w)
    # 양 끝 방울
    f += gauss(xr, yr, rng.uniform(-0.70,-0.50), rng.uniform(-0.08,0.08),
               rng.uniform(0.14,0.22), rng.uniform(0.14,0.22), rng.uniform(0.45,0.65))
    f += gauss(xr, yr, rng.uniform(0.50,0.72), rng.uniform(-0.08,0.08),
               rng.uniform(0.10,0.18), rng.uniform(0.10,0.18), rng.uniform(0.40,0.60))
    # 중간 불규칙
    for _ in range(rng.integers(1,3)):
        f += gauss(xr, yr, rng.uniform(-0.4,0.4), rng.uniform(-0.1,0.1),
                   w*rng.uniform(1.2,2.0), w*rng.uniform(0.8,1.5), rng.uniform(0.15,0.30))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.18,0.26), hi=rng.uniform(0.76,0.84))

def make_impact_scatter(rng):
    """낙하 충격 (중앙 + 주변 튀김)"""
    x, y = grid()
    r0 = rng.uniform(0.18, 0.32)
    f  = gauss(x, y, 0, 0, r0, r0, rng.uniform(0.80,1.0))
    n_splash = rng.integers(5, 12)
    for _ in range(n_splash):
        ang = rng.uniform(0, 2*np.pi)
        r   = rng.uniform(0.25, 0.68)
        cx, cy = r*np.cos(ang), r*np.sin(ang)
        rr  = rng.uniform(0.025, 0.10)
        f  += gauss(x, y, cx, cy, rr, rr*rng.uniform(0.5,1.8),
                    rng.uniform(0.25,0.72))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.18,0.26), hi=rng.uniform(0.74,0.84))

def make_compact_round(rng):
    """소형 원형·타원 (작은 물방울)"""
    x, y = grid()
    cx0 = rng.uniform(-0.12, 0.12)
    cy0 = rng.uniform(-0.12, 0.12)
    rx  = rng.uniform(0.28, 0.45)
    ry  = rx * rng.uniform(0.65, 1.0)
    f   = gauss(x, y, cx0, cy0, rx, ry)
    # 약한 한쪽 돌출
    f  += gauss(x, y, cx0 + rng.uniform(0.20,0.35), cy0 + rng.uniform(-0.10,0.10),
                rng.uniform(0.08,0.14), rng.uniform(0.06,0.12), rng.uniform(0.20,0.40))
    # 오목 패임
    f  -= gauss(x, y, cx0 + rng.uniform(-0.15,0.15), cy0 + rng.uniform(-0.15,0.15),
                rng.uniform(0.07,0.12), rng.uniform(0.05,0.10), rng.uniform(0.10,0.22))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.26,0.34), hi=rng.uniform(0.82,0.92))

def make_corner_leak(rng):
    """모서리 흘림 (한 방향으로 쏟아지는 형태)"""
    x, y = grid()
    ang = rng.uniform(0, 2*np.pi)
    xr  =  x*np.cos(ang) + y*np.sin(ang)
    yr  = -x*np.sin(ang) + y*np.cos(ang)
    # 한쪽 끝에 메인 풀
    cx0 = rng.uniform(-0.5, -0.3)
    f   = gauss(xr, yr, cx0, 0, rng.uniform(0.22,0.38), rng.uniform(0.22,0.35), 0.9)
    # 반대쪽으로 가는 줄기 (점점 가늘어짐)
    n_seg = rng.integers(4, 8)
    for i in range(n_seg):
        t = (i + 1) / n_seg
        f += gauss(xr, yr, cx0 + t * rng.uniform(0.8,1.3), rng.uniform(-0.1,0.1),
                   rng.uniform(0.08,0.15) * (1-t*0.6),
                   rng.uniform(0.06,0.12) * (1-t*0.6),
                   rng.uniform(0.30,0.60))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.20,0.28), hi=rng.uniform(0.76,0.86))

def make_crescent_drip(rng):
    """초승달·반원 웅덩이 + 아래 방울"""
    x, y = grid()
    r  = rng.uniform(0.35, 0.52)
    # 큰 원
    f  = gauss(x, y, 0, 0, r, r * rng.uniform(0.75,1.0))
    # 한쪽 오목 (초승달)
    cx_cut = rng.uniform(0.15, 0.30)
    f -= gauss(x, y, cx_cut, rng.uniform(-0.08,0.08),
               rng.uniform(0.20,0.32), rng.uniform(0.18,0.28), rng.uniform(0.50,0.75))
    # 아래쪽 방울
    for _ in range(rng.integers(1,4)):
        f += gauss(x, y, rng.uniform(-0.3,0.3), rng.uniform(-0.65,-0.35),
                   rng.uniform(0.06,0.14), rng.uniform(0.06,0.14),
                   rng.uniform(0.30,0.60))
    return to_mask(np.clip(f,0,1), lo=rng.uniform(0.22,0.32), hi=rng.uniform(0.78,0.88))

SHAPE_FUNCS = [
    make_oval_puddle,     # 0,1,2
    make_spill_streak,    # 3,4
    make_branched_puddle, # 5,6
    make_drop_cluster,    # 7,8
    make_thin_trail,      # 9,10
    make_impact_scatter,  # 11,12
    make_compact_round,   # 13,14
    make_corner_leak,     # 15,16
    make_crescent_drip,   # 17,18,19
]

# 20종 함수 배치 (형태 타입 지정)
MASK_PLAN = [
    0,  # 000: oval
    0,  # 001: oval (lookdev 2종은 같은 함수, seed 다름)
    0,  # 002: oval
    1,  # 003: streak
    1,  # 004: streak
    2,  # 005: branched
    2,  # 006: branched
    3,  # 007: drop_cluster
    3,  # 008: drop_cluster
    4,  # 009: thin_trail
    4,  # 010: thin_trail
    5,  # 011: impact_scatter
    5,  # 012: impact_scatter
    6,  # 013: compact_round
    6,  # 014: compact_round
    7,  # 015: corner_leak
    7,  # 016: corner_leak
    8,  # 017: crescent_drip
    8,  # 018: crescent_drip
    8,  # 019: crescent_drip
]

def generate(indices):
    os.makedirs(OUT_DIR, exist_ok=True)
    for i in indices:
        func_idx = MASK_PLAN[i] if i < len(MASK_PLAN) else i % len(SHAPE_FUNCS)
        func     = SHAPE_FUNCS[func_idx]
        rng      = np.random.default_rng(42 + i)   # 마스크별 고정 seed
        arr      = func(rng)
        save_png_gray(os.path.join(OUT_DIR, f"mask_{i:03d}.png"), arr)

if __name__ == "__main__":
    all_mode = "--all" in sys.argv
    if all_mode:
        targets = list(range(20))
    else:
        targets = [0, 1]
    print(f"Generating {len(targets)} mask(s) → {OUT_DIR}")
    generate(targets)
    print("Done.")
