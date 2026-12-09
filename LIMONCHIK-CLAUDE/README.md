# LIMONCHIK — Neon City

Unity-проект **Neon City**, версия «из коробок»: город генерируется кодом при запуске сцены, без Bake и Addressables.

## Открытие проекта

Открой в Unity Hub папку `NeonCity_6000.6.11f1_URP_Project/` (Unity **6000.6.11f1**, URP **17.6.0**).

Подробности — в [README Unity-проекта](NeonCity_6000.6.11f1_URP_Project/README.md).

## Структура

- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Runtime/` — генератор города, трафик, игровой режим.
- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Tests/PlayMode/` — тесты.
- `.github/workflows/unity-compile.yml` — компиляция и PlayMode-тесты.

Как устроена генерация и трафик: [Docs/WORLD_GENERATION_GUIDE.md](Docs/WORLD_GENERATION_GUIDE.md).
