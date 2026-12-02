# Основна структура карткової гри

Вміст колишньої `Assets/RealtimeCardPrototype` перенесено до основних папок Assets. Порожню стару папку прибрано. Namespace, назви класів, імена сцен і gameplay-код залишено незмінними.

```text
Assets/
  Scenes/
    Combat/
    Campaign/
    Overworld/
  Scripts/
    Bootstrap/
    Cards/Abilities/
    Combat/Effects/
    Combat/Enemies/
    Player/
    UI/
    World/
  Art/
    Models/Cards/
    Materials/
  Resources/
    Cards/
    CardAudio/
    EnemyActionIcons/
    Overworld/
    VoxelModels/
    CardEffects.shader
    ShockRadius.shader
```

У Combat містяться сцени `RealtimeCardPrototype`, `BossRealtimeCardPrototype`, `OverworldTrainingBattle`; у Campaign — `CampaignRealtimeCardPrototype`; у Overworld — `OverworldPrototype`. NavMesh assets спочатку перенесено разом із boss-сценою, а згодом видалено з дозволу користувача разом із непотрібною навчальною FSM-ареною. Карткова boss-сцена використовує свій runtime bootstrap.

Папки Scripts розділяють ініціалізацію сцен, карти та їхні механіки, бойові ефекти, ворогів, стан гравця, UI та overworld progression. Source FBX карт лежать у Art/Models/Cards, Water material — у Art/Materials.

Card prefabs, каталог і динамічно завантажувані shaders навмисно залишено всередині Resources. Ключі `Cards/PlayerCardCatalog`, `CardAudio/...`, `EnemyActionIcons/...`, `Overworld/ValemereMap`, `CardEffects`, `ShockRadius` не змінилися. Наявний `DOTweenSettings.asset` у спільній Resources збережено.

Перевірено збереження вмісту й GUID усіх **130 перенесених файлів**, а також усіх **51 шляху файлів відносно Resources**. Scene/material/model/prefab/MonoScript references продовжують використовувати ті самі GUID. При злитті Resources та видаленні порожнього контейнера прибрано тільки metadata двох порожніх wrapper-папок, на які не було asset references.

Build Settings містить нові шляхи сцен зі старим порядком та enabled states. Campaign до Build Settings не додано — її не було в цьому списку до перенесення.

Повний mapping старих і нових шляхів, GUID та file hashes: [CardGameLayout.json](CardGameLayout.json). Локальний backup із `.meta` та старими Build Settings: `ProjectBackups/CardGameLayout-2026-12-02/`, поза Assets та Git. Не імпортувати backup поруч із чинними assets: він містить ті самі GUID. Для зворотного перенесення користуватися mapping і переносити asset разом із `.meta`.

Острови й `Assets/Prototypes/TextMorpher` збережено. Інструменти reveal/Blender pipeline пізніше об’єднано під `Assets/Fragmentation`, з окремими SurfaceFragments і Voxelization. Актуальні editor helper/documentation paths оновлено. Старі шляхи в `ProjectCleanupManifest.json` описують історичний snapshot очищення; цей mapping також відображає стан до подальшого видалення навчальних NavMesh assets. Після перенесення користувач окремо дозволив видалити legacy Enemy, SaveSystem і решту навчальної арени з boss-сцени разом із FSM/Skyden/Visual Scripting; через ці навмисні правки hash boss-сцени відрізняється від початкового migration snapshot. Деталі — у `ProjectCleanup.md`.

Unity спочатку використовувався для перенесення; завершальні правки шляхів і документації виконано файлово. Gameplay не змінювався. Фінальна компіляція та коротка перевірка сцени — при наступному запуску Unity.
