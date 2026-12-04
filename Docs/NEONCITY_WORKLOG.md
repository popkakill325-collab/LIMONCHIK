# NeonCity — журнал производственной работы

Этот файл является переносимым контекстом проекта между рабочими сессиями. После каждого содержательного этапа обновлять: что изменено, какие проверки выполнены, что осталось и на каком commit SHA продолжать.

## Текущее направление

См. NEONCITY_ART_DIRECTION.md. Новый визуальный базис — оригинальная стилизованная японская городская среда. Старый американский low-poly набор не использовать как художественный шаблон; его геометрические функции допустимо сохранять как техническое ядро.

## Базовая точка

- Репозиторий: popkakill325-collab/LIMONCHIK
- Исходный main на момент начала работ: ecfcba4c41490a1b290a0fe5b9c557b1656da2ea
- Рабочая ветка: feature/neoncity-jp-modular-foundation
- Файл исходного генератора: neon_city_kit.py (1071 строка на исходном SHA).
- Unity проект: NeonCity_6000.6.11f1_URP_Project/
- Старый migration/unity-meter-standard намеренно не изменялся: он отстаёт от main и требует отдельного безопасного переноса.

## Аудит генератора до изменений

1. Существующий набор был ориентирован на NYC brownstone, американские midrise, suburb houses и базовые props, а не на японскую городскую улицу.
2. main() удалял все объекты из открытой Blender-сцены через bpy.data.objects.remove. Это небезопасно для пользовательских .blend.
3. Collider экспортировался как обычный mesh-объект. display_type = WIRE меняет только отображение в Blender и не гарантирует исключение из GLB.
4. Машины создавали сегменты Wheel_FL/FR/RL/RR, но Unity TrafficSystem искал имя, содержащее wheel mesh; вращение колёс не подключалось.
5. Метрика TrafficSystem всё ещё смешана: в одном месте используются генераторные единицы, в другом м/с; отдельные умножения/деления на worldScale скрывают этот контракт. Метрическую миграцию нельзя считать выполненной до полного аудита.
6. Генератор не имел отдельного машинно-читаемого sidecar manifest с type, lot footprint, pivot и collider bounds.

## Этапы работ

### Этап 0 — направление и контракт
- [x] Зафиксировать художественную планку, запреты и критерии приёмки.
- [x] Создать отдельную ветку от актуального main.
- [x] Зафиксировать безопасную сборку Blender: не трогать пользовательские объекты вне собственной collection.
- [x] Добавить sidecar metadata и убрать debug collider из видимого GLB.
- [x] Добавить первые оригинальные японские типологии и props.
- [x] Добавить тесты чистой Python-геометрии без обязательной установки Blender.
- [x] Проверить Blender GLB export в CI на Blender 4.0.2.
- [ ] Подготовить Unity importer/валидатор metadata и метрические преобразования.
- [ ] Собрать эталонный квартал и принять его по скриншотам из Unity.

### Обязательные правила коммитов
- Коммитить небольшими завершёнными порциями прямо в эту ветку; не держать большой объём изменений только в памяти диалога.
- После каждого коммита фиксировать SHA, затронутые файлы и реально выполненные проверки.
- Не писать «проверено», если тест не запускался.
- Не вливать в main до отдельной проверки diff и CI.

## Этап 1 — генератор, контракт GLB и первая японская библиотека

### Изменения, зафиксированные в GitHub

- Генератор больше не очищает все объекты пользовательской Blender-сцены. Он заменяет только собственную collection NeonCityKit_Generated.
- GLB экспортирует только геометрию, предназначенную для визуального отображения. Debug Collider mesh удалён из экспортируемой иерархии.
- Для каждой модели создаётся sidecar *.neoncity.json со schemaVersion, типом ассета, метрами, Unity units-per-meter, pivot, bounds, лотом, точными GLB node names и collider contract.
- Имена узлов GLB namespace'ятся именем ассета, чтобы одинаковые части разных моделей не получали нестабильные Blender suffix .001/.002.
- Коллайдеры поддерживают два явных контракта: box (центр/габариты) и mesh (ссылки на renderable parts). Для road segment применяется mesh collider контракт: нельзя создавать один сплошной box, перекрывающий проезжую часть.
- Названия колёс изменены на Wheel Mesh FL/FR/RL/RR — Unity TrafficSystem находит их тем же правилом Contains("wheel mesh").
- Каталог по умолчанию переключён на японский. Старый NYC/suburb каталог сохранён как theme=legacy.
- Созданы 11 японских ассетов/модулей: два shop-house варианта, machiya, pencil office, convenience store с геометрией интерьера, два автомата, utility pole, bus stop, bench, street segment.
- Добавлены общие функции этажей, балконов, решёток, кондиционеров и водостоков; добавлена исходная японская палитра материалов.

### Проверки CI

- Успешный прогон: https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47362227494
- Успешный commit SHA: d1def0a53b1222e2279377b5201d33c995cd8c5e
- Blender 4.0.2 реально экспортировал 11 GLB и sidecar manifest.
- Python geometry tests: 7 тестов; проверка геометрии, UV, материалов, не-дегенеративных граней, bounds, метрического manifest, типов collider и безопасной очистки сцены.
- GLB binary validator: проверяет header/length, mesh nodes, соответствие части-узлы manifest, отсутствие Collider в видимой иерархии и правильные метрические sidecar данные.
- До зелёного прогона были исправлены две обнаруженные CI/экспортом проблемы: отсутствие numpy в Ubuntu Blender package и коллизии имён частей разных ассетов. Не считать предшествующие неудачные runs успешными.

## Этап 2 — фасадная итерация и Unity-sidecar pipeline

### Визуальная итерация

- У shop-house появились два контролируемых варианта оформления (green/red), многосекционные noren, выступающая вертикальная вывеска, геометрический герб, пара фонарей и витринная глубина с полками/стойкой.
- Добавлены велосипед, стойка/велосипедная обвязка, уличные светильники, светофор и провисающие линии связи.
- Исправлен Y-axis mapping в Part.frustum; регрессионный тест проверяет фактические XYZ bounds.
- Проверка актуального кадра показала прогресс, но качество пока не принимается: значительная часть застройки остаётся регулярной, повторяющиеся окна и крупные плоские стены ещё не соответствуют референсу. Продолжить фасадную художественную работу, не расширять библиотеку ради количества.

### Доставка библиотек

- Последний полный экспортный прогон с артефактами: https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47368618895
- Артефакт `neoncity-jp-asset-library` содержит 16 GLB и 16 sidecar JSON; суммарно ~2.3 MB распакованных файлов.
- Артефакт `neoncity-jp-reference-street` содержит текущий PNG для художественной проверки.
- После скачивания GLB и JSON должны оставаться соседней парой с одинаковым базовым именем.

### Unity-sidecar pipeline (код добавлен; CI ещё не подтверждён)

- Runtime `NeonCityAssetManifest` разбирает JSON и строго проверяет schema v1, meter unit contract, bounds, pivots, уникальность render nodes и collider references.
- `NeonCityAssetDescriptor` сохраняет identity, source axis, lot size и Unity bounds на generated prefab.
- Editor menu `Tools/NeonCity/Build Prefabs From Selected GLBs` читает выбранные GLB, находит соседний sidecar, проверяет node names, создаёт BoxCollider/MeshCollider по contract и сохраняет prefab в `Assets/NeonCity/Generated/Prefabs`.
- Конверсия Blender Z-up → Unity Y-up вынесена в общий метод `NeonCityAssetCoordinates`: позиция (x,y,z) → (x,z,-y), габариты → (sx,sz,sy). Поворот root не используется как компенсация.
- Добавлены EditMode-тесты manifest parser и преобразования координат.
- Unity fast feedback run #47369161487 завершился успешным EditMode fallback на SHA `c1ab52ec61f849632d3bc4df889db07a03b6656f`: C# компиляция и тесты прошли. Совместимого bake-cache не было, поэтому ChunkStreamer PlayMode был явно пропущен — это не тест стриминга.
- Быстрый Unity workflow расширен на ветку `feature/neoncity-jp-modular-foundation`.
- Документация: `Docs/NEONCITY_ASSET_IMPORT.md`.

### Реальная GLB → Unity prefab интеграция добавлена в CI
- `ProjectSettings/ProjectSettings.asset` включает `GLTFAST_KEEP_MESH_DATA` для Standalone/iOS/Android, чтобы collider importer мог работать с CPU mesh data; memory overhead обязательно профилировать на финальном каталоге.
- Генератор workflow расширен job `unity-prefab-import`: Unity получает только artifact из того же run, импортирует каждый GLB через glTFast и проверяет mesh node list, точные meter bounds, collider center/size, prefab descriptor и root scale.


- Importer изолирован в Editor-only assembly `NeonCity.AssetImport.Editor`; Runtime assembly не получает зависимость от UnityEditor.
- Добавлена публичная deterministic entry point `NeonCityAssetImporter.BuildPrefabForValidation`, которая использует тот же production-код, что и меню импорта.
- Добавлен `NeonCityGeneratedAssetImportTests`: для каждого GLB он проверяет соседний sidecar, синхронный glTFast import, наличие каждого namespaced node, создание prefab, `NeonCityAssetDescriptor`, root scale = 1 и реальные BoxCollider/MeshCollider (включая sharedMesh и non-convex mesh).
- Generator workflow теперь имеет последовательный job `unity-prefab-import`: после успешного Blender job он скачивает библиотеку из artifact **этого же workflow run** и запускает Unity EditMode на всех моделях. Это устраняет риск загрузить из другого прогона устаревшие GLB.
- Обычные Unity EditMode-прогоны без injected GLB library будут помечать только end-to-end import тест как Ignore; dedicated generator→Unity job обязан скачать не менее 16 GLB и 16 sidecar.

### Что ещё не доказано

- Нет визуальной художественной приёмки рендера в Blender/Unity. Текущие тесты доказывают структурную корректность и экспорт, но не художественное качество.
- Unity importer и prefab generation menu добавлены в feature branch, но реальный импорт GLB и созданные prefab ещё не подтверждены Unity CI и не проверены в сцене.
- Нет проверки осей Blender → glTF → Unity через Unity PlayMode; frontAxis в текущем sidecar описывает исходную Blender ось.
- Нет окончательной сборки эталонной улицы из отдельных prefab ассетов, нет атласирования и runtime/performance профиля.
- Метрическая миграция старого WorldMath/TrafficSystem ещё не выполнена и не должна считаться закрытой из-за метрического генератора новых ассетов.

### Следующий производственный этап

1. Собрать сцену-образец из двух уличных модулей, нескольких зданий и props с правильными поворотами фасадов; сделать камеру и рендер в CI artifact для художественной проверки.
2. Осмотреть пропорции, UV, материалы, повторы деталей и читаемость с игровой камеры. Исправить то, что выглядит примитивно/дешево, прежде чем увеличивать каталог.
3. Реализовать Unity Editor importer/validator sidecar metadata и создание Prefab/BoxCollider/MeshCollider по явному контракту.
4. Проверить ориентацию GLB в Unity и метры через EditMode/PlayMode.
5. Только после этого расширять типологии, растительность, дорожные варианты и production atlas.

## Последнее подтверждённое состояние

Рабочая ветка содержит утверждённое арт-направление, первую японскую библиотеку, sidecar контракт, Python/Blender CI и зелёный экспортный прогон. Не считать Unity интеграцию или визуальную приёмку завершёнными до отдельных importer/scene/render тестов.
