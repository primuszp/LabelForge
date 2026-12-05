# 3a. fázis – Tartalékfájl, képszintű címke, forgatott doboz

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A LabelForge kezeljen képszintű osztályozást és forgatott dobozt (OBB) minden munkaterületen. Ha a mappa formátuma nem tudja tárolni a típust, a kép mellé LabelMe JSON tartalékfájl kerül.

**Architecture:**
- Az `IAnnotationStorePlugin` kap egy képességjelzőt: `CanStore(ImageDocument)`.
- Egy Persistence-beli `FallbackSidecar` írja, olvassa és törli a tartalékfájlt. A `MainViewModel` a két meglévő csomópontban hívja: `LoadDocumentAsync` és `SaveDocumentAsync`.
- A képszintű címkék az `ImageDocument.Tags` listában élnek.
- Az OBB új Core alakzat: `RotatedRectangleShape`. A geometriája (mozgatás, átméretezés, forgatás) Core-ban van és ott tesztelt; a vászon csak hívja.

**Tech Stack:** WPF .NET 10, CommunityToolkit.Mvvm, xUnit.

**Spec:** `docs/superpowers/specs/2026-12-05-modern-labeling-workflow-design.md` (3. fázis).

**Hatókör:** a 3. fázis első fele: 1. képszintű osztályozás, 2. OBB, és a tartalékfájl. A kulcspont/csontváz és az ecsetes maszk a 3b tervbe kerül. *(saját döntés: a 3. fázis öt független részből áll; így ez a terv is működő appal zárul, és nem nő túl.)*

## Global Constraints

- „Minden új típus: Core modell + vászon eszköz + legalább egy formátum oda-vissza + exportálók frissítése + teszt.”
- Tartalékfájl: „a kép mellé LabelMe JSON tartalékfájl kerül, amely a teljes dokumentumot tartalmazza; betöltéskor ez elsőbbséget kap az eredeti formátummal szemben, és az eredeti formátum a saját részét változatlanul írja tovább. A felület jelzi, hogy a képhez tartalékfájl tartozik.”
- Anti-cél: a meglévő fájlformátumok (LabelMe JSON, HAWKwood maszk, COCO) nem törhetnek meg, és nem írhatók át csendben.
- Képszintű címke billentyűje: Shift+1–9. Tárolás: LabelMe `flags`, COCO-ban attribútum, YOLO-classification mappaexport.
- OBB export: YOLO-OBB, COCO-ban poligonként.
- Új UI-szöveg mindkét nyelvi fájlba kerül (`Strings.hu.xaml`, `Strings.en.xaml`).
- A commitokban nincs Co-Authored-By sor.
- Build/teszt: `cd C:/Users/primuszpeter/AppData/Local/Temp/claude/s/433981838844/scratchpad && dotnet test D:/Repositories/Primusz/LabelForge/LabelForge.slnx`.

## Rögzített döntések *(saját döntés)*

- **Tartalékfájl neve:** `<kép neve>.labelforge.json`, nem `<kép>.json`. Így egy YOLO- vagy HAWKwood-mappa nem látszik LabelMe-mappának a formátumfelismerőnek, és nem ütközik egy valódi LabelMe-mellékfájllal.
- **Elavult tartalékfájl:** ha a dokumentumot a formátum már teljesen tudja tárolni (pl. a felhasználó törölte az OBB-t), a mentés törli a tartalékfájlt. Különben a következő betöltéskor visszahozná a törölt elemet.
- **Képességek:**
  - LabelMe: mindent tud.
  - YOLO: csak téglalapot és poligont, képszintű címkét nem. Ezzel a 2. fázis veszteséges ellipszis/pont/vonal mentése is tartalékfájlba kerül.
  - HAWKwood: a saját `extra` tárolója minden alakzatot visz, képszintű címkét nem.
  - COCO adathalmaz: képszintű címkét igen (attribútumként), OBB-t nem.
- **YOLO-mappa OBB-vel:** a YOLO-fájlba a négy sarok poligon-sorként kerül (8 szám, ami azonos a YOLO-OBB sorral). A típust a tartalékfájl őrzi meg.
- **Szögegység:** fok, az óramutató járásával egyezően (a kép y tengelye lefelé mutat), (−180, 180] tartományra normálva.
- **Billentyű:** OBB eszköz: `T`.

## Review Focus

1. **Elavult tartalékfájl:** a tartalékfájlt igénylő elem törlése után a mentés eltávolítja a fájlt, és újranyitáskor nem jön vissza (→ 1. feladat teszt).
2. **Formátumfelismerés:** egy YOLO-mappa, amelyben tartalékfájlok vannak, továbbra is csak YOLO-ként ismerhető fel, LabelMe-ként nem (→ 1. feladat teszt).
3. **Idegen LabelMe `flags`:** más eszközből jövő `false` vagy nem logikai értékű flag nem lesz képszintű címke, és a meglévő elem-flagek (occluded stb.) nem keverednek a képcímkékkel (→ 3. feladat teszt).
4. **OBB átméretezése az ellentétes sarkon túl, vagy negatív húzással:** a méret nem lesz negatív, a szög normált marad (→ 5. feladat teszt).
5. **Shift+szám szövegmezőben:** gépelés közben nem kapcsol címkét (a `OnPreviewKeyDown` korai kilépése fedi; kézi ellenőrzés, 4. feladat).

---

### Task 1: Képességjelző és tartalékfájl (Persistence)

**Files:**
- Modify: `src/LabelForge.Persistence/IAnnotationStorePlugin.cs`, `YoloAnnotationStore.cs`, `HawkwoodAnnotationStore.cs`, `CocoDatasetStore.cs`
- Create: `src/LabelForge.Persistence/FallbackSidecar.cs`
- Test: `tests/LabelForge.Persistence.Tests/FallbackSidecarTests.cs`, a meglévő `FolderFormatDetectorTests.cs`

**Interfaces:**
- Produces:
  - `bool IAnnotationStorePlugin.CanStore(ImageDocument document) => true;` (alapértelmezett interfész-metódus). Felülírja: YOLO (csak `RectangleShape`/`PolygonShape`, és `document.Tags.Count == 0`), HAWKwood (`Tags.Count == 0`), COCO (nincs `RotatedRectangleShape`). A `Tags` a 3. feladatban jön; addig a feltétel nélküle írandó, majd ott kiegészül.
  - `static class FallbackSidecar`:
    - `string PathFor(string imagePath)`: `<dir>/<name>.labelforge.json`
    - `bool Exists(string imagePath)`
    - `Task<ImageDocument?> TryLoadAsync(string imagePath, CancellationToken ct = default)`: null, ha nincs fájl. Az `Image.FilePath` a kép útja. Az `AnnotationFilePath`-ot nem állítja.
    - `Task<bool> SyncAsync(ImageDocument document, IAnnotationStorePlugin? store, CancellationToken ct = default)`: ha `store` nem null és `!store.CanStore(document)`, akkor megírja a teljes dokumentumot a `LabelMeAnnotationStore`-ral, és true-t ad. Különben törli a fájlt, ha van, és false-t ad. A dokumentum `AnnotationFilePath` és `IsDirty` értéke nem változik (a LabelMe-tároló mindkettőt átírja: mentés előtt jegyezd meg, utána állítsd vissza).

- [ ] **Step 1: Failing tests** (`FallbackSidecarTests`; a dokumentumot kézzel építsd fel, a `store` legyen egy `YoloAnnotationStore`):
  - `Sync_StoreCannotHold_WritesFullDocument`: egy `EllipseShape` → `SyncAsync` true; `TryLoadAsync` visszaadja az ellipszist poligonként (a LabelMe-tároló ellipszist poligonként ír), azonos címkével.
  - `Sync_StoreCanHoldAgain_DeletesStaleFile`: első szinkron ellipszissel, majd az ellipszist téglalapra cseréled → `SyncAsync` false, és `Exists` false.
  - `Sync_KeepsAnnotationFilePathAndDirtyFlag`: előtte `AnnotationFilePath = "x.txt"`, `IsDirty = true` → utána ugyanez.
  - `Sync_NullStore_NeverWrites`: `store` null → false, nincs fájl.
  - `FolderFormatDetectorTests.Detect_YoloWithFallbackFiles_IsOnlyYolo`: `images/a.jpg`, `labels/a.txt`, `images/a.labelforge.json` benne `"shapes"` → `["yolo"]`.
- [ ] **Step 2: Futtasd** → FAIL (`FallbackSidecar` nem létezik).
- [ ] **Step 3: Valósítsd meg** a fenti interfészeket. A YOLO `FormatLine` veszteséges ágának `shortcut:` megjegyzését cseréld egy sorra: a nem tárolható típus a tartalékfájlba kerül.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: store capability flag and LabelMe fallback sidecar`

### Task 2: Tartalékfájl bekötése az appba

**Files:**
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs`, `DatasetViewModel.cs`, `MainWindow.xaml` (állapotsor), `Strings.hu.xaml`, `Strings.en.xaml`
- Test: `tests/LabelForge.App.Tests/DatasetViewModelTests.cs`

**Interfaces:**
- Consumes: `FallbackSidecar` (1. feladat).
- Produces: `MainViewModel.HasFallbackFile` (bool, megfigyelhető).

- [ ] **Step 1: Failing test** `DatasetProgressTests.LoadFolder_FallbackOnlyImage_CountsAsLabeled`: a `0.png` mellé `0.labelforge.json` → `Images[0].HasAnnotations` true.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - `DatasetViewModel`: a mellékfájl-vizsgálat (`HasAnnotationSidecar`) és a pluginos betöltés (`LoadFolderAsync` HasAnnotations-hívása) `|| FallbackSidecar.Exists(path)`-szal bővül.
  - `MainViewModel.LoadDocumentAsync`: legelöl `FallbackSidecar.TryLoadAsync`. Ha talál, azt adja vissza azzal a pluginnal, amit enélkül választana (`activeImportPlugin`, a LabelMe vagy a HAWKwood ág logikája szerint). Így a mentés továbbra is az eredeti formátumba ír.
  - `MainViewModel.SaveDocumentAsync`: a meglévő mentés után `await FallbackSidecar.SyncAsync(doc, plugin)`; az eredményt a UI szálon a `HasFallbackFile`-ba írja, ha `doc` a jelenlegi dokumentum.
  - `ShowDocument`: `HasFallbackFile = FallbackSidecar.Exists(imagePath)`.
  - Állapotsor: kis címke `Status.Fallback` („Tartalékfájl” / „Fallback file”), tooltip `Status.FallbackTip` („A formátum nem tud mindent tárolni; a teljes címkézés a .labelforge.json fájlban van.” / „The format cannot hold everything; the full labelling is in the .labelforge.json file.”). Csak `HasFallbackFile` esetén látszik.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Kézi ellenőrzés: YOLO-mappán rajzolj ellipszist, és lépj tovább. Megjelenik a `.labelforge.json` és a jelző. Ha törlöd az ellipszist és továbblépsz, a fájl eltűnik.
- [ ] **Step 5: Commit** `feat: load and save the fallback sidecar, show it in the status bar`

### Task 3: Képszintű címke – modell és tárolás

**Files:**
- Modify: `src/LabelForge.Core/Annotations.cs`, `src/LabelForge.Persistence/LabelMeAnnotationStore.cs`, `CocoDatasetStore.cs`, és a `CanStore` felülírások (1. feladat)
- Test: `tests/LabelForge.Core.Tests/AnnotationTests.cs`, `tests/LabelForge.Persistence.Tests/LabelMeAnnotationStoreTests.cs`, `CocoDatasetStoreTests.cs`

**Interfaces:**
- Produces:
  - `ImageDocument.Tags`: `ObservableCollection<string>`, sorrendtartó, kis- és nagybetűre érzéketlenül egyedi.
  - `void ImageDocument.ToggleTag(string tag)`: ha megvan (OrdinalIgnoreCase), kiveszi, különben a végére teszi.
- [ ] **Step 1: Failing tests:**
  - `AnnotationTests.ToggleTag_AddsThenRemoves_CaseInsensitive`: `ToggleTag("Night")` → `["Night"]`; `ToggleTag("night")` → üres.
  - `LabelMeAnnotationStoreTests.Tags_RoundTripAsTrueFlags`: Tags `["night","rain"]` mentése után a JSON `flags` objektuma `{"night":true,"rain":true}`, és visszatöltve a Tags ugyanez.
  - `LabelMeAnnotationStoreTests.Flags_FalseOrNonBool_AreNotTags`: kézzel írt JSON, benne `"flags":{"a":true,"b":false,"c":"x"}` → Tags `["a"]`.
  - `CocoDatasetStoreTests.Tags_RoundTripAsImageAttribute`: a meglévő tesztek mintáján nyitott adathalmazon az egyik kép Tags `["night"]` → `SaveAsync`, `FlushAsync`, újranyitás → `["night"]`.
  - `YoloAnnotationStoreTests.CanStore_DocumentWithTags_IsFalse`.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - LabelMe: a dokumentumszintű `Flags` = `{tag: true}` (ma mindig üres szótár). Betöltéskor csak a `JsonValueKind.True` értékű kulcsok lesznek Tags.
  - COCO: a kép `attributes` objektumában `image_tags` kulcs, `;`-vel összefűzve (a `MergeAttributes` mintáján). Betöltéskor `;` mentén bontva, üres elemek nélkül.
  - YOLO és HAWKwood `CanStore`: `Tags.Count == 0` feltétel.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: image-level tags in the model, LabelMe flags and COCO attributes`

### Task 4: Képszintű címke – billentyű, megjelenítés, YOLO-classification export

**Files:**
- Modify: `src/LabelForge.App/MainWindow.xaml.cs` (`OnPreviewKeyDown`), `MainWindow.xaml` (címkecsíkok a vászon bal felső sarkában), `MainViewModel.cs`, `Dialogs/ExportDialog.xaml(.cs)`, nyelvi fájlok
- Create: `src/LabelForge.Persistence/YoloClassificationExporter.cs`
- Test: `tests/LabelForge.Persistence.Tests/YoloClassificationExporterTests.cs`

**Interfaces:**
- Consumes: `ImageDocument.Tags`, `ToggleTag` (3. feladat).
- Produces:
  - `bool MainViewModel.ToggleImageTag(int hotKey)`: a `Labels` osztály `hotKey` gyorsbillentyűjével. False, ha nincs ilyen osztály. Siker esetén `Document.IsDirty = true` és `UpdateTitle()`.
  - `sealed class YoloClassificationExporter` ezzel a metódussal: `Task<int> ExportAsync(IEnumerable<ImageDocument> documents, string outputFolder, CancellationToken ct = default)`. Minden kép minden címkéjéhez átmásolja a képet ide: `<out>/<tag>/<fájlnév>`. A visszatérési érték a másolatok száma. A címke nélküli képeket kihagyja. A mappanévben tiltott karaktert `_`-re cseréli.
- [ ] **Step 1: Failing tests:**
  - `Export_CopiesImageIntoEachTagFolder`: egy kép `["cat","indoor"]` címkékkel → mindkét mappában ott a fájl, a visszatérési érték 2.
  - `Export_UntaggedImage_IsSkipped` → 0, nincs mappa.
  - `Export_InvalidCharsInTag_AreReplaced`: a `a/b` címke `a_b` mappát ad.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - Az exportálót.
  - `OnPreviewKeyDown`: `Keyboard.Modifiers == Shift` és `D1`–`D9` esetén `vm.ToggleImageTag(n)`, és `e.Handled` az eredmény szerint. A Shift+D mintáját kövesd, a meglévő TextBoxBase/picker korai kilépés után.
  - A vászon fölött `ItemsControl` a `Document.Tags`-re, kis lekerekített csíkokkal. Nem kattintható; levenni ugyanazzal a billentyűvel lehet.
  - ExportDialog: új rádiógomb `Export.YoloCls` („YOLO osztályozás (mappák)” / „YOLO classification (folders)”).
  - A `Shortcut`/súgó szövegben, ha van ilyen, Shift+1–9 = „Képcímke ki/be” / „Toggle image tag”.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Kézi ellenőrzés: Shift+1 megjelenik és eltűnik, a cím csillagot kap, és mentés után a LabelMe JSON `flags` mezőjében ott van. A keresőmezőben a Shift+1 `!` jelet ír.
- [ ] **Step 5: Commit** `feat: toggle image tags with Shift+1-9, show them, export YOLO classification folders`

### Task 5: `RotatedRectangleShape` – modell és geometria (Core)

**Files:**
- Modify: `src/LabelForge.Core/Annotations.cs` (enum + alakzat), `AnnotationGeometry.cs` (`Contains`, `Move`)
- Test: `tests/LabelForge.Core.Tests/RotatedRectangleTests.cs`

**Interfaces:**
- Produces:
  - `AnnotationShapeKind.RotatedRectangle`.
  - `sealed class RotatedRectangleShape : AnnotationShape`:
    - tulajdonságok: `CenterX`, `CenterY`, `Width`, `Height`, `Angle` (fok)
    - `Points`: a 4 sarok, óramutató szerint, a bal-felsőtől indulva (0° esetén `(cx−w/2, cy−h/2)`)
    - `static RotatedRectangleShape FromCorners(IReadOnlyList<Point2D> corners)`: a szöget a 0→1 él adja, a szélességet ennek hossza, a magasságot az 1→2 él hossza.
    - `void ResizeFromCorner(int corner, Point2D point)`: az ellentétes sarok helyben marad, a szög nem változik. Ha a húzás átfordítaná, a méret abszolút érték lesz, és a sarkok újrarendeződnek; minimális méret 1 px.
    - `void RotateTowards(Point2D point)`: a szög a középpontból a pontba mutató irány + 90° (a forgató fogópont a felső él közepe fölött van), normálva.
    - `Point2D RotateHandle(double distance)`: a felső él közepe fölött `distance` távolságra levő pont.
  - `AnnotationGeometry.Contains` az OBB-re: pont a sarkok poligonjában, vagy toleranciányira a szélétől. `Move`: a középpont eltolása.
- [ ] **Step 1: Failing tests** (`RotatedRectangleTests`, ±1e-6 pontossággal):
  - `Points_ZeroAngle_MatchAxisAlignedBox`: c=(10,10), 4×2 → `(8,9),(12,9),(12,11),(8,11)`.
  - `Points_Ninety_RotatesClockwise`: c=(0,0), 4×2, 90° → első sarok `(1,-2)`.
  - `FromCorners_RoundTripsPoints`: egy 30°-os alakzat `Points`-ából `FromCorners` → ugyanaz a cx, cy, w, h, szög.
  - `ResizeFromCorner_KeepsOppositeCornerAndAngle`: 30°-nál a 2-es sarkot húzod → a 0-s sarok és a szög változatlan.
  - `ResizeFromCorner_PastOpposite_NoNegativeSize`: a 2-es sarkot a 0-s sarkon túlra húzod → `Width > 0`, `Height > 0`.
  - `RotateTowards_PointStraightRight_Is90`: c=(0,0), pont (10,0) → 90; pont (0,−10) → 0; pont (−10,0) → −90.
  - `Contains_InsideRotated_True_OutsideCorner_False`: 45°-os 10×10 négyzetnél a (0,0) középpont benne van; a forgatás előtti sarok (−5,−5) `tolerance: 1` mellett kívül esik (az alapértelmezett 6 px-es tolerancia már elérné).
  - `Move_ShiftsCenter`.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg** a fentieket. Számolj helyi koordinátákban: forgasd vissza a pontot −szöggel a középpont körül, ott dolgozz tengelyirányú dobozzal, majd forgasd vissza.
- [ ] **Step 4: Futtasd** → PASS.
- [ ] **Step 5: Commit** `feat: rotated rectangle shape with resize and rotate geometry`

### Task 6: OBB tárolás és export

**Files:**
- Modify: `src/LabelForge.Persistence/LabelMeAnnotationStore.cs`, `CocoAnnotationExporter.cs`, `CocoDatasetStore.cs` (`BuildSegmentation`, `CanStore`), `YoloAnnotationStore.cs` (`FormatLine`), `YoloAnnotationExporter.cs`, `src/LabelForge.App/ViewModels/MainViewModel.cs` (`CloneAnnotation`), `Dialogs/ExportDialog.xaml(.cs)`, nyelvi fájlok
- Create: `src/LabelForge.Persistence/YoloObbAnnotationExporter.cs`
- Test: `LabelMeAnnotationStoreTests.cs`, `YoloAnnotationStoreTests.cs`, `YoloAnnotationExporterTests.cs`, új `YoloObbAnnotationExporterTests.cs`

**Interfaces:**
- Consumes: `RotatedRectangleShape` (5. feladat), `FromCorners`.
- Produces:
  - LabelMe `shape_type: "rotation"`: `points` = a 4 sarok, plusz `direction` (fok). Ez az X-AnyLabeling-kompatibilis írásmód.
  - `YoloObbAnnotationExporter : IAnnotationExporter`: soronként `class x1 y1 … x4 y4` normálva, invariáns kultúrával, 6 tizedessel. Az OBB a sarkait, a téglalap a 4 sarkát adja; minden más alakzat kimarad.
- [ ] **Step 1: Failing tests:**
  - `LabelMe: Rotation_RoundTrips`: 30°-os OBB mentése és visszatöltése → `RotatedRectangleShape` azonos geometriával (±1e-6).
  - `LabelMe: Rotation_WithoutDirection_UsesCorners`: kézzel írt `"rotation"` shape `direction` nélkül → a szög a sarkokból jön.
  - `YoloStore: Save_Obb_WritesCornersAsPolygonLine` (8 normált szám), és `CanStore` false.
  - `YoloExporter: Obb_ExportsAsBoundingBoxOfCorners` (a detect exportban).
  - `YoloObb: Export_RectangleAndObb_WritesEightCoords`, `Export_Polygon_IsSkipped`.
  - `CocoAnnotationExporter`: az OBB szegmentációja a 4 sarok, a bbox a sarkok befoglalója.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - Az ExportDialogban új rádiógomb: `Export.YoloObb` („YOLO OBB” mindkét nyelven).
  - A `MainViewModel.CloneAnnotation` és a vászon `CloneShape` metódusa másolja az OBB-t (a vászoné a 7. feladatban, de ha a fordítás itt megkívánja, már most).
  - A `CocoDatasetStore.BuildSegmentation` OBB-nél a sarkokból ír poligont.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: rotated boxes in LabelMe, COCO and YOLO, YOLO-OBB export`

### Task 7: OBB eszköz a vásznon

**Files:**
- Modify: `src/LabelForge.Tools/AnnotationTool.cs`, `AnnotationCanvas.cs`, `src/LabelForge.App/MainWindow.xaml` (eszköztár-gomb + menüpont), `MainViewModel.HandleShortcut` (`T`), nyelvi fájlok (`Tool.RotatedRectangle`: „Forgatott doboz” / „Rotated box”)

**Interfaces:**
- Consumes: `RotatedRectangleShape` geometriája (5. feladat).
- Produces: `AnnotationTool.RotatedRectangle`.

- [ ] **Step 1: Valósítsd meg** (a vászonnak nincs tesztkörnyezete; a geometria az 5. feladatban tesztelt):
  - **Rajzolás:** húzásra 0°-os OBB, a téglalap eszköz mintájára (`UpdateBoxShape`, `CompleteDrawing`, ragadós eszköz, `AnnotationCreated`).
  - **Megjelenítés:** `DrawPolyline` a sarkokkal, zárva, kitöltéssel.
  - **Fogópontok:** 4 sarok (`HandleKind.Vertex` → `ResizeFromCorner`) és 1 forgató (`HandleKind.Rotate`, új, a `RotateHandle(24 / zoom)` helyén, vékony vonallal a felső él közepéhez kötve) → `RotateTowards`.
  - **Billentyűk:** Shift-tel húzva a forgatás 15°-os lépésekben ugrik. A billentyűs mozgatás (nyilak) és a duplikálás a meglévő `Move`/`Clone` útján megy.
  - **Visszavonás:** a fogó húzása előtt `SaveUndoState`, a meglévő fogópont-húzás mintájára.
- [ ] **Step 2: Build és az összes teszt → PASS.** Kézi ellenőrzés:
  - `T`, húzás → doboz; a forgató fogóval forog, Shift-tel lépcsőzve.
  - A sarokkal átméretezve az ellentétes sarok helyben marad.
  - Ctrl+Z visszaállítja.
  - Mentés után újranyitva ugyanott van: LabelMe-mappában közvetlenül, YOLO-mappában a tartalékfájlból.
- [ ] **Step 3: Commit** `feat: rotated box tool with rotate handle`
