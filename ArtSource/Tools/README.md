# Инструменты Blender и Unity URP

Проверяемый цикл для одного ассета. Запускайте команды из корня `TrollVsElves4`. Инструменты используют `bpy`, BMesh и NumPy из Blender 5.3, в том числе при пакетном запуске. Для работы в текущей сцене вызывайте те же функции через Blender MCP.

| Инструмент | Для чего нужен |
|---|---|
| `review` / `create_review` | Создаёт отдельную сцену, пять ортокамер и, по калибровке, направляющие из исходного листа. Параметр `--game` добавляет три пресета экранного масштаба VS01. |
| `render_review` | За один запуск сохраняет виды и общий PNG-коллаж, а при наличии направляющих ещё сравнение с листом и HTML-отчёт. Опция `--clay` даёт нейтральный материал для ревью формы. |
| `compare` / `compare_images` | Сравнивает готовый прозрачный рендер и зарегистрированную маску, выдаёт цветное наложение, IoU, прямоугольники и отношение ширины к высоте. В составе `review` можно измерять также одноимённые контрольные точки. |
| `check` / `geometry_check` | Считает треугольники после модификаторов, габариты, pivot, слоты материалов и дефекты сетки. Пишет JSON перед возвратом ошибки при нарушении бюджета, масштаба или целостности геометрии. |
| `fbx` / `export_fbx` | Экспортирует явную коллекцию Visual с триангуляцией, сохранением иерархии и профилем осей для Unity. Анимация включается отдельно. |
| `snapshot` | Сохраняет новую версию `.blend` с текущими правками. Активный путь исходника при вызове остаётся прежним. |
| `materials` / `write_material_library` | Собирает готовую библиотеку Blender из редактируемых рецептов `materials.json`. |

## Быстрый запуск

Подготовьте `Visual` как отдельную коллекцию в рабочей сцене и включите её в активном View Layer. Поместите в неё только части ассета, его pivot, нужные Empties и при необходимости rig. Студия, референсы и коллизии принадлежат другим коллекциям. Работайте в Metric с Unit Scale 1, Zero на земле. Для сохранения этапов используйте уникальные имена наподобие `Elf_Default_01_blockout_v003.blend`, `02_forms`, `03_detail`, `04_surface`, `05_lod`, `06_export`.

```powershell
$blender = 'C:/Program Files/Blender Foundation/Blender 5.3/blender.exe'
$tool = 'ArtSource/Tools/stylized_pipeline.py'
$asset = 'ArtSource/Blender/Characters/Elf/Elf_Default_01_blockout_v003.blend'

& $blender -b $asset --python-exit-code 1 --python $tool -- review --collection Visual --out ArtSource/Review/Elf_v003 --game --clay
& $blender -b $asset --python-exit-code 1 --python $tool -- check Visual ArtSource/Tools/elf_lod0.budget.example.json ArtSource/Review/Elf_v003/geometry.json
& $blender -b $asset --python-exit-code 1 --python $tool -- snapshot ArtSource/Blender/Characters/Elf/Elf_Default_02_forms_v001.blend
& $blender -b $asset --python-exit-code 1 --python $tool -- fbx Visual ArtSource/Export/Elf_Default.fbx
```

Пути эльфа в примере условные. Для LOD передайте отдельную коллекцию, свой верхний предел и ожидаемые размеры. Сохраняйте итоговую модель после проверок. Папка `--out` и файлы отчётов, снимков и экспорта должны быть новыми. Для повторного сравнения при одном масштабе задайте одинаковые `--span` в метрах и `--center X Y Z`. По умолчанию кадрирование берётся из калибровки или из габаритов коллекции. PNG-рендеры имеют прозрачный фон. В HTML подписаны стороны и показана легенда наложения.

## Направляющие и измерения

[Пример сцены с четырьмя направляющими тролля](../Blender/ReferenceReviews/Troll_Orthographic_Draft.blend) показывает, как размещаются кадры из одного листа. Откройте вид камеры и меняйте активную камеру сцены между Front, Back, Left и Right. Левая и правая сторона определяются относительно персонажа. Front смотрит с −Y, Left с +X, высота по Z. Пример использует черновую калибровку из [реестра](../References/REFERENCE_REVIEW.md). Для просмотра 3/4 используйте исходный лист.

```powershell
& $blender -b --factory-startup --python-exit-code 1 --python $tool -- review `
  --spec ArtSource/References/troll_guide.draft.json `
  --reference-root 'C:/Users/denis/Desktop/Референсы игры' `
  --scene-copy ArtSource/Review/Troll_Guides.blend
```

Для пакета рендеров с моделью передайте `-b <исходник.blend>`, `--collection Visual` и `--out <новая папка>`. Калибровка задаётся полями JSON.

- `source` — путь листа относительно `--reference-root`, при необходимости свой для каждого вида. `views` принимает `front`, `back`, `left`, `right`, `iso`, `top`. Количественное наложение уместно, если проекция совпадает с камерой.
- `crop` — `[x, y, width, height]` в пикселях исходного листа, отсчёт сверху слева. `anchor_px` — пиксель опоры на том же листе, `anchor_world` — соответствующая 3D-точка, по умолчанию `[0, 0, 0]`. `px_per_m` — пиксели на метр после оценки известного размера на плоскости проекции. Кадрирование задают `frame_center` и `ortho_span_m`.
- `mask` при необходимости указывает отдельный PNG той же размерности и регистрации, что у исходного листа. Белая область с чёрным фоном или непрозрачная область при `"mask_channel": "alpha"` — вручную очерченный контур целевой формы. Тени, свечение и посторонние элементы уберите из маски. Оригинальный лист остаётся доступен отдельно.
- `landmarks_px` сопоставляет точные имена Empty в Visual и координаты тех же точек на исходном листе, например `{"BeltCenter": [215, 307]}`. Для сравнения без маски будут только точки и визуальный отчёт. В карточке укажите погрешность калибровки и версию референса.

Для готовых файлов одинакового размера с общей регистрацией используйте `compare <рендер.png> <маска.png> <новая папка>`. Модель берётся из альфа-канала, маска по умолчанию из белой заливки. В наложении белый — совпадение, синий — только модель, оранжевый — только референс. IoU от 0 до 1 и ошибки точек позволяют найти расхождение. Утверждение формы требует просмотра видов и оценки участков, важных для дизайна.

## Вызов через Blender MCP

В `execute_blender_code` выполните единый блок после сохранения своей работы. Пример создаёт рабочую сцену просмотра для явно названной коллекции в активной сцене.

```python
import sys
from pathlib import Path

art = Path(r"D:\Troll vs Elf\TrollVsElves4\ArtSource")
previous_bytecode = sys.dont_write_bytecode
sys.dont_write_bytecode = True
sys.path.insert(0, str(art / "Tools"))
try:
    import stylized_pipeline as qa
finally:
    sys.path.pop(0)
    sys.dont_write_bytecode = previous_bytecode

collection = qa.asset_collection("Visual")
scene, cameras, guides = qa.create_review(collection, clay=True, game=True)
# bpy.context.window.scene = scene  # для работы в подготовленной сцене
# qa.render_review(scene, cameras, guides, art / "Review" / "Asset_v003")
```

Чтобы временно создать дополнительные камеры, используйте новое имя `name=` или удалите созданную сцену через `qa.clear_review(scene)` после переключения в исходную. Коллекция Visual связана с исходной сценой. Правки её объектов видны в обеих сценах. Пакетный запуск удобен для долгих рендеров, пока открыт рабочий Blender.

## Материалы и экспорт в Unity

[TVE_Stylized.blend](../Blender/Materials/TVE_Stylized.blend) содержит 15 материалов, помеченных как Assets, включая камень, дерево, железо, золото, ткани, кожу, кость, листву, лёд, магию и фонарь. Добавьте папку `ArtSource/Blender/Materials` к Asset Libraries в Blender или выполните **File → Append → Material**. Для пересборки в новый файл выполните `materials <путь.blend>` в чистом Blender. Это библиотека базовых PBR-поверхностей. Художественные градиенты, фактуры и карты создаются на материальном этапе конкретного ассета.

1. Проверьте JSON геометрии и разберите предупреждения. Треугольники считаются в Blender по оценённой сетке активного View Layer. UV-перекрытия, самопересечения, скиннинг, расход видеопамяти и фактические draw calls проверяются отдельно. Преднамеренные открытые меши перечислите в `open_meshes`.
2. Импортируйте FBX в тестовую сцену VS01 или отдельное место для проверки. Профиль проверен на Unity 6000.6.10f1 с **Scale Factor = 1**, включённым **Convert Units** и выключенным **Bake Axis Conversion**. Разместите импортированный объект под контейнером Visual с единичным масштабом и нулевым поворотом. Сохраните локальный поворот импортированного объекта, поскольку Unity хранит в нём часть преобразования осей. Проверьте высоту в метрах, ориентацию +Z, pivot и normal/tangent на фасках. Для анимированных моделей просмотрите сетку в позах, деформирующие кости, клипы, сокеты, blend shapes при их наличии и Root Motion по ADD. [Настройки импорта модели](https://docs.unity.com/en-us/engine/6000.0/manual/assets-and-media/asset-types/models/importing/fbximporter-model) · [Параметры Blender FBX](https://docs.blender.org/api/dev/bpy.ops.export_scene.html)
3. Привяжите URP/Lit и отдельные карты. Учитывайте начальное преобразование `Smoothness = 1 − Roughness`, Metallic, Emission в HDR с проверкой на игровом освещении. Назначьте материалы слотов. FBX передаёт геометрию и имена материалов, настройки URP проверяются отдельно. [Справочник URP/Lit](https://docs.unity.com/en-us/engine/6000.0/manual/materials-and-shaders/built-in/shaders-in-universalrp/reference/lit-shader)
4. Проверьте LOD0/1/2, независимые Collision и Visual, переключение LOD и читаемость в VS01 на ближнем, стандартном и дальнем зумах. Сдайте кадры и список выполненных проверок. Для основных моделей применяйте бюджеты ADD и профилирование в целевой WebGL-сборке.

## Слой троп и декора VS04

`map_detail_art.py` собирает отдельную библиотеку `.blend` и FBX через Blender MCP. `VS04DetailBake.cs` и `VS04DetailMask.cs` — инструменты для проверочной копии Unity. Поместите их в её папку `Assets/_Game/Editor`, FBX — в `Assets/_Game/Art/Environment/DetailLayer`, а исходную маску из базовой сборки `MapArtReviewBuilder.Build` — рядом с папкой проекта Unity под именем `VS04_Mask_Baseline.png`. Вызовите `Vs01.VS04DetailBake.Build` в этой копии. Инструмент сохранит художественный префаб, маску троп, экземпляры префаба в обеих сценах и кадры осмотра. Готовую карту открывайте через **Tools → Troll vs Elves → Open Map Art Review**. После пересборки базовой сцены запеките этот слой повторно.

`map_river_art.py` экспортирует модели переправ, берегов, кувшинок и декора плато в `ArtSource/Blender/Environment/RiverLayer`. Для пересборки положите FBX в `Assets/_Game/Art/Environment/RiverLayer` проверочной копии и добавьте `VS04RiverBake.cs` рядом с двумя редакторскими инструментами выше. Запустите `Vs01.VS04RiverBake.Build` после сборки предыдущего слоя. Он сохраняет дополнительный префаб в обеих сценах и камеры `12–14` в `MapArtReview`. Трава на террасах получает маску по занятым клеткам в `GameMap` через компонент `RiverAndTerraceArt`.

`map_troll_camp.py` создаёт библиотеку хижины и рынка с шестью мешами LOD и студийными ракурсами. Экспортированный `VS04_Troll_Camp.fbx` лежит в `ArtSource/Blender/Environment/TrollCamp`. Для обновления в проверочной копии поместите его в `Assets/_Game/Art/Environment/TrollCamp`, добавьте `VS04TrollCampBake.cs` в `Assets/_Game/Editor` и вызовите `Vs01.VS04TrollCampBake.Build` после сборки предыдущих слоёв. Инструмент обновляет модели в `MapEnvironmentKit`, пересобирает основу `MapArtReview`, перерисовывает маску у лагеря, сверяет прилавки и проход и сохраняет камеры `15–19`.

`map_flame_approach.py` создаёт шесть моделей костра, факела, жаровни и камней для подъёмов с тремя LOD. Поместите FBX в `Assets/_Game/Art/Environment/FireAndApproaches` проверочной копии, добавьте `VS04FireRampBake.cs` рядом с `VS04TrollCampBake.cs` и вызовите `Vs01.VS04FireRampBake.Build`. Инструмент подключит геометрию, материал пламени и обновит `MapArtReview` с камерами `20–23`.
