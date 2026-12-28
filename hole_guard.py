import json
import sys
from pathlib import Path

PROJECT_DIR = Path(__file__).resolve().parent
OUT_PATH = PROJECT_DIR / "out_command.json"
SORTAMENT_PATH = PROJECT_DIR / "sortament.json"


def _num(data: dict, *keys: str, default: float = 0.0) -> float:
    for k in keys:
        if k in data and data[k] is not None:
            try:
                return float(data[k])
            except (TypeError, ValueError):
                pass
    return default


def validate_and_clamp_holes(payload: dict, edge_margin: float = 5.0) -> tuple[dict, list[str]]:
    warnings: list[str] = []
    elem_type = str(payload.get("element_type") or payload.get("type") or "plate").lower()

    if elem_type in ("column", "beam"):
        span_x = _num(payload, "flange_width", "width", "length", default=200.0)
        span_y = _num(payload, "length", "width", default=300.0)
    else:
        span_x = _num(payload, "length", "width", default=300.0)
        span_y = _num(payload, "width", "length", default=200.0)

    half_x = span_x / 2.0
    half_y = span_y / 2.0

    holes = payload.get("holes")
    if not isinstance(holes, list) or not holes:
        return payload, warnings

    cleaned = []
    for idx, h in enumerate(holes):
        if not isinstance(h, dict):
            continue
        x = _num(h, "x", "X", default=0.0)
        y = _num(h, "y", "Y", default=0.0)
        d = max(0.0, _num(h, "diameter", "d", "Diameter", default=16.0))
        r = d / 2.0

        min_x = -half_x + r + edge_margin
        max_x = half_x - r - edge_margin
        min_y = -half_y + r + edge_margin
        max_y = half_y - r - edge_margin

        new_x = x
        new_y = y
        moved = False

        if min_x <= max_x:
            if x < min_x or x > max_x:
                new_x = max(min_x, min(max_x, x))
                moved = True
        if min_y <= max_y:
            if y < min_y or y > max_y:
                new_y = max(min_y, min(max_y, y))
                moved = True

        if moved:
            warnings.append(
                f"hole[{idx}] shifted ({x:.1f}, {y:.1f}) -> ({new_x:.1f}, {new_y:.1f}) "
                f"[d={d:.1f}, bounds=±{half_x:.1f}x±{half_y:.1f}, margin={edge_margin:.1f}]"
            )
            h = dict(h)
            h["x"] = round(new_x, 2)
            h["y"] = round(new_y, 2)

        cleaned.append(h)

    payload["holes"] = cleaned
    return payload, warnings


def main() -> int:
    if not OUT_PATH.exists():
        print(f"Missing {OUT_PATH}", file=sys.stderr)
        return 1

    data = json.loads(OUT_PATH.read_text(encoding="utf-8"))
    data, warnings = validate_and_clamp_holes(data)

    if warnings:
        OUT_PATH.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print("Hole collision warnings (clamped):")
        for w in warnings:
            print(" -", w)
    else:
        print("Holes check OK: no collisions.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
