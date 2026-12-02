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

## Уточнене очищення після перегляду користувачем

За прямим уточненням користувача додатково видалено `Assets/FSM`, `Assets/Skyden_Games`, `Assets/SaveObjectPosition.cs`, пакет `com.unity.visualscripting`, його generated data та `ProjectSettings/VisualScriptingSettings.asset`. Цей етап скасовує попереднє рішення залишити їх, описане вище.

Причина попереднього збереження — serialized-зв’язки boss-сцени зі старим вимкненим `Enemy` prefab та debug-об’єктом `SaveSystem`. Їх тепер теж видалено з `Assets/Scenes/Combat/BossRealtimeCardPrototype.unity`, не змінюючи інших об’єктів сцени. Текстові serialized assets перевірено на залишкові GUID-посилання на видалені ресурси. Поточний відкритий Unity завершив компіляцію без помилок; нового Editor або Play Mode не запускали.

Окрема копія перед цим етапом: `ProjectBackups/RemoveLegacySystems-2026-12-02/`. Вона містить вихідну boss-сцену, видалені ресурси, package manifest/lock та Visual Scripting settings. `ProjectCleanupManifest.json` описує початковий етап 1, а не поточну наявність цих додатково видалених ресурсів.

До наступного погодженого етапу папки ефектів зберігалися окремо:

- `Voxelization` — поверхнева вокселізація у кубики та її GPU reveal. `Resources/VoxelModels/1_Voxel` використовує його renderer і shader; overworld-сцена також має `VoxelRevealRenderer`.
- `SurfaceFragmentPrototype` — початковий standalone preview ефекту нарізаних фрагментів, який зберігає оригінальну зовнішню поверхню. Тут історично залишився спільний `CellFragmentBuilder` у файлі `ConvexCellFragmentBuilder.cs`.
- `SurfaceFragments` — основний persistent workflow: authoring, bake, shared cache, reveal groups, island graph і Blender update. `Editor/FragmentMeshCache.cs` прямо викликає builder із prototype-папки. Тому її не можна видалити цілком без перенесення цього спільного коду.

Окремої `SurfacePrototype` на диску не було: йшлося про `SurfaceFragmentPrototype` та `SurfaceFragments`. Їхній актуальний стан описано нижче.

## Об’єднання ефектів та очищення навчальної сцени

За наступним прямим дозволом користувача інструменти перенесено до однієї папки `Assets/Fragmentation`:

- `SurfaceFragments/Runtime`, `SurfaceFragments/Editor`, `SurfaceFragments/Shaders`: основний збережений ефект, острови, карта й Blender pipeline.
- `Voxelization/Runtime`, `Voxelization/Editor`: окремий кубічний ефект та його інструменти.
- `SurfaceFragmentPrototype` видалено разом із standalone preview-компонентом, його custom inspector, shader і README. Посилань на ці assets у сценах, prefabs та інших serialized assets не знайдено. Спільний `CellFragmentBuilder` збережено в `SurfaceFragments/Editor/CellFragmentBuilder.cs`; алгоритм та AlgorithmVersion кешу не змінювалися.

Усі перенесені assets зберігають свої `.meta` та GUID. Runtime namespaces, component names, shader names, Resources keys, source/готові острови та shared cache не змінено. Нове розташування не потребує повторного bake. Огляд: [Fragmentation](../Assets/Fragmentation/README.md).

Із `BossRealtimeCardPrototype.unity` прибрано решту 19 вимкнених об’єктів навчального FSM-тесту: `Player`, чотири патрульні точки, стару арену з Ground/Cube/Sphere/Cylinder, її Camera, Directional Light та NavMeshSurface. Картковий bootstrap збережено без змін: він створює власні камеру, світло, стіл, боса й руку; код карткової гри не використовує NavMesh. Два baked NavMesh assets видалено після перевірки, що вони не мають інших serialized-посилань. Інші чотири сцени не змінено, включно зі сценою генератора островів.

Резервна копія до цього етапу: `ProjectBackups/ConsolidateEffects-2026-12-02/` (ефекти, сцени з `.meta`, Docs та AGENTS.md), поза Assets і Git. Перевірено hashes перенесених assets, GUID, локальні scene references та залежності prototype; Unity не запускали. Компіляція й візуальна перевірка залишаються для наступного запуску Editor.

Окремо виявлено вже наявні посилання `OverworldPrototype.unity` на 12 відсутніх prefab GUID (20 екземплярів). Їх не видалено й сцену не переписано: це потребує окремого з’ясування походження та відновлення ресурсів. Ця проблема існувала до об’єднання ефектів.

## Наступні етапи

2. **Виконано:** вміст `RealtimeCardPrototype` перенесено до основних `Assets/Scenes`, `Assets/Scripts`, `Assets/Art` і спільної `Assets/Resources`. GUID, логічні `Resources.Load` keys та назви сцен збережено. Поточна структура й mapping: [CardGameLayout.md](CardGameLayout.md). Шляхи вище та в manifest належать історичному snapshot етапу 1.
3. Визначити стартову сцену, узгодити нову назву гри/Unity-проєкту та репозиторію. Перейменування папки проєкту робити при закритому Unity, repository name — окремою погодженою дією. Namespace `RealtimeCardPrototype` не перейменовувати разом із файловим перенесенням.

На етапі 1 архітектура карткової гри, поведінка gameplay, назви проєкту та репозиторію не змінюються.
