# 3b. fázis – Kulcspontok/csontváz és ecsetes maszk

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A LabelForge kezeljen osztályonként definiált kulcspontokat csontvázzal, és legyen ecset/radír eszköze, amelynek vonása poligonná alakul.

**Architecture:**
- **Kulcspontok:** új Core alakzat, a `KeypointsShape`. Önleíró: a pontok mellett a saját pontneveit és éleit is hordozza. Így a mentés, a rajzolás és az export nem függ az osztálybeállítástól.
- **Osztálysémák:** a séma (nevek és élek) az osztályon él szövegként. Új alakzat ebből készül. A vászon a meglévő `LabelStyleProvider` → `LabelVisualStyle` úton kapja meg.
- **Ecset:** nem hoz új alakzatot. Egy Core-beli `PolygonBrush` a vonást a Clipper2 könyvtárral sokszöggé vastagítja, majd uniót vagy különbséget képez a kijelölt poligonnal. A vászon csak hívja.
- **Tárolás:** a kulcspont oda-vissza a LabelMe-ben megy. Minden más mappa a 3a tartalékfájlját használja a `CanStore` jelzőn át.

**Tech Stack:** WPF .NET 10, CommunityToolkit.Mvvm, xUnit, új függőség: `Clipper2` NuGet (MIT, Angus Johnson), csak a `LabelForge.Core`-ban.

**Spec:** `docs/superpowers/specs/2026-12-05-modern-labeling-workflow-design.md` (3. fázis, 3–4. pont). Előzmény: `docs/superpowers/plans/2026-12-05-label-types-a.md` (tartalékfájl, `CanStore`).

## Global Constraints

- „Minden új típus: Core modell + vászon eszköz + legalább egy formátum oda-vissza + exportálók frissítése + teszt.”
- Kulcspontok: „osztályonként definiált pontlista és élek; rajzolás pontonként sorban, láthatósági jelző. Export: COCO keypoints, YOLO-pose.”
- Ecset: „ecset/radír eszköz, amelynek vonása **poligonná alakul** (hozzáad a kijelölt poligonhoz / kivon belőle); nincs új raszteres alakzat a modellben. Finom pixelrészletek elsimulhatnak – ez elfogadott.”
- Ha a formátum nem tudja tárolni a típust, a 3a tartalékfájlja viszi (`FallbackSidecar` + `CanStore`).
- Anti-cél: a meglévő fájlformátumok (LabelMe JSON, HAWKwood maszk, COCO) nem törhetnek meg, és nem írhatók át csendben.
- Új UI-szöveg mindkét nyelvi fájlba kerül (`Strings.hu.xaml`, `Strings.en.xaml`, a `Workspace.Missing` sor után).
- A commitokban nincs Co-Authored-By sor.
- Build/teszt: `cd C:/Users/primuszpeter/AppData/Local/Temp/claude/s/433981838844/scratchpad && dotnet test D:/Repositories/Primusz/LabelForge/LabelForge.slnx`.

## Rögzített döntések *(saját döntés)*

- **Láthatóság:** a COCO értékei. 0 = nincs jelölve, 1 = takart, 2 = látható. A nem jelölt pont helye (0, 0), és nem rajzolódik ki.
- **Séma szövegként:**
  - Pontnevek vesszővel elválasztva: `nose, left_eye, right_eye`.
  - Élek 1-től számozva, ahogy a felület mutatja: `1-2, 1-3`. A modellben 0-tól számozódnak.
  - A hibás vagy tartományon kívüli élt a beolvasás eldobja.
  - Az üres névlista azt jelenti: az osztálynak nincs sémája.
- **Önleíró alakzat:** a `KeypointsShape` a létrehozáskori nevekkel és élekkel él tovább. Ha később módosul a séma, a meglévő alakzat nem változik.
- **Billentyűk** (szabadok voltak):
  - Kulcspont eszköz: `K`.
  - Ecset: `M`.
  - Radír: `Shift+M`. A `B` foglalt (szabadkézi poligon), az `E` is foglalt (kör).
  - Kulcspont rajzolás közben: kattintás = látható, Ctrl+kattintás = takart, `N` = kihagyja a soron következő pontot, Backspace = visszalép egyet, Enter = kész (a maradék nem jelölt), Esc = elvet.
  - Ecsetméret: Shift+görgő, mert magyar billentyűzeten nincs `[`/`]`. Az `ImageViewport` Shift lenyomásakor nem zoomol.
- **Ecsetméret:** sugár képpontban. Alapérték 10, tartomány 1–500, görgőlépésenként ×1,15.
- **Ecset célja:**
  - Ha pontosan egy `PolygonShape` van kijelölve, és a vonás összeér vele, a vonás hozzáadódik.
  - Minden más esetben (nincs kijelölés, más alakzat van kijelölve, vagy a vonás nem ér hozzá) a vonásból új poligon lesz a `CurrentLabel` osztállyal, és ez lesz kijelölve.
  - A radírhoz pontosan egy kijelölt poligon kell, különben csak tipp jelenik meg.
- **Szétvágás és lyuk:**
  - Ha a radír kettévág egy poligont, mindkét darab külön annotáció lesz azonos címkével, színnel és attribútumokkal. A legnagyobb darab marad az eredeti annotációban.
  - Ha a radír mindent eltávolít, az annotáció törlődik.
  - A lyukakat a modell nem tudja ábrázolni, ezért elhagyjuk őket. *(A spec elfogadja a részletvesztést.)*
- **Egyszerűsítés:** a kapott sokszög Clipper2 `SimplifyPaths` hívást kap 0,5 képpontos tűréssel, hogy ne nőjön meg a csúcsok száma.
- **Exportok:**
  - YOLO detect/seg és VOC: kihagyja a `KeypointsShape`-et, mert nincs doboza.
  - COCO export: a kulcspontos annotáció doboza a jelölt pontok befoglalója.
  - YOLO-pose export: csak `KeypointsShape`-et ír. A doboz a jelölt pontok befoglalója. `data.yaml`/`kpt_shape` fájlt nem ír, ugyanúgy, mint a meglévő YOLO-exportok.
- **COCO adathalmaz (helyben mentés):** a `CanStore` false, ha van `KeypointsShape`, ezért ezek tartalékfájlba kerülnek. A meglévő COCO-annotációk `keypoints` mezőjét a `JsonExtensionData` ma is megőrzi.

## Review Focus

1. **Radír kettévág:** egy sáv kivágása egy téglalap alakú poligon közepéből két darabot ad, és mindkettő megmarad annotációként (→ 6. feladat teszt).
2. **A séma változik az alakzat után:** egy 3 pontos alakzat, miközben az osztály sémája már 5 pontos. A LabelMe-mentés, a COCO-export és a YOLO-pose export a saját 3 pontját írja, nem keveri a kettőt (→ 1. és 3. feladat teszt).
3. **Régi osztálybeállítás:** a kulcspontmezők nélküli `label-classes.json` és projektfájl hibátlanul betöltődik, és a séma üres marad (→ 4. feladat teszt).
4. **Kulcspont nem LabelMe-mappában:** YOLO, HAWKwood (HAWKwood-címkével) és COCO-adathalmaz esetén a `CanStore` false, így a tartalékfájl viszi (→ 2. feladat teszt).
5. **Gyűrű festése:** a lyukat elhagyjuk, a külső körvonal megmarad, és nem lesz belőle két annotáció (→ 6. feladat teszt).

---

### Task 1: Kulcspont modell (Core)

**Files:**
- Modify: `src/LabelForge.Core/Annotations.cs`, `src/LabelForge.Core/AnnotationGeometry.cs`
- Test: `tests/LabelForge.Core.Tests/KeypointsTests.cs` (új)

**Interfaces:**
- Produces:
  - `AnnotationShapeKind.Keypoints` új értéke.
  - `enum KeypointVisibility { Unlabeled = 0, Occluded = 1, Visible = 2 }`.
  - `readonly record struct Keypoint(Point2D Point, KeypointVisibility Visibility)`.
  - `sealed record KeypointSchema(IReadOnlyList<string> Names, IReadOnlyList<(int From, int To)> Edges)` és `static KeypointSchema? Parse(string? names, string? edges)`:
    - A nevek vesszőnként trimmelve, üres elemek nélkül. Ha egy sem marad, null.
    - Az élek `a-b` párok vesszővel elválasztva, 1-től számozva. 0-tól számozva tárolódnak. A hibás, önmagába mutató vagy tartományon kívüli pár kimarad.
  - `sealed class KeypointsShape : AnnotationShape`:
    - `List<string> Names`, `List<(int From, int To)> Edges`, `ObservableCollection<Keypoint> Keypoints`.
    - `Kind => Keypoints`.
    - `Points` = csak a nem `Unlabeled` pontok helyei.
    - `static KeypointsShape Create(KeypointSchema schema)`: minden pont `Unlabeled` a (0, 0) helyen.
    - `int NextUnlabeled` (−1, ha nincs).
    - `KeypointsShape Clone()`.
  - `AnnotationGeometry.Move` csak a jelölt pontokat tolja. A `Contains` igaz, ha a pont tűrésen belül van egy jelölt pontnál vagy egy olyan élnél, amelynek mindkét vége jelölt. A tűrés ugyanaz, mint a `PointShape`/`LineShape` esetén.

- [ ] **Step 1: Failing tests** (`KeypointsTests`):
  - `Parse_NamesAndOneBasedEdges`: `Parse("nose, l_eye ,r_eye", "1-2, 1-3")` → Names `["nose","l_eye","r_eye"]`, Edges `[(0,1),(0,2)]`.
  - `Parse_DropsBadEdges`: `Parse("a,b", "1-2, 2-5, x-1, 2-2")` → Edges `[(0,1)]`.
  - `Parse_EmptyNames_IsNull`: `Parse(" , ", "1-2")` → null.
  - `Create_AllUnlabeled_PointsEmpty`: 3 nevű séma → `Keypoints.Count == 3`, `Points` üres, `NextUnlabeled == 0`.
  - `Move_ShiftsOnlyLabeled`: a 0. pont `Visible` (10, 10), az 1. `Unlabeled` → `Move(+5,+5)` után a 0. pont (15, 15), az 1. pont (0, 0).
  - `Contains_NearEdgeBetweenLabeledPoints`: (0, 0) és (100, 0) látható, él 0–1 → `Contains((50, 1))` true, `Contains((50, 40))` false.
  - `Clone_IsDeep`: a klón pontjának módosítása nem hat az eredetire.
- [ ] **Step 2: Futtasd** → FAIL (a típusok nem léteznek).
- [ ] **Step 3: Valósítsd meg** a fenti interfészeket. A `switch` kifejezések, amelyek `AnnotationShapeKind` szerint ágaznak (`LabelMeAnnotationStore.ToDto` és a többi), fordítási okból kapjanak `Keypoints` ágat. A tényleges kezelés a 2. feladat.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: keypoints shape and schema in Core`

### Task 2: Kulcspont tárolása (LabelMe + CanStore)

**Files:**
- Modify: `src/LabelForge.Persistence/LabelMeAnnotationStore.cs`, `CocoDatasetStore.cs` (`CanStore`)
- Test: `tests/LabelForge.Persistence.Tests/LabelMeAnnotationStoreTests.cs`, `CocoDatasetStoreTests.cs`, `YoloAnnotationStoreTests.cs`, `HawkwoodAnnotationStoreTests.cs`

**Interfaces:**
- Consumes: `KeypointsShape`, `Keypoint`, `KeypointVisibility` (1. feladat).
- Produces: a LabelMe alakzat `shapeType: "keypoints"`, és a következő mezőket kapja:
  - `points`: mind az n pont, a nem jelöltek (0, 0)-val;
  - `visibility`: n darab int (0/1/2);
  - `keypointNames`: n darab string;
  - `skeleton`: `[[from,to],…]` 0-tól számozva.
  
  Betöltéskor:
  - hiányzó `visibility` → mind 2;
  - hiányzó név → `"1"`, `"2"`, …;
  - hiányzó `skeleton` → nincs él.

  A beolvasás a `shape_type` írásmódot is elfogadja, ahogy a 3a óta a többi típusnál.

- [ ] **Step 1: Failing tests:**
  - `LabelMeAnnotationStoreTests.Keypoints_RoundTrip`: a nevek `a,b,c`, él (0, 1), a pontok sorban `Visible (1,2)`, `Occluded (3,4)`, `Unlabeled` → mentés és betöltés után a nevek, az élek, a láthatóságok és a jelölt helyek azonosak.
  - `LabelMeAnnotationStoreTests.Keypoints_MissingOptionalFields_Defaults`: kézzel írt `{"shape_type":"keypoints","points":[[1,1],[2,2]]}` → nevek `["1","2"]`, mind `Visible`, nincs él.
  - `CocoDatasetStoreTests.CanStore_Keypoints_IsFalse`, `YoloAnnotationStoreTests.CanStore_Keypoints_IsFalse`, `HawkwoodAnnotationStoreTests.CanStore_KeypointsWithHawkwoodLabel_IsFalse` (a meglévő `CanStore`-tesztek mintáján).
- [ ] **Step 2: Futtasd** → FAIL. A COCO `CanStore` ma true-t ad. A YOLO és a HAWKwood ága valószínűleg már false: ha igen, a teszt az első futáskor átmegy. Ezt jegyezd fel a naplóba, ne írd át a tesztet.
- [ ] **Step 3: Valósítsd meg.** A COCO `CanStore`-ja: nincs `RotatedRectangleShape` és nincs `KeypointsShape`.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: keypoints in LabelMe, fallback elsewhere`

### Task 3: Exportok – COCO keypoints és YOLO-pose

**Files:**
- Modify: `src/LabelForge.Persistence/CocoAnnotationExporter.cs`, `YoloAnnotationExporter.cs`, `PascalVocAnnotationExporter.cs`, `src/LabelForge.App/Dialogs/ExportDialog.xaml(.cs)`, az exportot indító `MainViewModel`-ág (a 3a YOLO-OBB rádiógombjának mintáján), nyelvi fájlok
- Create: `src/LabelForge.Persistence/YoloPoseAnnotationExporter.cs`
- Test: `tests/LabelForge.Persistence.Tests/YoloPoseAnnotationExporterTests.cs` (új), `YoloAnnotationExporterTests.cs` (a COCO-exporter tesztjei is itt vannak)

**Interfaces:**
- Consumes: `KeypointsShape` (1. feladat).
- Produces:
  - `sealed class YoloPoseAnnotationExporter : IAnnotationExporter`. Soronként: `cls cx cy w h` és minden pontra `x y v`, normálva, 6 tizedesre, invariáns kultúrával. A nem jelölt pont `0 0 0`. A doboz a jelölt pontok befoglalója. Ha nincs jelölt pont, a sor kimarad, és a többi alakzat is kimarad.
  - COCO-export:
    - A kategória `keypoints` (a címke első `KeypointsShape`-jének nevei) és `skeleton` (1-től számozott párok) mezőt kap, csak ha a címkének van ilyen alakzata. Egyébként ezek a mezők nem íródnak ki.
    - Az annotáció `keypoints` mezője a lapos `[x,y,v,…]` lista, a nem jelölt pont `0,0,0`. Mellette: `num_keypoints` (a jelöltek száma), `bbox` a jelöltekből, `segmentation: []`, `area` = a doboz szélessége × magassága.
  - YOLO detect/seg és VOC: a `KeypointsShape` kimarad.
  - Új szöveg: `Export.YoloPose` („YOLO-pose (kulcspontok)” / „YOLO-pose (keypoints)”).

- [ ] **Step 1: Failing tests:**
  - `YoloPoseAnnotationExporterTests.Export_WritesBoxAndTriplets`: 100×50-es kép, a pontok `Visible (10,10)`, `Occluded (30,20)`, `Unlabeled` → a sor `0 0.200000 0.300000 0.200000 0.200000 0.100000 0.200000 2 0.300000 0.400000 1 0 0 0`.
  - `YoloPoseAnnotationExporterTests.Export_SkipsOtherShapes`: egy téglalap mellett 1 sor.
  - `YoloAnnotationExporterTests.Coco_Keypoints_CategoryAndAnnotation`: a kategória `keypoints == ["a","b"]`, `skeleton == [[1,2]]`; az annotáció `num_keypoints == 1`, a `keypoints` hossza 6.
  - `YoloAnnotationExporterTests.Coco_UsesShapeOwnNames_NotLaterSchema`: két azonos címkéjű alakzat, az első 2, a második 3 névvel → a kategória az első 2 nevét kapja. *(shortcut: a COCO kategóriánként egy sémát enged; ha eltér a pontszám, a második alakzat `keypoints` hossza más lesz. Javítás: exportkor figyelmeztetés.)*
  - `YoloAnnotationExporterTests.YoloDetect_SkipsKeypoints`: csak egy `KeypointsShape` van → üres fájl.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg.** Az `ExportDialog` kap egy `YoloPoseRadio` gombot az `Export.YoloPose` szöveggel, a 3a `YoloObbRadio` mintáján, és az indító ág ugyanúgy választ.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: COCO keypoints and YOLO-pose export`

### Task 4: Kulcspont séma az osztályon (App)

**Files:**
- Modify:
  - `src/LabelForge.App/Models/LabelClass.cs`, `Models/ProjectFile.cs` (`ProjectLabelClass`)
  - `Services/LabelClassService.cs` (DTO, `LoadAsync`, `SaveAsync`), `Services/ProjectService.cs` (`SaveAsync`, `ApplyToLabelService`)
  - `src/LabelForge.Tools/LabelVisualStyle.cs`
  - a `LabelStyleProvider` beállítása (a `MainWindow.xaml.cs` vagy a `MainViewModel` adja át)
  - `Controls/LabelClassPanel.xaml` (az osztály vizuális beállításainak felugró ablaka, a `FillOpacity`/`StrokeThickness` csúszkák alatt)
  - nyelvi fájlok
- Test: `tests/LabelForge.App.Tests/LabelClassSchemaTests.cs` (új)

**Interfaces:**
- Consumes: `KeypointSchema.Parse` (1. feladat).
- Produces:
  - `LabelClass.Keypoints` (string, alapból `""`) és `LabelClass.Skeleton` (string, alapból `""`), értesítéssel.
  - `KeypointSchema? LabelClass.KeypointSchema`: a két setter számolja újra, mindkettő értesít.
  - `ProjectLabelClass.Keypoints` és `Skeleton` (string?), valamint a `LabelClassService` DTO-jában ugyanez, a meglévő mezők után, opcionálisan.
  - `KeypointSchema? LabelVisualStyle.Keypoints { get; init; }`; a provider ezt a `LabelClass.KeypointSchema`-ból tölti.
  - Új szövegek:
    - `Labels.Keypoints`: „Kulcspontok (vesszővel)” / „Keypoints (comma-separated)”
    - `Labels.Skeleton`: „Élek (pl. 1-2, 2-3)” / „Edges (e.g. 1-2, 2-3)”

- [ ] **Step 1: Failing tests** (`LabelClassSchemaTests`):
  - `KeypointSchema_FollowsTextFields`: `Keypoints = "a,b"`, `Skeleton = "1-2"` → `KeypointSchema.Edges == [(0,1)]`. Üres `Keypoints` → null.
  - `ProjectService_RoundTripsSchema`: `SaveAsync(tempPath, service, null)`, majd egy új `ProjectService.OpenAsync` + `ApplyToLabelService` → az osztály `Keypoints` és `Skeleton` értéke azonos.
  - `ProjectService_OldFileWithoutSchema_Loads`: kézzel írt projekt-JSON `labelClasses` elemmel, kulcspontmezők nélkül → betölt, a `Keypoints` értéke `""`.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg.** A felugró ablakban két `TextBox` legyen, `UpdateSourceTrigger=LostFocus` kötéssel. Az osztálylista mentése ugyanott fusson, ahol a `FillOpacity` változása ma mentődik.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: per-class keypoint schema`

### Task 5: Kulcspont eszköz a vásznon

**Files:**
- Modify: `src/LabelForge.Tools/AnnotationTool.cs`, `AnnotationCanvas.cs`, `src/LabelForge.App/ViewModels/MainViewModel.cs` (`HandleShortcut`, `CloneShape`), `StatusBarViewModel.cs` (`SetTool`), `MainWindow.xaml` (eszköztár-rádiógomb és menüpont), nyelvi fájlok
- Test: nincs vászonteszt-környezet (3a döntés); a logika az 1. feladat Core-tesztjeiben van. Kézi ellenőrzés.

**Interfaces:**
- Consumes: `KeypointsShape`, `LabelVisualStyle.Keypoints` (1. és 4. feladat).
- Produces:
  - `AnnotationTool.Keypoints`.
  - Új szövegek:
    - `Tool.Keypoints`: „Kulcspontok (K)” / „Keypoints (K)”
    - `Tool.KeypointsNoSchema`: „Ennek az osztálynak nincs kulcspont-sémája – add meg az osztály beállításainál.” / „This class has no keypoint schema – set it in the class settings.”
    - `Tool.KeypointsNext`: „{0} ({1}/{2}) – kattintás: látható, Ctrl+kattintás: takart, N: kihagy, Backspace: vissza, Enter: kész” / „{0} ({1}/{2}) – click: visible, Ctrl+click: occluded, N: skip, Backspace: back, Enter: done”

- [ ] **Step 1: Valósítsd meg a rajzolást:**
  - **Indulás:** az első kattintás a `LabelStyleProvider(CurrentLabel)?.Keypoints` sémából `KeypointsShape.Create`-tel vázlatot indít. Ha nincs séma, a `Tool.KeypointsNoSchema` tipp jelenik meg, és nem történik semmi.
  - **Pontok:** minden kattintás a `NextUnlabeled` pontot állítja be. Ctrl nélkül `Visible`, Ctrl-lal `Occluded`.
  - **Billentyűk:**
    - `N`: a soron következő pontot `Unlabeled`-ként átlépi. Egy belső mutató lép tovább, mert a `NextUnlabeled` az átlépettet adná vissza.
    - Backspace: egy pontot lép vissza.
    - Enter: befejezi a vázlatot.
    - Esc: elveti a vázlatot.
  - **Befejezés:** az utolsó pont után, vagy Enterre, a meglévő annotáció-létrehozó út fut (`SaveUndoState`, `AnnotationCreated`), ha legalább egy pont jelölt.
  - **Tipp:** minden lépésben a `Tool.KeypointsNext` tipp a következő pont nevével.
- [ ] **Step 2: Valósítsd meg a megjelenítést és a szerkesztést:**
  - **Rajz:** az élek az osztály színével, `StrokeThickness` vastagsággal, csak két jelölt pont között. A látható pont tele kör, a takart üres kör.
  - **Fogópontok:** kijelölve minden jelölt pont egy fogópont. Húzásra az a pont mozdul. Ctrl+kattintásra a pont `Visible` ↔ `Occluded` között vált, visszavonhatóan.
  - **Klónozás:** a `CloneShape` (a vásznon és a `MainViewModel`-ben is) a `KeypointsShape.Clone()`-t hívja, és az `IsValidShape` legalább egy jelölt pontot vár.
- [ ] **Step 3: Kösd be:**
  - `K` a vászon `TrySetToolFromKey`-ében és a `MainViewModel.HandleShortcut`-ban.
  - Eszköztár-rádiógomb és menüpont a `Tool.RotatedRectangle` mintáján.
  - `StatusBarViewModel.SetTool` bejegyzés: „✣” jel, `Tool.Keypoints` szöveg.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot. Kézi ellenőrzés:
  - adj egy osztálynak sémát (`a,b,c` / `1-2,2-3`);
  - `K`, majd három kattintás, ebből egy Ctrl-lal;
  - Ctrl+Z;
  - újrarajzolás `N`-nel és Enterrel;
  - mentés és újranyitás LabelMe-mappán.
- [ ] **Step 5: Commit** `feat: keypoints tool with skeleton drawing`

### Task 6: Ecset-geometria (Core, Clipper2)

**Files:**
- Modify: `src/LabelForge.Core/LabelForge.Core.csproj` (`dotnet add package Clipper2`, a legfrissebb stabil 1.x)
- Create: `src/LabelForge.Core/PolygonBrush.cs`
- Test: `tests/LabelForge.Core.Tests/PolygonBrushTests.cs` (új)

**Interfaces:**
- Produces, `static class PolygonBrush`:
  - `IReadOnlyList<PolygonShape> Paint(PolygonShape? target, IReadOnlyList<Point2D> stroke, double radius)`:
    - a vonást kerek véggel és illesztéssel `radius` sugárral vastagítja (`ClipperD`/`InflatePaths`, `JoinType.Round`, `EndType.Round`);
    - ha van `target`, uniót képez vele;
    - visszaadja a külső körvonalakat terület szerint csökkenő sorrendben, lyukak nélkül, `SimplifyPaths` 0,5 tűréssel;
    - egypontos vonás kört ad.
  - `IReadOnlyList<PolygonShape> Erase(PolygonShape target, IReadOnlyList<Point2D> stroke, double radius)`: különbség, ugyanígy rendezve és tisztítva. Üres lista, ha semmi sem marad.
  - Belső `PathsD` precizitás: 2 tizedes.

- [ ] **Step 1: Failing tests** (`PolygonBrushTests`, ehhez egy `Square(x,y,size)` segéd):
  - `Paint_NoTarget_DotIsCircle`: `Paint(null, [(50,50)], 10)` → 1 poligon, területe ≈ π·100 (±5%), minden csúcs 10±0,6 távolságra van a (50, 50) ponttól.
  - `Paint_OverlappingStroke_GrowsTarget`: négyzet (0, 0, 100) és vonás (100,50)→(130,50), r = 10 → 1 poligon, a max X ≈ 140.
  - `Paint_DisjointStroke_ReturnsTwo`: négyzet (0, 0, 10) és vonás a (100, 100) pontban → 2 poligon, az első a nagyobb.
  - `Paint_Ring_DropsHole`: üres célra kör alakú vonás (a (50, 50) középpontú, 30 sugarú körön 36 pont, zárva), r = 5 → 1 poligon, a lyuk nélkül.
  - `Erase_StripeThroughMiddle_Splits`: négyzet (0, 0, 100) és vonás (50,−10)→(50,110), r = 5 → 2 poligon, mindkettő területe ≈ 4500.
  - `Erase_CoversAll_Empty`: négyzet (0, 0, 10) és vonás (5,5), r = 50 → üres.
- [ ] **Step 2: Futtasd** → FAIL (`PolygonBrush` nem létezik).
- [ ] **Step 3: Valósítsd meg** a fenti interfészeket.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS.
- [ ] **Step 5: Commit** `feat: brush and eraser geometry with Clipper2`

### Task 7: Ecset és radír eszköz a vásznon

**Files:**
- Modify: `src/LabelForge.Tools/AnnotationTool.cs`, `AnnotationCanvas.cs`, `src/LabelForge.ImageControl/ImageViewport.cs` (`OnPreviewMouseWheel`), `MainViewModel.cs` (`HandleShortcut`), `MainWindow.xaml(.cs)` (Shift+M, eszköztár, menü), `StatusBarViewModel.cs`, nyelvi fájlok
- Test: nincs vászonteszt; a geometriát a 6. feladat teszteli. Kézi ellenőrzés.

**Interfaces:**
- Consumes: `PolygonBrush.Paint`, `PolygonBrush.Erase` (6. feladat).
- Produces:
  - `AnnotationTool.Brush`, `AnnotationTool.Eraser`; `double BrushRadius` a vásznon (alapból 10, tartomány 1–500).
  - Új szövegek:
    - `Tool.Brush`: „Ecset (M)” / „Brush (M)”
    - `Tool.Eraser`: „Radír (Shift+M)” / „Eraser (Shift+M)”
    - `Tool.BrushHint`: „Ecset {0:0} px – Shift+görgő: méret” / „Brush {0:0} px – Shift+wheel: size”
    - `Tool.EraserNeedsPolygon`: „A radírhoz jelölj ki egy poligont.” / „Select a polygon to erase from.”

- [ ] **Step 1: Valósítsd meg a görgőt:** az `ImageViewport.OnPreviewMouseWheel` Shift lenyomásakor azonnal kilép, és nem kezeli az eseményt. A vászon `MouseWheel` kezelője ecset- vagy radír-eszköznél és Shifttel a `BrushRadius` értékét ×1,15-tel szorozza vagy osztja, korlátozza, megjeleníti a tippet, és kezeltnek jelöli az eseményt. Más eszköznél a Shift+görgő a görgetősávot mozgatja, ahogy a `ScrollViewer` alapból.
- [ ] **Step 2: Valósítsd meg a vonást:**
  - **Rögzítés:** egérlenyomásra elindul a vonás. Húzás közben gyűlnek a pontok, ha legalább 1 képpontnyit mozdult az egér. Közben a vonás áttetsző sávként látszik `2·BrushRadius` vastagsággal az aktuális színnel.
  - **Kurzor:** ecset- és radír-eszköznél a kurzor helyén egy `BrushRadius` sugarú körvonal látszik.
  - **Ecset, egérfelengedéskor:** `SaveUndoState()`, majd a „Rögzített döntések / Ecset célja” szabálya szerint vagy a kijelölt poligon csúcsai cserélődnek a `Paint` egyetlen eredményére, vagy a `Paint(null, …)` eredményéből új annotáció(k) lesz(nek) `CurrentLabel`/`CurrentColor` értékkel, kijelölve, `AnnotationCreated` eseménnyel.
  - **Radír:** pontosan egy kijelölt poligonon fut, különben a `Tool.EraserNeedsPolygon` tipp jelenik meg, és nincs vonás.
    - 0 darab marad → törli az annotációt.
    - Különben az első darab a cél csúcsait kapja, a többi darab a cél klónja új azonosítóval (címke, szín és attribútumok megmaradnak).
  - **Visszavonás:** minden változás egyetlen Ctrl+Z-vel visszavonható.
- [ ] **Step 3: Kösd be:**
  - `M` a vászon `TrySetToolFromKey`-ében és a `HandleShortcut`-ban.
  - `Shift+M` a `MainWindow.OnPreviewKeyDown` Shift-ágában, ahol a 3a Shift+szám is van; szövegmezőben nem aktiválódik.
  - Eszköztár-rádiógombok, menüpontok és `StatusBarViewModel.SetTool` bejegyzések („🖌” és „⌫”).
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot. Kézi ellenőrzés:
  - ecset üres helyen: új poligon;
  - kijelölt poligon szélén festés: a poligon nő;
  - radírral átvágás: két annotáció lesz;
  - Ctrl+Z: visszaáll;
  - Shift+görgő: változik az ecsetméret, a sima görgő továbbra is zoomol.
- [ ] **Step 5: Commit** `feat: brush and eraser tools that edit polygons`
