# LIMONCHIK — Neon City

Основной проект репозитория — Unity-проект **Neon City**.

## Открытие проекта

Открой в Unity Hub папку:

`NeonCity_6000.6.11f1_URP_Project/`

Требуемая версия Editor: **Unity 6000.6.11f1**. Используется **URP 17.6.0**.

Подробная инструкция по запуску и сборке находится в [README Unity-проекта](NeonCity_6000.6.11f1_URP_Project/README.md).

## Структура

- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Runtime/` — игровые runtime-системы.
- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Tests/` — Unity-тесты.
- `.github/workflows/unity-compile.yml` — проверка Unity-проекта.

## Подготовка города

Геометрия города и чанки создаются через **Neon City → Bake City** в Unity Editor.

Целевая архитектура генерации и стриминга описана в [World Generation Guide](Docs/WORLD_GENERATION_GUIDE.md).

## Правила проекта

Перед изменениями кода, ассетов, CI или настроек прочитай [AGENTS.md](AGENTS.md).
