# LIMONCHIK — Neon City

Основной проект репозитория — Unity-проект **Neon City**.

## Открытие проекта

Открой в Unity Hub папку:

`NeonCity_6000.6.11f1_URP_Project/`

Требуемая версия Editor: **Unity 6000.6.11f1**. Используется **URP 17.6.0**.

Подробная инструкция по запуску, генерации города, Editor Bake, Addressables и сборке находится в [README Unity-проекта](NeonCity_6000.6.11f1_URP_Project/README.md).

## Структура

- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Editor/` — генерация, подготовка и bake контента в редакторе.
- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Runtime/` — runtime-манифест и загрузка подготовленных Addressables-чанков.
- `NeonCity_6000.6.11f1_URP_Project/Assets/NeonCity/Tests/` — автоматические тесты.
- `.github/workflows/unity-compile.yml` — быстрая проверка на push в `main` и `work/neoncity-jp-unified`, а также полная проверка по ручному запуску или коммиту с маркером `[full-validation]`.

## Японский город — производственный план

Основной арт-референс и план модульной библиотеки: [GO TO CITY](Docs/GO_TO_CITY.md). Перед изменениями генератора, Blender-ассетов или Unity importer сначала изучить этот документ и [аудит текущего состояния](Docs/GO_TO_CITY_AUDIT.md). Главный ориентир — Japan Street Modular Pack от AlleyBits; воспроизводим его принципы модульности и композиции, не копируя коммерческие ассеты.

## Подготовка города

Геометрия города и чанки создаются через **Neon City → Bake City** в Unity Editor. Сгенерированные данные не являются исходным кодом и не должны заменять исходные ассеты или настройки проекта.

## Правила проекта

Перед изменениями кода, ассетов, CI или настроек прочитай [AGENTS.md](AGENTS.md). Он фиксирует архитектурные ограничения, требования к воспроизводимости и правила проверки производительности.
