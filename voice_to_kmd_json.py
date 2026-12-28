from hole_guard import validate_and_clamp_holes
﻿import json
import os
from pathlib import Path
from typing import Literal, Optional

from google import genai
from google.genai import types
from pydantic import BaseModel, Field

BASE_DIR = Path(__file__).parent
SORTAMENT_PATH = BASE_DIR / "sortament.json"


class Vec3(BaseModel):
    x: float = 0.0
    y: float = 0.0
    z: float = 0.0


class Hole(BaseModel):
    x_mm: float
    y_mm: float
    diameter_mm: float
    axis: Literal["x", "y", "z"] = "z"


class DimensionsMm(BaseModel):
    h_mm: Optional[float] = None
    b_mm: Optional[float] = None
    tw_mm: Optional[float] = None
    tf_mm: Optional[float] = None
    thickness_mm: Optional[float] = None


class ProfileRef(BaseModel):
    code: str
    category: Literal["column", "beam", "plate"]
    dimensions_mm: DimensionsMm = Field(default_factory=DimensionsMm)


class GeometrySpec(BaseModel):
    length_mm: float
    width_mm: Optional[float] = None
    thickness_mm: Optional[float] = None
    holes: list[Hole] = Field(default_factory=list)


class XDataSpec(BaseModel):
    reg_app: str = "KMD_VOICE_MVP"
    mark: str = "К-1"
    material: str = "С255"
    source_prompt: str = ""


class KmdCommand(BaseModel):
    version: str = "1.0"
    element_type: Literal["column", "beam", "plate"]
    layer: str
    origin: Vec3 = Field(default_factory=Vec3)
    rotation_deg: Vec3 = Field(default_factory=Vec3)
    profile: ProfileRef
    geometry: GeometrySpec
    xdata: XDataSpec


def load_sortament() -> dict:
    return json.loads(SORTAMENT_PATH.read_text(encoding="utf-8"))


def parse_command_to_json(transcript: str, sortament: dict) -> KmdCommand:
    gemini_key = os.getenv("GEMINI_API_KEY")
    if not gemini_key:
        raise RuntimeError("Не задан GEMINI_API_KEY в окружении.")

    client = genai.Client(api_key=gemini_key)
    system_prompt = (
        "Ты парсер команд для конструктора КМД в AutoCAD. "
        "Преобразуй команду в строгий JSON по схеме. "
        "Выбирай профили ТОЛЬКО из переданного сортамента. "
        "Все линейные размеры и координаты приводи к миллиметрам (если в речи метры — умножай на 1000). "
        "Записывай исходную фразу в xdata.source_prompt."
    )
    user_payload = (
        f"Сортамент:\n{json.dumps(sortament, ensure_ascii=False)}\n\n"
        f"Команда пользователя:\n{transcript}"
    )

    resp = client.models.generate_content(
        model="gemini-3.5-flash-lite",
        contents=user_payload,
        config=types.GenerateContentConfig(
            system_instruction=system_prompt,
            response_mime_type="application/json",
            response_schema=KmdCommand,
            temperature=0.1,
        ),
    )
    return KmdCommand.model_validate_json(resp.text)


def main() -> None:
    sortament = load_sortament()
    transcript = (
        "поставь пластину 12 мм размером 300 на 400 в точке 1000, 2000, 0 "
        "с 4 отверстиями диаметром 22 в слое KMD_PLATES, марка ФЛ-1"
    )

    cmd = parse_command_to_json(transcript, sortament)
    cmd.xdata.source_prompt = transcript

    by_code = {p["code"]: p for p in sortament.get("profiles", [])}
    if cmd.profile.code in by_code:
        prof = by_code[cmd.profile.code]
        cmd.layer = prof.get("default_layer", cmd.layer)
        cmd.profile.dimensions_mm = DimensionsMm(
            h_mm=prof.get("h_mm"),
            b_mm=prof.get("b_mm"),
            tw_mm=prof.get("tw_mm"),
            tf_mm=prof.get("tf_mm"),
            thickness_mm=prof.get("thickness_mm"),
        )

    cmd.xdata.reg_app = "KMD_VOICE_MVP"
    holes = cmd.geometry.holes
    if len(holes) == 4 and all(h.x_mm == 0.0 and h.y_mm == 0.0 for h in holes):
        dx = (cmd.geometry.length_mm or 300.0) / 2.0 - 40.0
        dy = (cmd.geometry.width_mm or 400.0) / 2.0 - 40.0
        coords = [(-dx, -dy), (dx, -dy), (dx, dy), (-dx, dy)]
        for h, (hx, hy) in zip(holes, coords):
            h.x_mm = round(hx, 2)
            h.y_mm = round(hy, 2)

    Path("out_command.json").write_text(cmd.model_dump_json(indent=2), encoding="utf-8")
    print(cmd.model_dump_json(indent=2))


if __name__ == "__main__":
    main()
