# Neon City — Unity 6.6 URP project

Город из коробок генерируется при старте. Никакого Bake и Addressables.

## Среда

- Unity Editor: **6000.6.11f1**
- URP: **17.6.0**
- Input System: **1.20.1**

## Запуск

1. Открой проект и дождись импорта пакетов.
2. Открой сцену **Assets/Scenes/NeonCity.unity** (если её нет — **Neon City → Open Starter Scene**).
3. Нажми **Play**.

Что происходит при Play:

1. `CityGenerator` строит дороги, кварталы и здания.
2. `NeonCityGameplay` ставит машину игрока (Ezereal) на правую полосу дороги и включает трафик.
3. Если машина игрока не назначена в `Resources/NeonCityGameplayConfig.asset`, работает свободная камера (WASD, ПКМ, Q/E).

## Настройки

- Размер и вид города — компонент `CityGenerator` на объекте **Neon City World**.
- Количество машин трафика — `maxTraffic` в `Assets/NeonCity/Resources/NeonCityGameplayConfig.asset`.

Подробнее — в `Docs/WORLD_GENERATION_GUIDE.md` в корне репозитория.
