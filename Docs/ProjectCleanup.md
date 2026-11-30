# Перехід до основного проєкту карткової гри

## Етап 1: очищення

Початково видалено 78 файлів вмісту (приблизно 90 МБ) та відповідні `.meta`. За окремим побажанням Text Morpher відновлено: його 6 assets і допоміжний `DoTweenTest.cs` перенесено до `Assets/Prototypes/TextMorpher` зі збереженням GUID. Видаленими лишаються 71 файл: ралійний `My Dream Game`, старі загальні тестові сцени, експерименти health/inventory/jump/rotation, Freddy/Tiger із тестовими матеріалами й текстурами, template Readme/TutorialInfo та кілька невикористаних demo assets.

Перед видаленням Unity `AssetDatabase.GetDependencies` перевірив ресурси карткової гри, world/reveal pipeline та налаштувань рендерингу. Для захищених файлів збережено SHA-256, включно з `.meta`; після очищення їхні байти не змінилися. Код карткової гри та всі п’ять її сцен залишені на старих шляхах. З Build Settings прибрано тільки видалений `TextMorpherTest`; порядок карткових сцен збережено.

Точний список: [ProjectCleanupManifest.json](ProjectCleanupManifest.json). У ньому `removedAssets` не враховує окремі `.meta` і metadata самих папок.

## Що залишено навмисно

- `Assets/Prototypes/TextMorpher`: окремо збережений GPU text morphing prototype. Відкрити `TextMorpherTest.unity`; клавіші 1–5 перемикають текст. В основні Build Settings не повернуто. Manifest містить mapping `restoredPrototypeAssets` зі старих шляхів на нові.
- `Assets/RealtimeCardPrototype`: вся карткова гра, включно з кампанією, boss, overworld, ресурсами, моделями карт, аудіо та навігаційними даними.
- `Assets/SurfaceFragments`, `SurfaceFragmentPrototype`, `Voxelization`, `Generated`, `IslandLibrary`, `Islands`, `Models/Islands`, а також `Art` і `Docs/IslandPipeline`: світ островів та його authoring. Назва Prototype сама по собі не означає, що код зайвий: `FragmentMeshCache` використовує `CellFragmentBuilder` із `SurfaceFragmentPrototype`.
- `Assets/FSM`, `Assets/SaveObjectPosition.cs`, частина `Assets/Skyden_Games`: мають serialized-зв’язки з картковими сценами або їхніми транзитивними залежностями. Зокрема, `SaveObjectPosition` є в `BossRealtimeCardPrototype`. FSM залишено цілком, бо Unity asset dependency graph не перелічує звичайні C# type references між його файлами. Для видалення потрібен окремий розбір старих scene objects; на цьому етапі вони не змінюються.
- `Assets/Settings`, `InputSystem_Actions.inputactions`, TextMesh Pro, Plugins, DOTweenSettings та Unity-generated Visual Scripting data: налаштування, шрифти й інфраструктура. Packages і сторонні dependencies не видалялися.

Сумнівні ресурси не переносилися, щоб не створювати зайвий ризик для шляхів, GUID та імпорту. `retainedExternalAssets` у manifest показує залишені залежності за межами основних папок.

## Резервна копія

- Git checkpoint до очищення: **9a358446** (`Add forest biome and Blender island update workflow`). Він містить видалені tracked files.
- Локальна копія видалених assets разом із `.meta` та старими Build Settings: `ProjectBackups/CardGameCleanup-2026-11-30/`. Вона знаходиться поза Unity `Assets` і не додається в Git. Вміст backup не імпортується Unity.
- Звіт аудиту з hashes: `Temp/CardProjectCleanup/Plan.json`; це тимчасовий діагностичний файл, не довготривалий backup.

Для вибіркового відновлення копіювати конкретний asset разом із його `.meta` назад на початковий шлях або брати потрібні файли з checkpoint. Глобальний reset проєкту для цього не потрібен.

## Наступні етапи

2. Перенести вміст `RealtimeCardPrototype` до основної структури через Unity `AssetDatabase.MoveAsset`, зберігаючи `.meta`/GUID. Орієнтир: `Assets/Scenes` (Combat, Campaign, Overworld), `Assets/Scripts` (Cards, Combat, Player, World), `Assets/Art`, `Assets/Prefabs`, `Assets/Data`, `Assets/Editor`, `Assets/Generated`, `Assets/Settings`, `Assets/ThirdParty`. Зберегти логічні `Resources.Load` keys і назви сцен, оновити hardcoded editor paths та документацію.
3. Визначити стартову сцену, узгодити нову назву гри/Unity-проєкту та репозиторію. Перейменування папки проєкту робити при закритому Unity, repository name — окремою погодженою дією. Namespace `RealtimeCardPrototype` не перейменовувати разом із файловим перенесенням.

На етапі 1 архітектура карткової гри, поведінка gameplay, назви проєкту та репозиторію не змінюються.
