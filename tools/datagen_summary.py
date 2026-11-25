"""데이터 생성 세트 검사·요약 (DataGenBatch 가 세트마다 실행).
- check_eval_set.py 와 같은 규칙: GT 중심이 화면 아래 절반(cy >= 256), GT 픽셀의 25% 이상이 같은 자세 Empty 와 sRGB 평균차 > 6
- excluded.csv: 실패 샘플(경로, 사유, 값)
- summary.txt: 샘플 수, 제외 수, 물·콜라 비율, 밝음·어두움 비율, 헤드라이트 켬 비율, 가시성 최소·중앙값,
  웅덩이 안쪽이 바로 바깥 바닥보다 1.5배 이상 밝은 비율
Usage: python tools/datagen_summary.py OUT_ROOT
"""
import csv, os, sys, subprocess
import numpy as np
from PIL import Image

root = sys.argv[1]
MIN_VIS, THR = 0.25, 6

def load_rgb(p): return np.asarray(Image.open(p).convert('RGB')).astype(np.int16)
def lin(a):
    a = a.astype(np.float64) / 255.0
    return np.where(a <= 0.04045, a / 12.92, ((a + 0.055) / 1.055) ** 2.4) @ np.array([0.2126, 0.7152, 0.0722])

def dilate(m, r):
    out = m.copy()
    for _ in range(r):
        o = out.copy()
        o[1:, :] |= out[:-1, :]; o[:-1, :] |= out[1:, :]; o[:, 1:] |= out[:, :-1]; o[:, :-1] |= out[:, 1:]
        out = o
    return out

rows = {}
csv_path = os.path.join(root, 'metadata.csv')
if os.path.exists(csv_path):
    for r in csv.DictReader(open(csv_path, encoding='utf-8')):
        rows[os.path.normpath(r['rgb_path'])] = r   # 이어하기로 중복되면 마지막 행

liquid = [r for r in rows.values() if r.get('has_liquid') == 'True']
excluded, vis_list, bright_inside = [], [], 0
for r in liquid:
    rgb_p, gt_p = r['rgb_path'], r['gt_path']
    if not (os.path.exists(rgb_p) and os.path.exists(gt_p)):
        excluded.append((rgb_p, 'missing_file', '')); continue
    g = np.asarray(Image.open(gt_p).convert('L')) > 127
    n = int(g.sum())
    if n == 0:
        excluded.append((rgb_p, 'empty_gt', '')); continue
    cy = int(np.nonzero(g)[0].mean())
    base = os.path.basename(rgb_p).replace('_rgb.png', '_empty_rgb.png')
    emp = os.path.join(root, 'Empty', base)
    rgb = load_rgb(rgb_p)
    vis = None
    if os.path.exists(emp):
        d = np.abs(rgb - load_rgb(emp)).mean(axis=2)
        vis = float((d[g] > THR).mean())
        vis_list.append(vis)
    L = lin(rgb)
    ring = dilate(g, 14) & ~dilate(g, 6)
    if ring.any() and L[ring].mean() > 1e-6 and L[g].mean() / L[ring].mean() >= 1.5:
        bright_inside += 1
    reasons = []
    if cy < 256: reasons.append('gt_upper_half')
    if vis is None: reasons.append('no_empty_pair')
    elif vis < MIN_VIS: reasons.append('not_visible')
    if reasons:
        excluded.append((rgb_p, '+'.join(reasons), 'vis=%.3f cy=%d' % (vis if vis is not None else -1, cy)))

with open(os.path.join(root, 'excluded.csv'), 'w', encoding='utf-8', newline='') as f:
    w = csv.writer(f); w.writerow(['rgb_path', 'reason', 'detail'])
    for e in excluded: w.writerow(e)

def frac(pred, items): return (sum(1 for x in items if pred(x)) / len(items)) if items else 0.0
poses = {}
for r in rows.values():
    key = (r['floor_key'], r['seed'], r['pose'])
    poses[key] = r
lines = [
    'set: ' + root,
    'samples (liquid): %d   (all images incl. empty: %d)' % (len(liquid), len(rows)),
    'excluded: %d (%.1f%%)' % (len(excluded), 100.0 * len(excluded) / max(len(liquid), 1)),
    'water / cola: %.1f%% / %.1f%%' % (100 * frac(lambda r: r.get('liquid_type', 'water') != 'cola', liquid), 100 * frac(lambda r: r.get('liquid_type') == 'cola', liquid)),
    'bright / dark (per pose): %.1f%% / %.1f%%' % (100 * frac(lambda r: r['dark_scene'] != 'True', list(poses.values())), 100 * frac(lambda r: r['dark_scene'] == 'True', list(poses.values()))),
    'headlight on (per pose): %.1f%%' % (100 * frac(lambda r: r.get('head_level', '0') not in ('', '0'), list(poses.values()))),
    'visibility min / median: %s / %s' % (('%.3f' % min(vis_list)) if vis_list else '-', ('%.3f' % float(np.median(vis_list))) if vis_list else '-'),
    'puddle inside >= 1.5x floor: %.1f%% (%d)' % (100.0 * bright_inside / max(len(liquid), 1), bright_inside),
]
open(os.path.join(root, 'summary.txt'), 'w', encoding='utf-8').write('\n'.join(lines) + '\n')
print('\n'.join(lines))

# 기존 검사 스크립트도 실행해 로그로 남김
chk = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '.tmp', 'eval', 'check_eval_set.py')
if os.path.exists(chk):
    with open(os.path.join(root, 'check_log.txt'), 'w', encoding='utf-8') as f:
        subprocess.run([sys.executable, chk, root], stdout=f, stderr=subprocess.STDOUT)
