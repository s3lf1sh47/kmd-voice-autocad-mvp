# KMD Voice MVP (Portfolio Prototype)

Прототип связки **команда → AI-парсинг по сортаменту → JSON → 3D-превью / AutoCAD .NET API**.
<img width="1912" height="831" alt="{18631782-5853-4A85-A3D4-3D01A3D4EF98}" src="https://github.com/user-attachments/assets/df2138d9-f5d5-4058-9436-f2dfcf5b4574" />

## Архитектура
1. **Контракт и сортамент:** `command.schema.json`, `sortament.json` (профили `20К1`, `24Б1`, `30Ш1`, `PL-12`).
2. **Парсер (`voice_to_kmd_json.py`):** Gemini API (`gemini-3.5-flash-lite`) с `response_schema` переводит текстовую команду в строгий `out_command.json` и синхронизирует размеры из локального сортамента.
3. **Локальный HTTP-эндпоинт (`serve_command.py`):** отдаёт `out_command.json` по `http://127.0.0.1:18080/command`.
4. **3D-превью (`viewer.html`, `preview_plate.obj`):** браузерный рендер (`plate`, `column`, `beam`) для проверки геометрии и отверстий без запуска CAD.
5. **Черновой плагин AutoCAD (`AutoCadVoicePlugin.cs`):** `.NET` команда `KMD_VOICE_MVP` (запрос JSON, создание `Solid3d` и запись свойств в `XData`).

## Ограничения MVP (текущий стенд)
- **Нет установленного AutoCAD и .NET SDK:** `AutoCadVoicePlugin.cs` подготовлен как архитектурный черновик (без вырезов отверстий и построения двутавров).
- **Без живого микрофона:** запись `command.wav` не активирована на текущем аудиодрайвере (PortAudio/Realtek).

## Запуск
1. `.\.venv\Scripts\Activate.ps1`
2. `$env:GEMINI_API_KEY="..."`
3. `python .\voice_to_kmd_json.py`
4. `python .\serve_command.py`
5. Открыть `viewer.html`
