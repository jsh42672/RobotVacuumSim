from __future__ import annotations

import argparse
import csv
import json
from collections import Counter
from dataclasses import dataclass
from pathlib import Path
from typing import Any


DEFAULT_ROOT = Path("Assets/StreamingAssets/Logs/RobotViewDebugDetectCaptures")


@dataclass
class FrameRecord:
    frame_index: int
    captured_at_utc: str
    status: str
    confidence: float
    miou: float
    precision: float
    recall: float
    f1_score: float
    fps: float
    predicted_pixel_ratio: float
    gt_pixel_ratio: float
    gt_count: int
    prediction_count: int
    best_iou: float
    mean_matched_iou: float
    rgb_file: str
    gt_mask_file: str
    pred_mask_file: str
    meta_file: str
    prediction_file: str
    segmentation_file: str

    @property
    def detect_like(self) -> bool:
        return self.status in {"Detected", "Success", "LowIoU", "FalsePositive"}

    @property
    def gt_zero_detect(self) -> bool:
        return self.gt_count == 0 and self.detect_like


def parse_args() -> argparse.Namespace:
    parser = argparse.ArgumentParser(description="Generate a debug-detect capture report.")
    parser.add_argument("--root", type=Path, default=DEFAULT_ROOT, help="Debug-detect capture root directory")
    parser.add_argument("--session", type=Path, default=None, help="Specific session directory to analyze")
    return parser.parse_args()


def latest_session(root: Path) -> Path:
    sessions = [path for path in root.iterdir() if path.is_dir()]
    if not sessions:
        raise FileNotFoundError(f"No session directories found under {root}")
    return max(sessions, key=lambda path: path.stat().st_mtime)


def read_csv_rows(path: Path) -> list[dict[str, str]]:
    with path.open("r", encoding="utf-8", newline="") as handle:
        return list(csv.DictReader(handle))


def read_json(path: Path) -> dict[str, Any]:
    with path.open("r", encoding="utf-8") as handle:
        return json.load(handle)


def build_frame_records(session_dir: Path) -> list[FrameRecord]:
    segmentation_rows = {
        int(row["frame_index"]): row
        for row in read_csv_rows(session_dir / "segmentation_summary.csv")
    }
    prediction_rows = {
        int(row["frame_index"]): row
        for row in read_csv_rows(session_dir / "prediction_summary.csv")
    }

    frames: list[FrameRecord] = []
    for frame_index in sorted(segmentation_rows):
        seg = segmentation_rows[frame_index]
        pred = prediction_rows.get(frame_index, {})
        meta_path = session_dir / f"frame_{frame_index:05d}_meta.json"
        meta = read_json(meta_path)
        seg_json = read_json(session_dir / f"frame_{frame_index:05d}_segmentation.json")

        frames.append(
            FrameRecord(
                frame_index=frame_index,
                captured_at_utc=seg["captured_at_utc"],
                status=seg["status"],
                confidence=float(seg["confidence"]),
                miou=float(seg["miou"]),
                precision=float(seg["precision"]),
                recall=float(seg["recall"]),
                f1_score=float(seg["f1_score"]),
                fps=float(seg["fps"]),
                predicted_pixel_ratio=float(seg["predicted_pixel_ratio"]),
                gt_pixel_ratio=float(seg["gt_pixel_ratio"]),
                gt_count=int(pred.get("gt_count", 0) or 0),
                prediction_count=int(pred.get("prediction_count", 0) or 0),
                best_iou=float(pred.get("best_iou", 0) or 0),
                mean_matched_iou=float(pred.get("mean_matched_iou", 0) or 0),
                rgb_file=meta["rgbFileName"],
                gt_mask_file=meta["maskFileName"],
                pred_mask_file=seg_json.get("maskFileName", ""),
                meta_file=meta_path.name,
                prediction_file=f"frame_{frame_index:05d}_prediction.json",
                segmentation_file=f"frame_{frame_index:05d}_segmentation.json",
            )
        )

    return frames


def pct(count: int, total: int) -> float:
    return 0.0 if total <= 0 else (count * 100.0 / total)


def build_summary(frames: list[FrameRecord]) -> dict[str, Any]:
    status_counts = Counter(frame.status for frame in frames)
    detect_frames = [frame for frame in frames if frame.detect_like]
    gt_zero_detect_frames = [frame for frame in frames if frame.gt_zero_detect]
    success_like_frames = [frame for frame in frames if frame.status == "Success"]
    low_iou_frames = [frame for frame in frames if frame.status == "LowIoU"]
    false_positive_frames = [frame for frame in frames if frame.status == "FalsePositive"]

    return {
        "frame_count": len(frames),
        "status_counts": dict(status_counts),
        "status_percentages": {status: pct(count, len(frames)) for status, count in sorted(status_counts.items())},
        "detect_frame_count": len(detect_frames),
        "success_count": len(success_like_frames),
        "low_iou_count": len(low_iou_frames),
        "false_positive_count": len(false_positive_frames),
        "gt_zero_detect_count": len(gt_zero_detect_frames),
        "gt_zero_detect_ratio_among_detect_frames": pct(len(gt_zero_detect_frames), len(detect_frames)),
        "frames": [
            {
                "frame_index": frame.frame_index,
                "status": frame.status,
                "gt_count": frame.gt_count,
                "best_iou": frame.best_iou,
                "miou": frame.miou,
                "precision": frame.precision,
                "recall": frame.recall,
                "predicted_pixel_ratio": frame.predicted_pixel_ratio,
                "gt_pixel_ratio": frame.gt_pixel_ratio,
            }
            for frame in frames
        ],
    }


def write_summary_json(session_dir: Path, summary: dict[str, Any]) -> Path:
    out_path = session_dir / "debug_detect_report_summary.json"
    out_path.write_text(json.dumps(summary, ensure_ascii=False, indent=2), encoding="utf-8")
    return out_path


def status_badge(status: str) -> str:
    if status == "Success":
        return '<span style="color:#18794e;font-weight:700">Success</span>'
    if status == "LowIoU":
        return '<span style="color:#b25e09;font-weight:700">LowIoU</span>'
    if status == "FalsePositive":
        return '<span style="color:#b42318;font-weight:700">FalsePositive</span>'
    if status == "Detected":
        return '<span style="color:#155eef;font-weight:700">Detected</span>'
    return status


def write_html_report(session_dir: Path, frames: list[FrameRecord], summary: dict[str, Any]) -> Path:
    rows = []
    for frame in frames:
        gt_note = "GT=0 detect" if frame.gt_zero_detect else ""
        rows.append(
            f"""
            <tr>
              <td>{frame.frame_index}</td>
              <td>{status_badge(frame.status)}</td>
              <td>{frame.gt_count}</td>
              <td>{frame.prediction_count}</td>
              <td>{frame.confidence:.3f}</td>
              <td>{frame.miou:.3f}</td>
              <td>{frame.precision:.3f}</td>
              <td>{frame.recall:.3f}</td>
              <td>{frame.best_iou:.3f}</td>
              <td>{frame.predicted_pixel_ratio:.4f}</td>
              <td>{frame.gt_pixel_ratio:.4f}</td>
              <td>{gt_note}</td>
            </tr>
            <tr>
              <td colspan="12">
                <div style="display:grid;grid-template-columns:repeat(3,minmax(220px,1fr));gap:12px;align-items:start">
                  <figure><figcaption>RGB</figcaption><img src="{frame.rgb_file}" style="width:100%;border:1px solid #ddd"></figure>
                  <figure><figcaption>GT Mask</figcaption><img src="{frame.gt_mask_file}" style="width:100%;border:1px solid #ddd"></figure>
                  <figure><figcaption>Pred Mask</figcaption><img src="{frame.pred_mask_file}" style="width:100%;border:1px solid #ddd"></figure>
                </div>
                <div style="margin-top:8px;font-family:monospace;font-size:12px">
                  meta: {frame.meta_file} |
                  pred: {frame.prediction_file} |
                  seg: {frame.segmentation_file}
                </div>
              </td>
            </tr>
            """
        )

    status_items = "".join(
        f"<li>{status}: {count} ({pct(count, summary['frame_count']):.1f}%)</li>"
        for status, count in sorted(summary["status_counts"].items())
    )

    html = f"""<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8">
  <title>Debug Detect Report</title>
  <style>
    body {{ font-family: Arial, sans-serif; margin: 24px; color: #111; }}
    table {{ border-collapse: collapse; width: 100%; margin-top: 16px; }}
    th, td {{ border: 1px solid #ddd; padding: 8px; vertical-align: top; }}
    th {{ background: #f5f5f5; }}
    figure {{ margin: 0; }}
    figcaption {{ font-weight: 700; margin-bottom: 6px; }}
    .summary-grid {{ display:grid;grid-template-columns:repeat(2,minmax(280px,1fr));gap:20px; }}
    code {{ background:#f5f5f5;padding:2px 4px;border-radius:4px; }}
  </style>
</head>
<body>
  <h1>Debug Detect Report</h1>
  <p>Session: <code>{session_dir.name}</code></p>
  <div class="summary-grid">
    <div>
      <h2>Summary</h2>
      <ul>
        <li>Total captured detect frames: {summary['frame_count']}</li>
        <li>Detect-like frames: {summary['detect_frame_count']}</li>
        <li>GT=0 detect frames: {summary['gt_zero_detect_count']} ({summary['gt_zero_detect_ratio_among_detect_frames']:.1f}% of detect-like)</li>
      </ul>
    </div>
    <div>
      <h2>Status Split</h2>
      <ul>{status_items}</ul>
    </div>
  </div>
  <h2>Frames</h2>
  <table>
    <thead>
      <tr>
        <th>Frame</th>
        <th>Status</th>
        <th>GT</th>
        <th>Pred</th>
        <th>Conf</th>
        <th>mIoU</th>
        <th>Prec</th>
        <th>Recall</th>
        <th>Box IoU</th>
        <th>Pred Ratio</th>
        <th>GT Ratio</th>
        <th>Flag</th>
      </tr>
    </thead>
    <tbody>
      {''.join(rows)}
    </tbody>
  </table>
</body>
</html>
"""
    out_path = session_dir / "debug_detect_report.html"
    out_path.write_text(html, encoding="utf-8")
    return out_path


def write_markdown_report(session_dir: Path, summary: dict[str, Any]) -> Path:
    frame_count = summary["frame_count"]
    status_lines = "\n".join(
        f"- `{status}`: {count} ({pct(count, frame_count):.1f}%)"
        for status, count in sorted(summary["status_counts"].items())
    )
    md = f"""# Debug Detect Report

Session: `{session_dir.name}`

## Summary

- Total captured detect frames: {summary['frame_count']}
- Detect-like frames: {summary['detect_frame_count']}
- GT=0 detect frames: {summary['gt_zero_detect_count']} ({summary['gt_zero_detect_ratio_among_detect_frames']:.1f}% of detect-like)
- Success count: {summary['success_count']}
- LowIoU count: {summary['low_iou_count']}
- FalsePositive count: {summary['false_positive_count']}

## Status Split

{status_lines}

## Artifacts

- `debug_detect_report.html`
- `debug_detect_report_summary.json`
- `frame_XXXXX_rgb.png`
- `frame_XXXXX_mask.png`
- `frame_XXXXX_segmentation_mask.png`
"""
    out_path = session_dir / "debug_detect_report.md"
    out_path.write_text(md, encoding="utf-8")
    return out_path


def main() -> None:
    args = parse_args()
    root = args.root.resolve()
    session_dir = args.session.resolve() if args.session else latest_session(root).resolve()

    frames = build_frame_records(session_dir)
    summary = build_summary(frames)
    summary_path = write_summary_json(session_dir, summary)
    html_path = write_html_report(session_dir, frames, summary)
    md_path = write_markdown_report(session_dir, summary)

    print(session_dir)
    print(summary_path)
    print(html_path)
    print(md_path)


if __name__ == "__main__":
    main()
