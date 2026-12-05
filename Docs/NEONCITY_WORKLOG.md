# NeonCity — журнал производственной работы

## Актуальное состояние — 2026-12-05

- Каноническая ветка проекта: main. В неё сведены основной комплект, резервная история и метрическая миграция из fix/world-units-96m; исходные branch refs сохраняются как точки восстановления.
- Единицы мира: WorldMath.CH = 96f, WorldMath.S = 48f; 1 Unity Unit = 1 метр. Поле worldScale удалено. Корневой объект ChunkStreamer должен иметь масштаб (1, 1, 1).
- Метрическая миграция согласованно применена в ChunkGenerator, ChunkBuilder, MeshBuilder, ChunkStreamer, TrafficSystem, NeonCityGameplay, Bake UI и CI validator. Runtime player spawn и traffic используют мировые координаты без коэффициента 0.2; скорости трафика — м/с.
- DefaultWorldConfig.asset использует uvScale = 0.5 и не содержит worldScale. PlayMode tests проверяют чанк 96 × 96 м, root scale 1 и шаг сетки 48 м.
- ASSET_LIBRARY содержит 12 исходных пакетов и 398 файлов (включая FBX, GLB, лицензии и manifest/preview). Полный пакет Ezereal Car Controller сохранён в Unity Assets вместе с prefab, FBX, скриптами, Input Actions, материалами и Demo Scene.
- Исторические уникальные файлы из 650b3a32 сохранены в ARCHIVE/650b3a32/: исходный ZIP, пустой DefaultVolumeProfile и старая сцена main.unity с их исходными meta. Они не находятся внутри активной папки Unity Assets и не подменяют текущую сцену.
- Unity CI настроен на push в main; после объединения нужно дождаться фактического результата workflow. До успешного прогона нельзя считать компиляцию/PlayMode проверенными.
- Записи ниже — исторический worklog на дату соответствующего этапа. Старые пункты о незавершённой метрической миграции и удалении demo content описывают состояние на тот момент, а не текущую сборку.

## Текущее направление

См. NEONCITY_ART_DIRECTION.md. Новый визуальный базис — оригинальная стилизованная японская городская среда. Старый американский low-poly набор не использовать как художественный шаблон; его геометрические функции допустимо сохранять как техническое ядро.

## Базовая точка

- Репозиторий: popkakill325-collab/LIMONCHIK
- Исходный main на момент начала работ: ecfcba4c41490a1b290a0fe5b9c557b1656da2ea
- Исходная ветка до объединения: feature/neoncity-jp-modular-foundation (архивная). Активная ветка: work/neoncity-jp-unified.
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
- [x] Подготовить Unity importer/валидатор metadata и метрические преобразования; модульный sidecar contract сохраняется в prefab. CI import acceptance ещё ожидается.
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


## Этап 3 — GO TO CITY: аудит модульности по AlleyBits

### Базовая точка
- HEAD: `700a00fea06c64607969ac14109594dd1b668769`.
- Рабочая ветка: `feature/neoncity-jp-modular-foundation`; `main` не изменён.
- Главный документ: `Docs/GO_TO_CITY.md`.
- Детальный аудит: `Docs/GO_TO_CITY_AUDIT.md`.

### Что фактически обнаружено
- Японские модели создаются функциями `jp_shop_house`, `jp_machiya`, `jp_pencil_office`, `jp_convenience_store` и т. д. Каждая функция возвращает один агрегированный `Asset`.
- `jp_floor_ring` и функции фасадных деталей добавляют геометрию в переданный Asset. Это повторно используемые функции построения, но не библиотека самостоятельно собираемых и экспортируемых модулей.
- `jp_shop_house` за один проход создаёт фундамент, весь первый этаж, торговую группу, верхние этажи, балкон, парапет, крышное оборудование и водостоки. Между этими частями нет формального контракта совместимости/стыковки.
- Два текущих shop-house отличаются прежде всего количеством верхних этажей и палитрой оформления; это ещё не полноценные архитектурные вариации.
- Sidecar schema v1 описывает ассет, части, габариты, pivot и коллайдер. В нём пока нет module role/family, grid footprint, connector/snap points и правил совместимости.
- Unity importer умеет превращать GLB в prefab и создавать коллайдеры, но не собирает здания из модулей и не валидирует стыки соседних модулей.
- Тесты подтверждают геометрию и формат данных, но не доказывают художественное качество, модульность или корректность сборки фасадов.

### Решение
Существующий генератор считать техническим экспортным фундаментом, а не архитектурной системой города. GO-1 должен добавить независимые building modules и собрать из них эталонный shop-house. Не добавлять новые типологии, пока этот путь не принят.

## Этап 4 — GO-1A: первая автономная модульная семья shop-house

### Изменения в генераторе
- Asset получил необязательный module_spec; обычные ассеты сохраняют прежнюю sidecar schema v1 без изменений.
- Sidecar модулей дополнительно содержит module.family, role, variant, footprintMeters, gridMeters, moduleHeightMeters, frontAxis, pivotType, snapPoints, compatibleWith и materialSet.
- Из исходной shop-house геометрии извлекаются независимо экспортируемые модули: два ground-floor storefront варианта, upper floor с балконом, upper floor без балкона и плоская крыша с оборудованием.
- Добавлена отдельная геометрия скатной городской крыши.
- JP_ShopHouse_01 и JP_ShopHouse_02 теперь собираются из этих модулей через общую композиционную функцию; это не две копии монолитного генератора.
- Вертикальные водостоки остаются building-level элементами и добавляются после стыковки этажей.
- Модульные GLB экспортируются отдельно, но в street-preview размещаются за пределами кадра, чтобы не перекрывать эталонную улицу.

### Проверки
- Добавлены unit-тесты для состава библиотеки, метрического footprint, высоты модулей, snap points, направлений соединения, совместимости ролей и состава двух сборок.
- GitHub Actions run 47376856607:
  - Python compile — успешно.
  - Python geometry/metadata tests — успешно.
  - Blender export и GLB validation — на момент записи ещё выполняются.
- Не считать Blender export, Unity import или художественную приёмку подтверждёнными до завершения соответствующих jobs и просмотра рендеров.

### Что ещё не закрыто
- Отдельные storefront/balcony/sidewall kits пока не выделены в независимые GLB; storefront и балкон входят в соответствующие этажные модули.
- Connector contract пока используется в Blender-sidecar и Python-тестах; Unity importer ещё не строит prefab-композиции по этим данным.
- Скатная крыша требует визуальной проверки: силуэт и масштаб черепицы должны быть оценены на рендере, а не только по геометрическим тестам.
- GO-1 не принят: нет подтверждённой Unity-сборки, полного набора ракурсов и пользовательской художественной приёмки.

### Следующий шаг
Дождаться Blender export, проверить sidecar/GLB пары и рассмотреть street render + крупные планы. Исправлять только конкретные визуальные/геометрические дефекты, затем подключить module contract к Unity prefab assembly.


## Этап 5 — исправление handedness в осевом примитиве

- В `Part.frustum` преобразование для оси `Y` меняет handedness относительно `X` и `Z`; прежняя реализация не компенсировала это при задании winding.
- Исправлено направление боковых граней и торцевых крышек для `Y`; осевые границы нормализуются, чтобы обратный порядок не переворачивал геометрию.
- Добавлены две целевые проверки: направление геометрической нормали на оси `Y` при обоих порядках границ и отказ на некорректных параметрах.
- Unity/Blender dependency audit: ни одна прямая зависимость пока не признана безопасной к удалению. Built-in physics/vehicles/audio/imgui и Addressables/Input System/URP/uGUI/glTFast требуют проверки фактических ссылок и проектных сценариев; удаление «на глаз» недопустимо.
- Обновлена документация по Unity 6.0 MeshCollider cooking/readability и политике использования простых коллайдеров для статического города.
- CI для изменений frustum: run [47419222445](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47419222445) создан; результат на момент записи ещё не получен. Не считать исправление подтверждённым до завершения Python/Blender/Unity jobs.


## Этап 6 — конусы, GLB winding и проверка CI (2026-12-04)

- Повторная проверка `Part.frustum` выявила граничный дефект: при обратном порядке осевых границ переставлялись радиусы, но нулевой радиус мог перейти в основание. Это создавало вырожденную крышку/невалидную геометрию для конуса.
- Исправлено построение конуса с вершиной на любом конце и при любом порядке аргументов. Нулевая сторона теперь формирует треугольные боковые грани без вырожденной крышки; обе осевые ориентации поддержаны.
- Валидация также проверяет целочисленность сегментов и конечность центра примитива.
- Добавлены тесты для трёх осей, обеих вершин конуса, прямого/обратного порядка границ и outward winding боковых треугольников.
- Документация закрепляет правило: winding проверяется в экспортированном пространстве с учётом determinant полного node transform. Blender triangulates quads/ngons; сравнение плоской нормали треугольника со сглаженной vertex normal само по себе не доказывает ошибку.
- Источники: Khronos glTF 2.0 specification; Blender 4.0 glTF exporter manual и Blender 4.0.2 exporter implementation; Unity 6.0 MeshCollider readability/cooking manual.
- CI run [47419222445](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47419222445): Python geometry/asset contract завершился успешно. Blender export job ещё выполняется; Unity job зависит от него. Итоговый GLB/Unity статус пока не подтверждён.

- Исправлена concurrency-политика тяжёлого Blender/Unity workflow: `cancel-in-progress: false` не позволяет новому push прерывать уже выполняющийся run. Ограничение GitHub concurrency остаётся: одновременно допускается один running и один pending run; новый push может заменить предыдущий pending run. Поэтому не обещать очередь всех промежуточных commits — проверять актуальный HEAD.


## Этап 7 — независимая спецификационная проверка GLB и диагностика Unity CI (2026-12-04)

- Добавлен отдельный CI wrapper для официального Khronos glTF Validator (`gltf-validator` npm `2.0.0-dev.3.10`, версия закреплена точно). Он проверяет GLB по glTF 2.0; ошибки спецификации завершают job с ошибкой, предупреждения и прочие сообщения остаются видимыми. Это независимый слой поверх нашего project-specific валидатора, а не замена sidecar/Unity проверок.
- Источники: официальный Node API и validation report schema проекта KhronosGroup/glTF-Validator.
- Run [47420231175](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47420231175): Python tests и Blender export/GLB custom validation завершились успешно, оба артефакта загрузились. Unity job завершился failure в процессе `unity-test-runner`; шаг остался `in_progress`, лог-blob недоступен. Его нельзя уверенно приписывать concurrency: входящий run `47420324843` был pending, а затем сам заменён более новым pending run `47420958776`. Следовательно, причина Unity failure остаётся неизвестной.
- Run [47420958776](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47420958776) прошёл Python, Blender export, custom GLB validation и официальный Khronos Validator (22 GLB, 0 ошибок, 0 предупреждений), но Unity job снова завершился failure во время того же шага, без доступного log-blob/test-result artifact. Это подтверждает отдельную проблему Unity runner/editor, а не только прежнюю concurrency-отмену. OOM пока не доказан.
- GameCI v4 включает code coverage по умолчанию и прямо предупреждает о crash на некоторых Unity версиях/конфигурациях. Для importer integration coverage не нужен, поэтому он отключён (`coverageEnabled: false`). Память и число worker оставлены прежними (`6g`, 2 workers), чтобы изолировать эффект этого изменения. Unity stdout направлен в job log через `-logFile -` для следующей диагностики. Основание: [GameCI unity-test-runner v4 action.yml](https://github.com/game-ci/unity-test-runner/blob/v4/action.yml) и [Unity Editor command-line arguments](https://docs.unity3d.com/6000.1/Documentation/Manual/EditorCommandLineArguments.html).

- Тот же риск найден в `.github/workflows/unity-compile.yml`: три вызова `unity-test-runner@v4.4.0` также использовали включённый по умолчанию coverage, хотя workflow не собирает coverage reports. Во всех трёх вызовах coverage отключён через `GAME_CI_COVERAGE_ENABLED: 'false'` (не через проблемный input), а `cancel-in-progress` установлен в `false`, чтобы новый push не обрывал активные compile/PlayMode проверки. Ограничение одного pending run остаётся стандартным поведением GitHub concurrency.

- В `tests/validate_glb_export.py` добавлен диагностический счётчик сильных расхождений между геометрической нормалью экспортированного треугольника и усреднённой vertex NORMAL (cosine alignment < -0.25). Он не валит CI: Blender triangulation и smooth normals могут давать неоднозначные случаи. На каждом asset выводятся количество и несколько точных mesh/primitive/triangle координат для ручной проверки. Это предназначено для расследования прежних ~426 подозрительных треугольников без слепого массового переворота winding.

- Коммиты [a3b63cb](https://github.com/popkakill325-collab/LIMONCHIK/commit/a3b63cb83a45e04a7905ffcdee11341bd0faeda4) и [090c83c](https://github.com/popkakill325-collab/LIMONCHIK/commit/090c83c17097aa2ba41d5c0b197247a6b685294e) заменили проблемный `coverageEnabled: false` input на `GAME_CI_COVERAGE_ENABLED: 'false'` в обоих workflows. Прогоны, уже стартовавшие с неверным input, не считать проверкой Unity importer; нужен следующий прогон с env workaround.

- Подтверждение из лога run [47422435476](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47422435476): CLI v0.1.73 завершился до запуска Unity с `Unknown argument: noCoverageEnabled`. Это был именно известный GameCI #347, а не ошибка проекта. Проверен исходник CLI v0.1.73: `src/cli.ts` использует `.env('GAME_CI')`, а `DockerTestOptions` определяет `coverageEnabled`, поэтому `GAME_CI_COVERAGE_ENABLED=false` поддерживается и не требует неизвестного флага.
- Новые прогоны с исправленным env workaround: generator [47423141307](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47423141307) и Unity fast feedback [47423190062](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47423190062). Они являются первыми корректными проверками этой конфигурации.

- Сверил CI фактически установленную версию Blender по логу run 47420958776: `Blender 4.0.2`. Ссылки в asset-import guide приведены к версии 4.0 manual и tag `blender-addons/v4.0.2`, включая точный `gltf2_blender_gather_primitives.py`; больше не ссылаемся на 4.5/main как будто это версия CI.

- Fast feedback run [47423190062](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47423190062) passed EditMode after switching to `GAME_CI_COVERAGE_ENABLED=false` (10 passed, 1 skipped). The skipped test was `GeneratedGlbLibraryImportsIntoMeterBasedPrefabs`, because the fast-feedback workflow has no generated GLB artifact. This confirms the env workaround is accepted by pinned CLI and the Unity Editor starts successfully, but it does not validate the importer path. Generator run [47423141307](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47423141307) still failed in the dedicated GLB import job with unavailable log-blob, so the remaining failure is specific to the heavier importer integration path, not the coverage CLI flag.
- Runner diagnostics from the successful fast-feedback job: 2 logical CPUs, 7.7 GiB RAM, 3 GiB swap. The importer job had 6 GiB Docker memory and two workers; the next diagnostic run is constrained to 5 GiB and one CPU/worker. The pinned CLI v0.1.73 defaults Docker shared memory to 1025 MiB for Unity 6.6; `unity-test-runner@v4.4.0` does not expose a `dockerShmSize` input, so no unsupported workflow input is added. This is a controlled resource-pressure hypothesis; do not call it the root cause until the next Unity job completes.

- Ручной разбор GLB artifact run 47423141307 через независимый GLB parser и trimesh подтвердил 426 сильных normal/winding candidates: 330 в `JP_CityBicycle_01__Wheels`/`Drivetrain`, по 24 в четырёх awning mesh assets. Khronos при этом сообщил 0 errors и 0 warnings. Это пока не объявлено дефектом экспортера: кандидаты могут возникать до экспорта при расчёте Blender loop normals. Добавлен отдельный Blender-side audit `mesh.loop_triangles` vs `MeshLoop.normal`, чтобы локализовать источник; добавлены математические regression tests для `Part.box` и `Part.torus_x` на обоих знаках координаты центра.

- Run [47425664653](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47425664653) exposed a regression introduced by the first Blender-side audit: calling `calc_normals_split()`/`calc_loop_triangles()` on the production mesh before UV assignment caused Blender 4.0.2's glTF exporter to mark the bicycle Wheels/Drivetrain meshes invalid and omit their primitives. The custom sidecar validator correctly caught the missing mesh nodes. Fixed by running the diagnostic on a disposable `Mesh.copy()` only, after material/UV assignment, and removing the copy in `finally`; the export mesh is no longer touched by the audit. This failure was caused by our diagnostic implementation, not by the original asset geometry.

- Второй вариант Blender-side audit на `Mesh.copy()` после UV assignment также приводил к тому, что glTF exporter помечал `Wheels` и `Drivetrain` как invalid и исключал их из GLB. Поэтому любые `calc_normals_split()`/`calc_loop_triangles()` diagnostic calls удалены из production export path. Это обязательное правило: генератор не должен менять/копировать Blender mesh data только ради диагностики перед экспортом. Источник правды для текущего pipeline — Python geometry tests + GLB post-export validator. Если понадобится Blender loop-normal audit, он должен выполняться отдельным Blender process после production export, не внутри `build_object`.

- Подробный лог run [47426438161](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47426438161) подтвердил: audit на `Mesh.copy()` печатал 0 кандидатов, но после него Blender 4.0.2 всё равно помечал эти mesh datablocks invalid и пропускал их при GLB export. Следовательно, результат этого audit невалиден для диагностики и сам факт вызова API меняет состояние, на которое опирается exporter. Полностью удалён из production generator; дальнейшая проверка normal alignment будет выполняться только по экспортированному GLB или в отдельном изолированном Blender process.

- Run [47426678886](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47426678886) — Python geometry/asset contract: 16 tests passed; Blender export + sidecar validation: 22 GLBs, 0 Khronos errors/warnings, 220 meshes, 358 primitives, 44,050 triangles. The 426 normal-alignment candidates reproduce with the production export path after removing the unsafe audit. They remain diagnostic-only pending source-loop isolation; do not flip geometry based on these numbers. Unity GLB import/prefab/collider job is still running with 5 GiB/1 worker.

- Full Unity importer run [47426678886](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47426678886) again lost the runner/log blob during the single 22-asset test, even with 5 GiB/one worker. The EditMode test was refactored into three deterministic asset batches; each GameCI invocation gets a fresh Editor process and filters to one batch. Per-asset progress is flushed to `Logs/NeonCityImportProgress.log`, Unity Editor logs are written to separate files, and the final artifact upload runs with `always()`. This is a diagnostic isolation strategy to identify whether memory accumulation or a specific GLB causes the abrupt termination, not a reduction in asset coverage.

- Изолированный Blender process [run 47428026016](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47428026016) проверил точные source Parts `Wheels`, `Drivetrain` и `Shop_Awning`: 0 opposing loop-normal candidates на 1,060 triangles. При этом production GLB post-export validator на том же каталоге находит 426 candidates. Значит исходная геометрия и Blender loop normals согласованы; расхождение появляется на export path (или в glTF attribute/index packing), а не в `Part.box`/`torus_x`/`rod` winding. Audit оставлен отдельным Blender process и не запускается внутри production exporter.

- Python geometry suite on run [47428422111](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47428422111): 18 tests passed, including outward winding for `box`, `torus_x`, `rod` (positive/negative/near-vertical directions), and frustum sides/caps on X/Y/Z axes. This confirms the generator's source primitive winding contract; GLB export still requires the separate post-export check.

- Найдена ещё одна вероятная причина долгого/обрывающегося Unity import job: `neoncity-generator` запускал Unity 6.0 на холодном `Library`, тогда как `unity-compile` уже создаёт и сохраняет совместимый Library cache с тем же Unity version/package/project key. В generator workflow добавлен такой же `actions/cache@v6` с fallback prefix, после скачивания GLB artifacts: первый запуск может восстановить общий cache, следующие — точный cache с GLB source assets. Это снижает первичный import/compile overhead; результат проверяется следующим run.

- Эксперимент с явной BMesh-триангуляцией перед glTF export на run [47429854880](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47429854880) сократил GLB normal-alignment candidates с 426 до 7. Все остальные 21 GLB теперь имеют 0 candidates; оставшиеся 7 находятся только в `JP_CityBicycle_01__Drivetrain` и соответствуют торцевым треугольникам. Khronos: 22 GLBs, 0 errors, 0 warnings. Это подтверждает, что экспортная триангуляция quads была основной причиной 419 расхождений; остаток требует отдельной проверки n-gon/cap triangulation.

- The generator's Unity batch runners now match the proven `unity-compile` runner limits (6 GiB memory, 2 CPUs) while keeping Unity's internal worker count at 1 for predictable import. The previous 5 GiB/1 CPU configuration still lost the runner on batch A; the next cached run tests the matched limits.

- The first staged-batch attempt still exposed all 22 GLBs to Unity at project startup because the complete artifact had been extracted inside `Assets`; the test filter only limited prefab creation, not ScriptedImporter startup imports. Corrected the pipeline: artifact now downloads outside `Assets`, each of three Unity processes receives only its own 7–8 GLB/sidecar pairs, and the test asserts no more than 8 are present. Full pair-set verification runs before staging. Unity Library cache is restored before the first subset is copied. This directly bounds startup import memory instead of merely splitting the test method.

- CI toolchain audit: Ubuntu Noble's unpinned `apt install blender` resolves to Blender 4.0.2. The official Blender 4.5 release index identifies 4.5.17 (2026-11-24) as the latest 4.5 LTS build; its official Linux x64 archive checksum is pinned in the workflow. Generator CI now downloads that archive, verifies SHA-256, and no longer injects system Python 3.12 packages into Blender's bundled Python. This also creates a controlled test of whether the 4.0.2 exporter defect is fixed upstream.

- The isolated exporter probe on Blender 4.0.2 reproduces all 7 remaining `Drivetrain` candidates with both `export_yup=True` and `False`, while the Blender mesh loop-normal audit is 0 before and after BMesh triangulation. Therefore the mismatch is not caused by Z-up/Y-up conversion or source mesh normals; it is in the 4.0.2 glTF export attribute/index path for these cap triangles. The CI toolchain is being moved to pinned Blender 4.5.17 to test the upstream exporter fix before adding any custom normal workaround.

- CI run [47432142768](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47432142768) pinpointed a workflow shell issue, not a Blender/archive problem: `GITHUB_PATH` only updates PATH for subsequent GitHub Actions steps, but the install step immediately invoked `blender --version` in the same shell. The archive downloaded and passed SHA-256 verification, extracted successfully, then failed with `blender: command not found`. Fixed by defining `blender_dir`, adding it to both `GITHUB_PATH` and the current shell's `PATH`, and asserting `command -v blender` before version/module checks. No generator or asset logic changed.

- Blender 4.5.17 exposed a second migration issue immediately after the PATH fix: the isolated audit still called removed `Mesh.calc_normals_split()` and read legacy `MeshLoop.normal`. Updated the audit to use Blender 4.5's `Mesh.corner_normals.foreach_get("vector", ...)` API and retained the same per-loop alignment calculation. This is confined to the isolated diagnostic script; production mesh generation/export is untouched. The failed run is [47441567805](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47441567805); the next run validates this API migration.

## 2026-12-04 — Blender 4.5.17 geometry integrity and Unity import follow-up

- Blender 4.5.17's disposable-copy Mesh.validate(verbose=True) audit exposed source geometry that the earlier exported-normal check could not detect. The bicycle Wheels part had eight pairs of coincident hub caps from opposite capped spokes; Drivetrain had one coincident cap pair from two half-rods; Shop_Awning had one shared internal face pair where two material volumes met.
- Fixed the source geometry rather than suppressing warnings: opposite wheel spokes are now continuous diameters, the crank rod is continuous through the axle, and both faces at the awning's internal material boundary are removed. Outer surfaces, material transitions and silhouettes are preserved.
- The Blender audit now constructs the actual Wheels, Drivetrain and Shop_Awning parts from generator functions instead of maintaining hand-copied test fixtures. It checks disposable mesh copies before and after BMesh triangulation and fails if Blender would modify them. The production export step also fails on any glTF exporter warning that a mesh is invalid.
- Added a duplicate-face invariant to the existing Python geometry contract test across every part in the Japanese catalog. **19 Python tests pass.**
- Blender 4.5.17 production generation, Khronos validation and the GLB/sidecar contract validator passed on run [47445796891](https://github.com/popkakill325-collab/LIMONCHIK/actions/runs/47445796891). No Blender mesh-repair warnings were emitted. Khronos reports 0 errors and 0 warnings. The catalog contains 22 GLBs, 22 sidecars, 220 meshes, 358 primitives, 82,106 vertices, 43,892 triangles and 187 materials; exported-normal candidates: 0.
- The downloaded artifact was independently checked: 43,892 triangles, 0 degenerate triangles, 0 duplicate triangle index sets and 0 opposing-normal candidates. Total GLB payload: 3,152,980 bytes. Reference street and shopfront renders were inspected; the topology cleanup did not introduce visible changes.
- Unity import remains the outstanding gate. The earlier three-batch/7–8 asset approach was replaced by six batches of at most four GLBs, staged outside Assets before copying each subset into the Unity project. A 6 GiB/2 CPU run lost the runner; a 5 GiB/1 CPU run also lost the runner during batch B and did not upload logs, so the exact failure remains unconfirmed. The next queued run lowers the container memory limit to 4 GiB while retaining one CPU and zero standby workers. Do not label Unity import complete until all six batches and the result artifact finish successfully.
- The separate Unity fast-feedback run passed compilation and its available EditMode checks (10 passed, 6 skipped because the full bake cache was unavailable); this is not a substitute for the six generated-GLB import batches.

- Follow-up on Unity resource isolation: the six-batch run with a 4 GiB container limit also lost the hosted runner during batch A before logs could be uploaded. The failure is consistent with host-level memory pressure, but the exact exit cause remains unconfirmed. The next configuration lowers the container limit to 3 GiB, keeps one CPU and zero standby workers, and splits 22 assets into eight batches of at most three. This is a resource-isolation change, not a claim that Unity import has passed.

- The 3 GiB/eight-batch attempt also lost the hosted runner during batch A, so reducing the container limit alone did not resolve it. Inspection of the deterministic batch assignment showed that JP_Bench_01 and JP_StreetSegment_10x20 were present together in every failed batch-A configuration. They are now isolated into their own single-asset batches A and B; the remaining 20 assets are distributed across batches C–H (at most four each). This is a diagnostic isolation, not a confirmed asset defect; the next Unity run must establish which batch, if any, reproduces the failure.


## Этап 8 — перевод production asset pipeline на FBX и очистка проекта (2026-12-05)

- Производственный формат японской библиотеки — FBX; Unity использует встроенный ModelImporter. GLB/glTFast больше не являются частью текущего pipeline. Sidecar `.neoncity.json` хранит метрические и collider contracts, material slots и точную PBR-палитру.
- Удалены устаревшие инструкции, предписывавшие GLB/glTFast, из AGENTS.md, GO_TO_CITY, аудита, art direction и Unity README. Старые записи worklog сохранены как история, а не переписаны задним числом.
- Удалены Ezereal Demo Scene, демонстрационные материалы и скрипты, а также demo terrain/textures. Runtime scripts, vehicle FBX, материалы и игровые prefabs сохранены: NeonCityGameplayConfig ссылается на player/traffic prefabs этого пакета.
- Удалена неактивная дублирующая сцена `Assets/Scenes/main.unity`: Build Settings и setup pipeline используют только `Assets/Scenes/NeonCity.unity`.
- Удалён старый `NeonCityUnity.zip`: он содержал десять устаревших копий C#-скриптов/README, уже находящихся в актуальном Unity project.
- Удалён пустой, не назначенный `Assets/DefaultVolumeProfile.asset`; активный URP pipeline не ссылается на него.
- Удалённый demo content не входит в runtime build; удаление будет подтверждено Unity import/compile и поиском missing GUID references.

