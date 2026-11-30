# Оновлення острова з Blender

Працює для поточного Forest Biome та JSON version 1. Unity importer використовує editor-бібліотеку ID, оновлює source prefab і викликає наявний baker зі shared Mesh/Data cache. У сценах генератора посилання на готові prefabs міняти не потрібно.

## Звичайний цикл

1. Відкрити `Art/ForestBiome/ForestBiome_Grass.blend`. Редагувати композицію у `Forest_Islands`, канонічні моделі — у `Forest_Canonical` / галереї. Зберегти `.blend`.
2. У Blender Text Editor відкрити `Art/ForestBiome/Scripts/export_forest_biome.py` та натиснути **Run Script**. Дочекатися успішного `EXPORT_COMPLETE`. Скрипт оновлює пакет у `Art/ForestBiome/Export`; Unity запускати з Blender не потрібно.
3. У Unity відкрити **Tools → Surface Fragments → Blender Island Import**.
4. Бібліотека `Assets/IslandLibrary/Forest/Editor/BlenderIslandLibrary.asset` уже налаштована. Біля потрібного острова натиснути **Use**, потім **Update From Blender & Bake**. Вибір JSON і бібліотеки запам’ятовується.

Після першого вибору наступні оновлення — одна кнопка. Така сама **Update From Blender & Bake** є в Inspector зареєстрованого source prefab на `FragmentIslandAuthoring`. Вона відкриває вікно імпорту й одразу виконує оновлення.

Якщо Unity source відкритий у Prefab Mode, спочатку зберегти його правки. Імпорт закриє чистий Prefab Mode перед оновленням. У Play Mode кнопка вимкнена.

Для фонового експорту з уже збереженого `.blend` також підходить:

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe' --background Art/ForestBiome/ForestBiome_Grass.blend --python Art/ForestBiome/Scripts/export_forest_biome.py
```

## Що оновлюється та зберігається

- `instance_id` зберігає source GameObject при переміщенні, rename та зміні parent. Нові ID додаються; відсутні у повному JSON списку керовані nodes видаляються. Повторний імпорт не створює новий root prefab.
- `island_id` зв’язаний із конкретним source prefab у бібліотеці. Його GUID, bake record і generated prefab залишаються чинними; Scene/Generator references продовжують працювати.
- Позиції, rotation, scale, footprint, порти та Cell Size беруться з JSON. Reveal settings, boundary paths для окремого показу та output link залишаються з Unity.
- Ручні nodes поза керованою ієрархією зберігаються. Якщо видалення/заміна імпортованої моделі зачепить ручні дочірні об’єкти, імпорт зупиниться з поясненням. Перенести ці додавання поза видалюваний node й повторити.
- Canonical FBX оновлюється за тим самим шляхом, без заміни `.meta`. Незмінений payload не реімпортується. Зміна однієї FBX-моделі перебудовує лише її geometry slot; shared Mesh/Data GUID залишаються тими самими.
- Перестановка або scale екземпляра не змінюють mesh fingerprint. Тому така правка не нарізає дерева повторно. Інший Cell Size створює інший cache variant, як і раніше.
- Палітра flat-color матеріалів надходить із `library.assets.json`. Source materials зберігають посилання; матеріали generated outputs поки локальні для кожного острова. Після зміни спільної палітри перезапекти також інші острови, яким потрібні нові кольори.

Зміна спільної геометрії доступна всім outputs, що посилаються на її Mesh/Data. Сам importer перезапікає лише вибраний острів, не перебудовує мовчки інші source prefabs або сцени.

## Домовленості в Blender

- Зберігати `asset_id`, `island_id`, `instance_id` та `port_id` при редагуванні. Дублікат декорації потребує нового `instance_id`; нова незалежна модель — нового canonical `asset_id`.
- Екземпляри одного asset мають linked mesh data. Якщо зробити Mesh незалежним, треба зареєструвати для нього новий canonical prototype, а не залишити старий ID із іншою геометрією.
- Empty-групи підтримуються; їм також потрібен `instance_id`. Експортується локальна ієрархія, presentation offset кореня не переноситься.
- Для поточного набору сцени `Forest_Canonical` та `Forest_Islands` і метричний масштаб залишаються умовою exporter. Це не автоматичний exporter будь-якого довільного Blender-файлу.
- Footprint читається з актуальної POLY curve з `metadata_role = footprint`. Reveal boundary читається з POLY guide відповідного порту. Позиція й outward normal беруться з port Empty: напрямок його локальної +Z стрілки має лежати назовні в Blender XY. Width — властивість `width`.
- `AssetExportState.json` зберігає fingerprints і baseline шести legacy snapshots. Його слід зберігати разом із пакетом. Незмінені legacy моделі не дублюються у FBX. Після реальної правки legacy geometry canonical переходить на FBX-backed версію; це створює новий shared slot один раз, старий snapshot лишається доступним. Після цього FBX оновлюється за стабільним шляхом.

## Помилки та межі оновлення

Format/version, IDs, parents, transforms, paths, footprint, порти та потрібні payloads перевіряються до запису source. Дублікат ID або невалідний JSON не замінює source/output. Прогрес bake можна скасувати: source вже міститиме оновлену композицію, а попередній output залишиться; повторити кнопку для завершення.

Запис FBX, canonical assets, source та bake — послідовні операції Unity, а не загальна атомарна транзакція. При помилці диска/імпорту перевірити повідомлення та повторити після усунення причини. Unsaved Unity-перестановки керованих nodes не слід змішувати з Blender update: JSON є джерелом їхніх transforms.

## Перевірено в Unity 6000.3.10f1

- Повторний імпорт трьох островів: 13 / 10 / 12 shared hits, 0 rebuilt.
- Blender-переміщення берези та перенесення її в нову Empty-групу: 12 hits, 0 rebuilt, попередній ID збережений.
- Зміна вершини одного каменя у Blender: 11 hits, 1 rebuilt. Mesh/Data GUID збережені; revision оновився.
- Source/output/bake record, попередні node IDs і reveal settings звірено до/після; композицію після перевірки повернуто до початкової.
- Пакет із дубльованим ID відхилено; source та generated prefab не змінилися.
- Вікно імпорту оглянуто, кнопку натиснуто через UI; повторне оновлення завершилося без нової нарізки. Скріншот: `Art/ForestBiome/Previews/Unity_Blender_Import.png`.

Нові острови можна імпортувати тим самим вікном, але додавання нового output у Templates генератора залишається явною ручною дією. Нових dependencies або runtime importer немає.
