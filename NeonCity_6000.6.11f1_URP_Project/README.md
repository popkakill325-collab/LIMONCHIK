# Neon City — Unity 6.6 URP project

Готовая структура Unity-проекта на базе девяти C#-скриптов исходного генератора.

## Целевая среда

- **Unity Editor:** 6000.6.11f1 (changeset 34837772f4f8).
- **Render Pipeline:** Universal Render Pipeline (URP) 17.6.0.
- **Input:** Input System 1.20.1.

URP и Input System — core package-версии для Unity 6000.6. Проект не использует Built-in Render Pipeline.

## Запуск

1. Скачай проект через **Code → Download ZIP** на ветке **unity-ready**.
2. Распакуй архив в отдельную папку.
3. В Unity Hub выбери **Add project from disk** и укажи папку с Assets, Packages и ProjectSettings.
4. Открой проект в **Unity 6000.6.11f1** и дождись импорта URP и Input System.
5. Открой **Assets/Scenes/NeonCity.unity** и нажми **Play**.

При первом импорте автоматически создаются:
- `Assets/NeonCity/Config/DefaultWorldConfig.asset`
- `Assets/NeonCity/Rendering/NeonCity_URP.asset`
- `Assets/NeonCity/Rendering/NeonCity_UniversalRenderer.asset`
- `Assets/Scenes/NeonCity.unity`

Если сцена не появилась автоматически из-за открытой несохранённой Untitled-сцены, выбери **Neon City → Open Starter Scene**. Установщик вызовет стандартное окно сохранения: если сохранить текущую сцену, она останется на месте, а стартовая сцена будет создана отдельно. При отмене сохранения ничего не закрывается и не удаляется.

## Автомобиль Ezereal

Стартовая сцена автоматически получает prefab `Electric Truck - Ready To Drive` при открытии в Editor. Установщик отключает свободную Explorer Camera, назначает грузовик целью ChunkStreamer и использует камеру из prefab. Автомобиль удерживается до загрузки первого чанка, затем ставится на дорогу и получает физику.

Повторно запустить установку можно через `Neon City → Install Ezereal Vehicle`. Установщик идемпотентен: повторный запуск не создаёт второй автомобиль.

Масштаб автомобиля — 5×: генератор использует приблизительно 0,2 м на Unity unit. WheelCollider radius и suspension distance масштабируются вместе с prefab.

Unity 6.6 поставляет Cinemachine как Core Package. uGUI 2.6.0 включает TextMesh Pro; сам пакет отдельно добавлять в manifest не требуется. Для TMP в проекте нужны Essential Resources.

## Управление камерой

| Клавиши | Действие |
|---|---|
| W A S D | Перемещение |
| Правая кнопка мыши | Обзор камерой |
| Q / E | Вниз / вверх |
| Shift | Ускорение |
| Колесо мыши | Изменить скорость |
| F3 | Скрыть / показать панель |

Камера использует Unity Input System 1.20.1. Старый `UnityEngine.Input` не используется.

## Рендеринг

Проект использует URP 17.6.0. При первом запуске Editor setup создаёт URP Pipeline Asset и Universal Renderer, затем назначает URP в Graphics Settings. Для новых проектов на Unity 6.5+ Unity рекомендует URP, а Built-in Render Pipeline помечен deprecated. Built-in при этом остаётся поддерживаемым в жизненном цикле Unity 6.7 LTS. Смена рендер-пайплайна не нужна: проект уже настроен на URP.

Пустые слоты материалов и моделей не мешают запуску: генератор создаёт процедурный low-poly fallback. Назначенные материалы должны использовать URP-совместимые шейдеры, например Universal Render Pipeline/Lit.

## Исправления генератора

- Стартовая область загружается постепенно через корутины.
- Исправлено удаление элементов Dictionary во время его перечисления.
- Ошибка генерации или построения не оставляет стример в состоянии busy.
- Незавершённая сборка очищается при отключении компонента.
- Генерация прекращается, если чанк уже не нужен из-за перемещения камеры.
- Радиусы загрузки и выгрузки нормализуются.
- Генерация лесов разбита на шаги.
- Магазины получают витрину, направленную к улице.
- Процедурные здания имеют оконные фасады и кровельные элементы.
- Стартовая сцена создаётся без Additive поверх несохранённой Untitled-сцены.
- Пользовательские сцены не закрываются установщиком без сохранения.

## Настройка города

Открой **Assets/NeonCity/Config/DefaultWorldConfig.asset** в Inspector:

- **Seed** — фиксированный seed. Значение 0 выбирает случайный seed при запуске.
- **Chunk Budget Ms** — бюджет работы стримера на кадр.
- **Load Radius** — радиус подгрузки.
- **Unload Radius** — радиус удаления дальних чанков.
- **Surfaces** — материалы поверхностей в порядке SurfaceKind.
- Остальные массивы — необязательные префабы зданий, витрин, деревьев и городских объектов.

Для GLB/FBX назначь готовые prefab assets. GLB-импортёр в проект не включён; для GLB установи совместимый glTFast и преобразуй модель в prefab.

## Структура

- **Assets/NeonCity/Runtime** — генератор, математика, построитель мешей и стример.
- **Assets/NeonCity/Editor** — настройка проекта и создание сцены.
- **Assets/NeonCity/Rendering** — URP Pipeline Asset и Universal Renderer.
- **Assets/Scenes** — стартовая сцена.
- **Packages/manifest.json** — зависимости.
- **ProjectSettings/ProjectVersion.txt** — целевая версия Unity.

## Границы текущей версии

Это запускаемый процедурный генератор мира с исследовательской камерой. Машины с управлением, дорожный AI-трафик, разрушение, экономика, звук и игровой HUD не реализованы. Их можно подключать к ChunkLoaded, ChunkUnloaded, ChunkData и ChunkStreamer.GroundHeight.

Одинаковые seed и настройки дают воспроизводимый мир в Unity. Численная идентичность JS- и Unity-версий не гарантируется: JavaScript использует Number, Unity — float/Mathf.
