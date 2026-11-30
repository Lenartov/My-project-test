# Forest Biome в Unity

Повний прохід виконано в Unity **6000.3.10f1 / URP 17.3.0**. Це конкретна інтеграція лісового набору, а не універсальний імпортер довільних Blender-проєктів.

**Для звичайних Blender-оновлень тепер є кнопка Unity.** Використовувати [BlenderUpdates.md](../../Docs/IslandPipeline/BlenderUpdates.md), editor-бібліотеку `Assets/IslandLibrary/Forest/Editor/BlenderIslandLibrary.asset` і **Tools → Surface Fragments → Blender Island Import**. Команди `ForestBiomeSetup` нижче залишені як запис первинної інтеграції; вони не потрібні для щоденного оновлення й не ведуть метадані нового importer.

## Запуск

1. Відкрити `Assets/RealtimeCardPrototype/Scenes/RealtimeCardPrototype.unity` і натиснути Play.
2. Генерується 9 островів із 5 типів, seed **12348**, Gap **0**. Нові острови автоматично збираються анімацією.
3. Вибрати `Fragment Island Map Generator`. У його Inspector доступні `Regenerate Map` і `Open` / `Close` для кожного острова. Seed можна змінювати; не кожен seed гарантує появу всіх п’яти типів.
4. На `FragmentIslandMapShowcase` можна вимкнути `Reveal All On Generation`, щоб перевіряти поступове відкриття та preview сусідів. Компонент також кадрує камеру після генерації.

Вимкнений `Realtime Card Prototype Bootstrap` збережено. Runtime використовує готові prefabs і GPU reveal, без Blender та нарізки. Game build не запускався.

## Збережені ресурси

| Ресурс | Шлях |
| --- | --- |
| Blender-джерело | `Art/ForestBiome/ForestBiome_Grass.blend` |
| FBX та композиції JSON | `Art/ForestBiome/Export/` |
| 10 нових FBX та 16 canonical prefabs | `Assets/IslandLibrary/Forest/` |
| Три source islands і пов’язані outputs | `Assets/Islands/ForestBiome/` |
| Спільні Mesh / FragmentMeshData | `Assets/Generated/FragmentLibrary/` |
| Посилання, GUID і counts | `Art/ForestBiome/UnityIntegrationReport.json` |
| Калібровка осей і масштабу | `Art/ForestBiome/Export/UnityAssetCalibration.json` |

Шість legacy canonical prefabs посилаються на наявні `SourceMeshes` і `SourceMaterials` старого острова. Геометрію не копіювали у нові FBX. Відсутні `Legacy/*.fbx` у каталозі означають відомі моделі; конкретний mapping задано в `AgentScripts/ForestBiomeSetup.cs`.

Старі квадратний і видовжений islands залишені в Templates, переведені на shared cache та мають повністю трав’яну поверхню. Попередні локальні baked meshes залишені на диску; поточні renderers використовують shared outputs. Cell Size скрізь **0.35 у локальних одиницях source Mesh**. Матеріали результатів поки локальні для кожного острова.

## Редагування й регенерація

Переставляти декорації можна у відповідному `Source.prefab`. Після Save використати наявний Inspector `FragmentIslandAuthoring` для регенерації linked output. Позиції, rotation і scale не потребують повторної нарізки того самого Mesh. Зміни canonical prefab впливають на всі його source instances; generated islands потрібно регенерувати.

Для повторного проходу з Blender є службові скрипти. Вони прив’язані до цього набору, назв сцен і каталогу; не призначені для довільного пакета.

```powershell
& 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe' --background Art/ForestBiome/ForestBiome_Grass.blend --python Art/ForestBiome/Scripts/export_forest_biome.py

# In Edit Mode, with this project open and the Pipeline server ready:
unity command --project-path 'F:/UnityProjects/My project test' --caller plugin --skill unity-pipeline script run -- --file AgentScripts/ForestBiomeSetup.cs --entry ForestBiomeSetup.ImportModels --timeout 180
unity command --project-path 'F:/UnityProjects/My project test' --caller plugin --skill unity-pipeline script run -- --file AgentScripts/ForestBiomeSetup.cs --entry ForestBiomeSetup.ImportAndBakeForest --timeout 180
unity command --project-path 'F:/UnityProjects/My project test' --caller plugin --skill unity-pipeline script run -- --file AgentScripts/ForestBiomeSetup.cs --entry ForestBiomeSetup.SaveIntegrationReport --timeout 180
```

Повторний імпорт JSON застосовує Blender transforms до керованих nodes за `instance_id`, тому ручні Unity-перестановки цих nodes заміняться. Reveal settings та linked outputs зберігаються. `ConfigureScene` — окрема команда первинного налаштування сцени; для звичайної регенерації островів вона не потрібна.

Експортер активує `Forest_Islands` і оновлює dependency graph перед читанням transforms. Інакше Blender може повернути identity matrix для об’єктів неактивної сцени. Canonical геометрію звірено з Blender; legacy assets компенсують старі осі wrapper rotation, без перезапису Mesh.

## Виконана перевірка

- Реальна компіляція Unity та Play Mode; кадри просуваються, карта має 9 nodes, 8 connections і всі 5 типів.
- Візуально перевірено карту, декорації зблизька, освітлення та тіні. Знімки: `Previews/Unity_Forest_Map.png`, `Unity_Forest_Close.png`, `Unity_Forest_Reveal.png`.
- Виконано Close та Open центрального острова. Проміжний кадр зупинено на progress приблизно 0.55, після відновлення анімація завершилася до 1.
- П’ять островів посилаються на **16 спільних geometry slots**. Повторний повний імпорт і bake нових островів дав **10 / 12 / 13 cache hits**, **0 rebuilt**; у старих островів **6 / 6 hits**, **0 rebuilt**.
- Виправлено попередження baker про невідповідність назв material assets filenames, зі збереженням GUID і шляхів.
- Помилок компіляції / runtime / shader під час фінального проходу немає. Лишається попереднє попередження Visual Scripting про застарілу node library, яке не належить цьому набору.

Для локального керування Editor встановлено офіційний `com.unity.pipeline` **1.0.1**. Окремий сторонній MCP server не знадобився. Універсальний registry/importer з UI та спільний кеш матеріалів залишаються подальшою роботою.
