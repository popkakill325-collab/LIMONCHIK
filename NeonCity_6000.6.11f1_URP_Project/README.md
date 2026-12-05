# Neon City — Unity 6.6 URP project

Проект использует собственную детерминированную генерацию города, но выполняет её заранее в Unity Editor. Во время игры устройство не генерирует дороги, здания и меши: оно только загружает готовые чанки и освобождает удалённые.

## Среда

- Unity Editor: **6000.6.11f1**.
- URP: **17.6.0**.
- Input System: **1.20.1**.
- Addressables: **2.11.2**.

## Первый запуск

1. Открой проект в Unity **6000.6.11f1** и дождись импорта пакетов.
2. Открой сцену **Assets/Scenes/NeonCity.unity**.
3. Выбери **Neon City → Bake City**.
4. По умолчанию выбран диапазон X/Z от -7 до 7: 15×15 = 225 чанков, примерно 1.44×1.44 км = **2.07 км²**.
5. Нажми **BAKE CITY** и дождись завершения.
6. Нажми **Play**.

Если World Config не выбран автоматически, укажи **Assets/NeonCity/Config/DefaultWorldConfig.asset**.

## Как устроен Bake

ChunkGenerator создаёт данные чанка, а ChunkBuilder один раз строит геометрию в Editor. Bake сохраняет:

- отдельный prefab для каждого чанка;
- постоянные Mesh assets вместо временных runtime-мешей;
- постоянные Material assets для процедурных fallback-материалов;
- отдельный упрощённый объединённый MeshCollider для зданий в каждом чанке;
- сериализованные данные дорожных сегментов и точек магазинов в ChunkView;
- Addressables address для каждого prefab;
- CityManifest.asset с координатами, адресами и seed.

Все результаты находятся в **Assets/NeonCity/BakedCity/Builds/**. Каждый запуск Bake создаёт отдельную сборку; предыдущая назначенная карта остаётся активной до успешного завершения новой.

Текущая сетка работает в нативных метрах: WorldMath.CH = 96, 1 Unity Unit = 1 метр, каждый чанк — 96 × 96 м; масштаб корневого объекта стримера должен оставаться (1, 1, 1), коэффициент worldScale не используется. Шаг дорожной сетки — 48 м. Карта по умолчанию 15×15 чанков, примерно 1.44×1.44 км = **2.07 км²** (225 prefab-чанков). Диапазон можно уменьшить для быстрых тестовых Bake.

Bake сохраняет геометрию и игровые данные, а не lightmap. Для японских модульных ассетов используется FBX и штатный Unity Model Importer: положи `.fbx` вместе с `.neoncity.json` в `Assets/NeonCity/Source/JapanStreet`, затем выполни `Tools → NeonCity → Build Prefabs From Selected FBXs`. Дополнительный importer package не требуется. Импортированные prefab-модели назначай в WorldConfig; они попадут в запечённые чанки как зависимости.

## Runtime streaming

Каждый чанк имеет коллайдер рельефа и один объединённый упрощённый MeshCollider для процедурных зданий. Префабы из внешних пакетов могут содержать собственные простые коллайдеры; FBX-модели без собственных коллайдеров получают общий bounding collider здания при Bake.

ChunkStreamer больше не вызывает ChunkGenerator или ChunkBuilder. Он:

1. загружает основную область вокруг target;
2. по смещению target между кадрами определяет направление и заранее ставит в очередь чанки впереди;
3. асинхронно создаёт нужный prefab через Addressables;
4. держит ссылку на загруженный handle;
5. при выходе чанка за unloadRadius вызывает Addressables.ReleaseInstance.

При повторном Bake старые сборки удаляются только после успешного назначения новой карты. Отмена или ошибка откатывает manifest и удаляет незавершённую сборку вместе с её Addressables entries.

Для каждого chunk prefab создаётся отдельный Addressables bundle (Pack Separately). Общие зависимости, найденные в prefab-чанках (материалы, повторно используемые модели и их ресурсы), автоматически регистрируются в отдельной группе **NeonCity Shared Assets**, тоже с Pack Separately. Так повторно используемые ресурсы не копируются в каждый chunk bundle и загружаются как общие зависимости. Уникальные baked Mesh assets остаются в bundle своего чанка. После подключения реальных ассетов проверь Build Layout и Analyze → Check Duplicate Bundle Dependencies. Радиусы Load Radius и Unload Radius находятся в DefaultWorldConfig.

## Player build

В Editor Play Mode Addressables использует выбранный Play Mode Script (обычно Use Asset Database). Для самостоятельной сборки игры:

1. Выбери целевую платформу в Build Settings.
2. Выполни **Neon City → Build Addressables Content for Active Platform**.
3. После успешной сборки Addressables собери Player.

После смены платформы Addressables Content нужно построить заново для активной платформы.

## Инструменты

- **Neon City → Open Starter Scene** — открыть стартовую сцену.
- **Neon City → Bake City** — создать новую конечную карту из генератора.
- **Neon City → Build Addressables Content for Active Platform** — создать Addressables bundles/catalog для активной платформы.

## Ограничения текущей версии

Эта работа переводит генерацию города на Editor bake и runtime Addressables streaming. Она сама по себе ещё не добавляет управляемую машину или AI-трафик. В ChunkView.roadSegments сохраняются дорожные сегменты для следующего этапа дорожного AI. В Unity Editor и на Android нужно отдельно проверить реальную производительность, расход памяти и поведение Addressables.
