# 02. Архитектура: слои, сборки и переиспользование сингл/мультиплеер

## 1. Главная идея

Есть **одна** реализация правил игры (`sim core`). Она чистая: получает состояние
мира и ввод, возвращает новое состояние. Всё остальное — обвязка вокруг неё:

```
                       +--------------------------+
   ввод игрока  --->   |        SIM CORE          |  ---> состояние мира
                       | (правила игры, C# и Go)  |
                       +--------------------------+
                          ^                    |
                          |                    v
                    транспорт            презентация
                 (сеть или loopback)  (рендер, звук, UI)
```

Синглплеер и мультиплеер отличаются **только тем, кто вызывает `Simulate()` и откуда
берётся авторитетное состояние**. Логика движения, стрельбы и машин — одна и та же.

## 2. Слои

| Слой | Ответственность | Знает про Unity | Знает про сеть |
| --- | --- | --- | --- |
| **Sim** | Правила игры: состояние, тик, коллизии, урон | нет | нет |
| **Sim.Data** | Конфиги (`SimConfig`), таблицы оружия/машин, коллизионная карта | нет | нет |
| **Protocol** | Схемы сообщений, бит-пакеры, квантизация | нет | да |
| **Net** | Транспорт, надёжность, репликация, предсказание, реконсиляция | нет | да |
| **App** | Composition root, режимы (сингл/клиент/сервер), жизненный цикл | да | да |
| **Presentation** | Виды сущностей, интерполяция для рендера, анимация, VFX, звук, камера | да | нет |
| **UI** | Меню, ввод IP, HUD, диагностика | да | нет (через App) |
| **Input** | Сбор `InputCommand` из Input System | да | нет |
| **EditorTools** | Сборка сцен, экспорт коллизий, генераторы | да | нет |

**ARCH-001.** Зависимости идут строго вниз по этой таблице. `Sim` ЗАПРЕЩЕНО
зависеть от чего-либо, кроме `Sim.Data` и стандартной библиотеки.
**ARCH-002.** `Presentation` ЗАПРЕЩЕНО зависеть от `Net`. Он читает только
интерполированный снимок состояния и поток событий.

## 3. Сборки Unity (asmdef) — механическая защита архитектуры

```
Assets/
  Game.Sim/            Game.Sim.asmdef            references: Game.Sim.Data
  Game.Sim.Data/       Game.Sim.Data.asmdef       references: -
  Game.Protocol/       Game.Protocol.asmdef       references: Game.Sim.Data
  Game.Net/            Game.Net.asmdef            references: Game.Sim, Game.Protocol
  Game.App/            Game.App.asmdef            references: все ниже
  Game.Presentation/   Game.Presentation.asmdef   references: Game.Sim, Game.Sim.Data
  Game.Input/          Game.Input.asmdef          references: Game.Sim.Data
  Game.UI/             Game.UI.asmdef             references: Game.Sim.Data
  Game.EditorTools/    Game.EditorTools.asmdef    (Editor only)
  Tests/
    Game.Sim.Tests/        (EditMode)
    Game.Protocol.Tests/   (EditMode, golden-векторы)
    Game.Net.Tests/        (EditMode, симулируемый транспорт)
    Game.Playmode.Tests/   (PlayMode, smoke)
```

**ARCH-003.** `Game.Sim.asmdef` и `Game.Sim.Data.asmdef` ОБЯЗАНЫ иметь
`"noEngineReferences": true`. Это делает `using UnityEngine` невозможным физически,
а не «по договорённости».
**ARCH-004.** `Game.Sim` ОБЯЗАН собираться как отдельный .NET-проект вне Unity
(папка `sim-core-csharp/` с `.csproj`, ссылающимся на те же .cs файлы) — чтобы
кросс-языковые тесты с Go можно было гонять в CI без Unity.

## 4. Репозиторий

```
/AGENTS.md
/docs/                     эта документация
/unity/                    Unity-проект (Assets, Packages, ProjectSettings)
/server/                   Go-сервер
  cmd/gameserver/
  internal/...
  go.mod
/proto/                    единая схема протокола (source of truth) + кодогенератор
  schema/*.yaml
  gen/                     генератор (Go), выход: server/internal/protocol + unity/Assets/Game.Protocol/Generated
/sim-spec/                 спецификация симуляции в машиночитаемом виде
  config/*.json            SimConfig-дефолты, таблицы оружия и машин (общие для Go и C#)
  vectors/                 golden-векторы: сериализация и трассы симуляции
/tools/                    скрипты сборки, эмулятор сети, нагрузочный бот
```

**ARCH-005.** Конфиги в `/sim-spec/config` — единственный источник правды.
Go читает их напрямую; Unity — через импортированные копии (шаг сборки копирует,
не дублирует руками). Хеш конфига сверяется при подключении (`PROTO-004`).

## 5. Ключевые интерфейсы

```csharp
// Game.Sim — ничего лишнего, всё остальное строится на этом.
public interface ISimulation {
    int Tick { get; }
    void Step(in SimInputSet inputs);          // ровно один тик
    void SaveTo(ref WorldState dst);           // снимок состояния (value-copy)
    void RestoreFrom(in WorldState src);       // откат, для реконсиляции/rollback
    void DrainEvents(List<SimEvent> dst);      // выстрелы, попадания, взрывы, смены сидений
}

public readonly struct InputCommand {         // ввод одного игрока за один тик
    public readonly int Tick;
    public readonly sbyte MoveX, MoveY;       // квантизованный стик [-127..127]
    public readonly ushort YawQ, PitchQ;      // направление прицела
    public readonly ButtonFlags Buttons;      // Jump|Sprint|Fire|Reload|Interact|Handbrake|...
}
```

```go
// server/internal/sim — тот же контракт, идиоматично для Go.
type Simulation interface {
    Tick() uint32
    Step(inputs InputSet)
    Save(dst *WorldState)
    Restore(src *WorldState)
    DrainEvents(dst *[]Event) 
}
```

**ARCH-006.** `WorldState` ОБЯЗАН быть копируемым за O(размер мира) без аллокаций:
структуры + плоские массивы, индексируемые по слоту сущности (SoA/AoS без ссылок,
никаких `class`/`pointer` внутри). От этого зависит вся реконсиляция и лаг-компенсация.
**ARCH-007.** Идентификация сущностей: `EntityId { ushort Slot; ushort Generation; }`.
Переиспользование слота ОБЯЗАНО инкрементить `Generation`, чтобы «мёртвые» ссылки
не указывали на новую сущность.

## 6. Три режима запуска на одном коде

```csharp
public enum GameMode { SinglePlayer, NetworkClient, DedicatedServer /*, ListenHost */ }
```

| Режим | Кто владеет симуляцией | Транспорт | Презентация |
| --- | --- | --- | --- |
| SinglePlayer | локальный `SimulationHost` (авторитет = локально) | `LoopbackTransport` | да |
| NetworkClient | `PredictedSimulation` + серверные снапшоты | `UdpClientTransport` | да |
| DedicatedServer (Go) | `sim` в Go | UDP | нет |

**ARCH-008.** Синглплеер ОБЯЗАН быть реализован как «клиент, подключённый к
локальному C#-хосту через `LoopbackTransport`», проходящий тот же путь:
ввод → команда → симуляция → снапшот → интерполяция → рендер. Разрешено (и СЛЕДУЕТ)
отключать в синглплеере интерполяционную задержку и предсказание: авторитетный тик
локален, поэтому `interpolationDelay = 0`, `prediction = passthrough`. Это должно
быть параметром конфигурации, а не отдельной кодовой веткой.

**ARCH-009.** `ITransport` — единственная точка абстракции сети:

```csharp
public interface ITransport {
    void Send(int channel, ReadOnlySpan<byte> payload);   // 0 = unreliable, 1 = reliable ordered
    bool TryReceive(out int channel, out ReadOnlySpan<byte> payload);
    TransportStats Stats { get; }                          // rtt, loss, jitter
    ConnectionState State { get; }
}
```
Реализации: `UdpTransport`, `LoopbackTransport`, `SimulatedNetworkTransport`
(обёртка, добавляющая задержку/джиттер/потери — используется в тестах и в отладочном меню).

**ARCH-010.** Наличие C#-хоста (`SimulationHost` в `Game.Net`) обязательно и полезно
не только для сингла: он даёт возможность гонять полный игровой цикл в PlayMode-тестах
без Go-сервера и служит референсом для сверки поведения с Go (`TEST-030`).

## 7. Данные вместо кода: как добавляются новые сущности

**ARCH-011.** Новое оружие/машина/пропс добавляется:
1) записью в JSON-таблицу в `/sim-spec/config`;
2) при необходимости — новым `IWeaponBehaviour`/`IVehicleBehaviour` в `Game.Sim` и его Go-двойником;
3) визуальным префабом + маппингом `contentId -> prefab` в `PresentationCatalog`.

Правки в `Game.Net`, `Game.Protocol` и сериализации при этом ЗАПРЕЩЕНЫ. Если они
потребовались — значит, протокол спроектирован слишком узко, и это нужно исправлять
в схеме, а не хардкодом.

## 8. Композиция и DI

**ARCH-012.** Один composition root на режим: `SinglePlayerBootstrap`,
`NetworkClientBootstrap`. Он создаёт симуляцию, транспорт, репликатор, презентер и
связывает их. Внедрение — конструкторами. Контейнер (VContainer) МОЖНО использовать,
но обязательным не является; сервис-локаторы и `static Instance` ЗАПРЕЩЕНЫ.
**ARCH-013.** Никакой логики в `Awake/Start` префабов. Виды создаются презентером
и получают всё нужное через `Initialize(...)`.

## 9. Поток данных на клиенте (один кадр)

```
1. Input System           -> InputCommand (собирается как можно позже перед тиком)
2. NetworkClock           -> сколько тиков симуляции пора выполнить
3. PredictedSimulation    -> Step() на каждый локальный тик, сохранение в ring buffer
4. SnapshotReceiver       -> распаковка снапшота, применение к авторитетному стейту
5. Reconciler             -> сравнение, откат + реиграние неподтверждённых вводов
6. EntityInterpolator     -> для чужих сущностей: состояние на renderTime = now - interpDelay
7. Presenter              -> обновление видов, аниматоров, VFX; сглаживание ошибки предсказания
8. Camera                 -> обновляется последним, на частоте кадров, от сглаженной позиции
```

**ARCH-014.** Шаги 1–5 ОБЯЗАНЫ жить в `Game.Net` и быть тестируемыми без Unity
(время — через `ITimeSource`, транспорт — через `ITransport`).
**ARCH-015.** Шаги 6–8 ОБЯЗАНЫ работать по данным, а не по событиям сети: презентация
читает `WorldSnapshotView` (prev/next + alpha) и не имеет доступа к пакетам.

## 10. Многопоточность

**ARCH-016.** Приём/отправка UDP на клиенте — на отдельном потоке; обмен с игровым
потоком через lock-free очередь пулированных буферов. Причина: приём в `Update`
привязывает джиттер сети к джиттеру кадров.
**ARCH-017.** Симуляция — однопоточная. Параллелизм внутри тика ЗАПРЕЩЁН (риск
недетерминированности) до отдельного решения с явной детерминированной схемой.

## 11. Что делать, когда «неудобно»

Типичные соблазны и правильные ответы:

| Соблазн | Правильно |
| --- | --- |
| «Дам симуляции доступ к `Transform`» | Симуляция владеет позицией; `Transform` — производная от неё |
| «Проверю попадание через `Physics.Raycast`» | Райкаст по коллизионной карте `Sim`, одинаковой на клиенте и сервере |
| «Пусть клиент отправит "я попал"» | Клиент отправляет только ввод (кадр стрельбы + направление); попадание считает сервер |
| «Прыжок сделаю в аниматоре» | Прыжок — импульс в симуляции; аниматор реагирует на флаг `IsAirborne` |
| «Возьму `Random.value` для разброса» | Детерминированный PRNG из `Sim`, сеянный сервером (`WPN-012`) |
| «Синглу сеть не нужна, напишу проще» | Синглплеер = loopback; вторая реализация ЗАПРЕЩЕНА |
