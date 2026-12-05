# Munkaterület (2. fázis) – megvalósítási terv

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bármilyen képmappa megnyitásakor a formátum (LabelMe, HAWKwood, COCO, YOLO) magától felismerődik. A YOLO helyben olvasható és menthető. Képenként és mappánként látszik a haladás, szűrni is lehet rá. Kezdőképernyő mutatja a legutóbbi munkaterületeket.

**Architecture:** A Persistence kap egy `YoloAnnotationStore`-t (az `IAnnotationStorePlugin` mintájára) és egy `FolderFormatDetector`-t. Az App-ban a `WorkspaceStore` tárolja a legutóbbi munkaterületeket (`%APPDATA%\LabelForge\workspaces.json`). A `DatasetViewModel` almappák szerint csoportosít, haladást számol és állapotra szűr. A `MainViewModel` mappanyitása a felismerőn és szükség esetén egy formátumválasztón megy át. A kezdőképernyő a mostani üres állapot helyére kerül.

**Tech Stack:** C# / .NET 10 WPF, CommunityToolkit.Mvvm 8.4.2, StbImageSharp (képméret olvasása), xUnit 2.9.3. Új csomag nincs (a `data.yaml`-t kézzel olvassuk).

**Spec:** `docs/superpowers/specs/2026-12-05-modern-labeling-workflow-design.md` (2. fázis)

## Global Constraints

- WPF `net10.0-windows`; MVVM marad: `MainViewModel` + panel-VM-ek, `IDialogService`, `IEditorView`.
- Új UI-szöveg kulcs a `Localization/Strings.hu.xaml` **és** `Strings.en.xaml` fájlban, XAML-ben `{DynamicResource Kulcs}`.
- Felhasználói beállítás és lista helye: `%APPDATA%\LabelForge\`.
- A meglévő formátumok (LabelMe JSON, HAWKwood, COCO) viselkedése nem változik.
- YOLO osztályindexek stabilak: a store saját, csak bővülő osztálylistát vezet. Új osztály csak a végére kerül, meglévő index sosem változik.
- `dotnet` parancsok a repón kívüli mappából, teljes útvonallal (`global.json` SDK-eltérés miatt), pl. `dotnet test D:/Repositories/Primusz/LabelForge/LabelForge.slnx`.
- Commit üzenetekbe nem kerül Co-Authored-By sor.

## Eltérések a speciftől

- **Munkaterület-adatok helye:** a projektfájl helyett `%APPDATA%\LabelForge\workspaces.json`, mappánként egy bejegyzés. Így az app nem ír fájlt a felhasználó adathalmazába kérés nélkül. Az explicit `.lfproj` projektek változatlanok.
- **YOLO osztályindex védelme:** nem a címkepanel tiltja a törlést és az átrendezést. A YOLO-store maga vezeti az osztálylistát (`classes.txt` / `data.yaml`), csak a végére fűz hozzá, és név szerint képez le. Így a panelben bármi törölhető vagy átrendezhető, a fájlok indexei nem mozdulnak.
- **Almappák:** összecsukható csoportfejlécek relatív útvonallal és haladásszámmal, nem egymásba ágyazott `TreeView`. A csoportosított lista virtualizál, egy 100 ezer elemes fa nem.
- **YOLO-ban nem tárolható alakzatok:** ellipszis, pont és vonallánc mentéskor befoglaló dobozzá alakul. shortcut: veszteséges; a 3. fázis LabelMe tartalékfájlja váltja ki.
- **„Ellenőrzött” állapot sima mappánál:** csak a már megnyitott vagy indexelt képeknél ismert. Ennek kiolvasásához minden JSON-t meg kellene nyitni. shortcut: a számláló sima mappánál alulbecsül; ha zavar, az indexelés kiterjeszthető LabelMe-re.

## Review Focus

1. **Vegyes mappa** (pl. LabelMe JSON-ok és `labels/` is van): a választó felajánlja mindkettőt, a választás megmarad, következő nyitáskor nem kérdez újra (→ 4. feladat; a felismerő tesztje a 2. feladatban).
2. **YOLO-fájl hibás sorral** (üres sor, kevés szám, nem szám): a sor kimarad, a többi betöltődik, nincs kivétel (→ 1. feladat teszt).
3. **YOLO-mentés ismeretlen osztállyal:** az osztály a lista végére kerül, a meglévő sorok indexe nem változik (→ 1. feladat teszt).
4. **Szűrő aktív, és a mentés megváltoztatja az állapotot** (pl. „Címkézetlen” szűrő, majd rajz és D): a kép nem tűnik el a navigáció közben, a lapozás nem ugrik el (→ 5. feladat teszt).
5. **Törölt vagy áthelyezett mappa a legutóbbiak között:** a kezdőképernyő jelzi, megnyitáskor üzenet jön, összeomlás nincs (→ 3. és 6. feladat).

---

### Task 1: `YoloAnnotationStore` (detect + seg, olvasás és helyben mentés)

**Files:**
- Create: `src/LabelForge.Persistence/YoloAnnotationStore.cs`
- Modify: `src/LabelForge.Persistence/AnnotationStorePluginRegistry.cs` (felvétel a `CreateDefault`-ba)
- Test: `tests/LabelForge.Persistence.Tests/YoloAnnotationStoreTests.cs`

**Interfaces:**
- Produces: `public sealed class YoloAnnotationStore : IAnnotationStorePlugin`, `Id => "yolo"`, `DisplayName => "YOLO (detect/seg)"`.
  - `string? FindLabelPath(string imagePath)`: ha az útvonalban van `images` mappa-szakasz, az utolsót `labels`-re cseréli, és a kiterjesztést `.txt`-re; különben a kép melletti `.txt`. A `null` azt jelenti, hogy nincs ilyen fájl.
  - `IReadOnlyList<string> GetClassNames(string imagePath)`: a kép mappájától indulva felfelé keres (legfeljebb 4 szint) `classes.txt`, `data.yaml` vagy `dataset.yaml` fájlt; mappánként gyorsítótáraz.
  - `bool CanHandleDataset(string folder)`: van `labels` almappa, vagy `classes.txt` / `data.yaml` / `dataset.yaml` a gyökérben.
  - `HasAnnotations`, `LoadAsync`, `SaveAsync` az interfész szerint. A `LoadAsync` `null`-t ad, ha nincs címkefájl. A képméretet StbImageSharp `ImageInfo.FromStream`-mel olvassa.
- A `data.yaml` `names` három alakját olvassa: blokklista (`- a`), map (`0: a`) és inline lista (`[a, b]` vagy `['a', 'b']`).

- [ ] **Step 1: Failing tesztek.** Segédfüggvény: temp mappa, 100×50-es PNG (`ImageWriter`, ahogy a `HawkwoodAnnotationStoreTests` csinálja), `images/train/a.png` + `labels/train/a.txt` + `classes.txt` (`car`, `person`).

```csharp
[Fact] public async Task Load_BoxLine_BecomesPixelRectangle()
{ // labels: "0 0.5 0.5 0.2 0.4"
  var doc = await store.LoadAsync(img); var r = Assert.IsType<RectangleShape>(Assert.Single(doc!.Annotations).Shape);
  Assert.Equal("car", doc.Annotations[0].Label); Assert.Equal((40d, 15d, 20d, 20d), (r.X, r.Y, r.Width, r.Height)); }

[Fact] public async Task Load_SegLine_BecomesPolygon()
{ // "1 0.1 0.1 0.5 0.1 0.5 0.5"
  var p = Assert.IsType<PolygonShape>(Assert.Single((await store.LoadAsync(img))!.Annotations).Shape);
  Assert.Equal(new[] { (10d, 5d), (50d, 5d), (50d, 25d) }, p.Vertices.Select(v => (v.X, v.Y))); }

[Fact] public async Task Load_SkipsMalformedLines()
{ // "\n0 0.5\nx 0.1 0.1 0.1 0.1\n0 0.5 0.5 0.2 0.4\n"
  Assert.Single((await store.LoadAsync(img))!.Annotations); }

[Fact] public async Task Save_UnknownLabel_AppendsClass_KeepsExistingIndices()
{ // doc: "person" box + new "bike" box → labels: "1 …" and "2 …"; classes.txt: car, person, bike
  await store.SaveAsync(doc);
  Assert.Equal(["car", "person", "bike"], File.ReadAllLines(classesTxt));
  Assert.StartsWith("1 ", File.ReadAllLines(labelTxt)[0]); Assert.StartsWith("2 ", File.ReadAllLines(labelTxt)[1]); }

[Fact] public async Task Save_ThenLoad_RoundTripsBoxAndPolygon() { /* coordinates match within 0.01 px */ }

[Fact] public void GetClassNames_ReadsDataYamlMapListAndInline()
{ // three temp folders with names: {0: a, 1: b} / "- a\n- b" / "[a, 'b']" → ["a","b"] each
}

[Fact] public async Task Save_DataYamlSource_NewClassRewritesNamesBlockOnly()
{ // data.yaml: "path: .\nnames:\n  - a\ntrain: images/train\n" + new label "b"
  // → still contains "path: ." and "train: images/train", and GetClassNames == ["a","b"]
}

[Fact] public void FindLabelPath_FlatLayout_UsesSiblingTxt() { /* x.png + x.txt in same folder */ }
```

- [ ] **Step 2: Futtatás, bukik.** `dotnet test D:/Repositories/Primusz/LabelForge/tests/LabelForge.Persistence.Tests` → FAIL, mert a `YoloAnnotationStore` még nem létezik.
- [ ] **Step 3: Megvalósítás.**
  - Mentés: téglalap és ellipszis bbox-ként; poligon (legalább 3 csúcs) seg-sorként; minden más a pontjai befoglaló dobozaként. A számok `CultureInfo.InvariantCulture` szerint, 6 tizedesre. Üres dokumentum üres `.txt`-t ír (háttérkép).
  - Új osztály: ha a forrás `classes.txt`, sort fűz hozzá. Ha `data.yaml`, a `names:` blokkot map alakban újraírja, a többi kulcs érintetlen marad. Ha nincs ilyen fájl, `classes.txt` jön létre a `labels` szülőjében (sík elrendezésnél a kép mappájában).
  - Hibás sor: kimarad. Tehát kimarad, ha az osztály nem egész szám, nem létező index, vagy a számok száma nem 4 és nem legalább 6 páros.
  - Bekerül a `CreateDefault`-ba (LabelMe és HAWKwood után).
- [ ] **Step 4: Futtatás, zöld.** → PASS.
- [ ] **Step 5: Commit.** `git commit -m "feat: YOLO detect/seg store with stable class indices"`

### Task 2: `FolderFormatDetector`

**Files:**
- Create: `src/LabelForge.Persistence/FolderFormatDetector.cs`
- Test: `tests/LabelForge.Persistence.Tests/FolderFormatDetectorTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record DetectedFormat(string Id, string DisplayName, string? DatasetFile)`. A `DatasetFile` csak COCO-nál van kitöltve, a JSON útvonalával.
  - `public static IReadOnlyList<DetectedFormat> FolderFormatDetector.Detect(string folder, AnnotationStorePluginRegistry registry)`. Sorrend: COCO, YOLO, HAWKwood, LabelMe.
- Szabályok:
  - **COCO:** `annotations.json` vagy `instances_*.json` a gyökérben vagy az `annotations/` mappában, és az első 64 KB-jában szerepel `"images"` és `"annotations"`.
  - **YOLO:** `YoloAnnotationStore.CanHandleDataset`.
  - **HAWKwood:** a meglévő `CanHandleDataset`.
  - **LabelMe:** az első 200 talált képnél van-e mellettük `.json`, amelyben szerepel `"shapes"`.

- [ ] **Step 1: Failing tesztek.** Egy-egy temp mappa minden formátumhoz.
  - `Detect_EmptyFolder_ReturnsEmpty`
  - `Detect_LabelMe`
  - `Detect_Yolo_LabelsDir`
  - `Detect_Coco_InAnnotationsDir`: a `DatasetFile` az `annotations/instances_train.json` útvonalát adja.
  - `Detect_Mixed_LabelMeAndYolo_ReturnsBoth_YoloFirst`
  - `Detect_JsonWithoutShapes_IsNotLabelMe`
- [ ] **Step 2: Futtatás, bukik.**
- [ ] **Step 3: Megvalósítás.**
- [ ] **Step 4: Futtatás, zöld.**
- [ ] **Step 5: Commit.** `git commit -m "feat: detect annotation format of a folder"`

### Task 3: `WorkspaceStore` (legutóbbi munkaterületek)

**Files:**
- Create: `src/LabelForge.App/Services/WorkspaceStore.cs`
- Test: `tests/LabelForge.App.Tests/WorkspaceStoreTests.cs`

**Interfaces:**
- Produces:
  - `public sealed record WorkspaceEntry(string Folder, string FormatId, string? DatasetFile, DateTime LastOpened, int Total, int Labeled)` és `public string Name => Path.GetFileName(Folder.TrimEnd('\\', '/'))`.
  - `public sealed class WorkspaceStore(string path)`, `static string DefaultPath` = `%APPDATA%\LabelForge\workspaces.json`.
  - `IReadOnlyList<WorkspaceEntry> Recent` (legfrissebb elöl, legfeljebb 10 elem).
  - `WorkspaceEntry? Find(string folder)`: kis- és nagybetűtől, illetve záró perjeltől független egyezés.
  - `void Upsert(WorkspaceEntry entry)`: mappa szerint felülír és ment.
  - `void Remove(string folder)`.
  - A betöltés hiányzó vagy sérült fájlnál üres listát ad.

- [ ] **Step 1: Failing tesztek.**
  - `Upsert_ThenReload_RoundTrips`
  - `Upsert_SameFolderDifferentCase_Replaces`
  - `Recent_NewestFirst_MaxTen`
  - `Load_CorruptFile_Empty`
- [ ] **Step 2–4: Bukik → megvalósítás (System.Text.Json) → zöld.**
- [ ] **Step 5: Commit.** `git commit -m "feat: recent workspace store"`

### Task 4: Mappanyitás felismeréssel és formátumválasztóval

**Files:**
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs` (`OpenDatasetFolderAsync`, a COCO-megnyitás kiemelése `OpenCocoAsync(string path)`-be, ismeretlen címkék felvétele betöltéskor)
- Modify: `src/LabelForge.App/Services/IDialogService.cs`, `DialogService.cs`
- Create: `src/LabelForge.App/Dialogs/ChooseFormatDialog.xaml`, `ChooseFormatDialog.xaml.cs`
- Modify: `Strings.hu.xaml`, `Strings.en.xaml`

**Interfaces:**
- Consumes: `FolderFormatDetector.Detect`, `DetectedFormat` (Task 2), `WorkspaceStore` (Task 3), `YoloAnnotationStore.GetClassNames` (Task 1).
- Produces:
  - `DetectedFormat? IDialogService.ChooseFormat(IReadOnlyList<DetectedFormat> formats)`, amelyet egy új kis dialógus valósít meg: `src/LabelForge.App/Dialogs/ChooseFormatDialog.xaml` (+ `.xaml.cs`). Ugyanúgy code-behind, mint a többi dialógus (azokat a felhasználó döntése szerint nem visszük MVVM-re). Tartalma: `ListBox` a `DisplayName`-ekkel, OK és Mégse gomb. A `null` mégse-t jelent.
  - `MainViewModel.Workspaces` (`WorkspaceStore`).
  - `Task OpenWorkspaceAsync(string folder)` a kezdőképernyőnek.

- [ ] **Step 1: Bekötés.** `OpenDatasetFolderAsync(folder)`:
  1. Ha a `WorkspaceStore`-ban van bejegyzés, és a formátuma még felismerhető, azt használja kérdés nélkül.
  2. Különben `Detect`. Nincs találat: LabelMe (a mai viselkedés). Egy találat: azt használja. Több találat: `ChooseFormat`, mégse esetén nem nyit.
  3. COCO esetén `OpenCocoAsync(DatasetFile)`, a többinél a meglévő `Dataset.LoadFolderAsync(folder, plugin, progress)` (LabelMe-nél `LoadFolder`).
  4. YOLO esetén a `GetClassNames` hiányzó osztályai bekerülnek a címkepanelbe (`labelService.Add`).
  5. `Workspaces.Upsert` a formátummal és az időponttal.
- [ ] **Step 2: Ismeretlen címkék.** `ShowDocument`-ben a betöltött dokumentum ismeretlen címkéi automatikusan bekerülnek a címkepanelbe, ahogy COCO-nál ma.
- [ ] **Step 3: Nem létező mappa.** `Directory.Exists` hamis: üzenet (`Workspace.Missing`: „A mappa nem található: {0}” / „Folder not found: {0}”), és a bejegyzés marad (a felhasználó törölheti a kezdőképernyőn).
- [ ] **Step 4: Build és összes teszt → PASS.** Kézi ellenőrzés:
  - YOLO mappa (`images/`, `labels/`, `data.yaml`): a dobozok és poligonok megjelennek, egy új dobozt mentve a `labels/*.txt`-be kerül.
  - Vegyes mappán megjelenik a választó, másodszorra már nem.
  - COCO mappa a `annotations/` alatti JSON-nal megnyílik.
- [ ] **Step 5: Commit.** `git commit -m "feat: open folders by detected format and remember the choice"`

### Task 5: Haladás, állapotszűrő, almappacsoportok

**Files:**
- Modify: `src/LabelForge.App/ViewModels/DatasetViewModel.cs`
- Modify: `src/LabelForge.App/Controls/DatasetBrowserPanel.xaml`
- Modify: `Strings.hu.xaml`, `Strings.en.xaml`
- Test: `tests/LabelForge.App.Tests/DatasetViewModelTests.cs`

**Interfaces:**
- Produces:
  - `public enum ProgressFilter { All, Unlabeled, Labeled, Reviewed, Unsaved }`
  - `DatasetViewModel.ProgressFilter` tulajdonság. Változáskor az `Images` a teljes mappalistából (`allEntries`) szűrve áll elő; a kijelölt kép megmarad, ha benne van.
  - `int TotalCount`, `int LabeledCount`, `int ReviewedCount` a teljes listán; a `RefreshAnnotationState` és az `IsUnsaved` változása után frissül.
  - Sima mappánál `DatasetImageEntry.TaskName` = a kép relatív mappája a gyökérhez képest (gyökérben `"."` helyett a `Dataset.RootGroup` kulcs szövege).
  - Ellenőrzöttnek a `WorkflowStatus is Reviewed or Approved` számít.
- Szabály: a szűrő a navigáció közben nem veszi ki az aktuális képet. Az újraszűrés csak a `ProgressFilter` változásakor és képváltáskor történik, a korábbi képre vonatkozóan (Review Focus 4).

- [ ] **Step 1: Failing tesztek.**

```csharp
[Fact] public void Counts_ReflectEntries() { /* 3 kép, 1 HasAnnotations, 1 Reviewed → Total 3, Labeled 1, Reviewed 1 */ }
[Fact] public void ProgressFilter_Unlabeled_ShowsOnlyUnlabeled() { /* Images.Count == unlabeled count */ }
[Fact] public void ProgressFilter_CurrentImageBecomesLabeled_StaysUntilNavigation()
{ /* Unlabeled szűrő, a [0] HasAnnotations=true lesz → még Images-ben; NextCommand után már nincs benne */ }
[Fact] public void LoadFolder_GroupsBySubfolder() { /* a/x.png, b/y.png → TaskName "a", "b" */ }
```

- [ ] **Step 2–4: Bukik → megvalósítás → zöld.**
- [ ] **Step 5: Panel.**
  - A csoportfejléc `Expander`: relatív útvonal és „címkézett/összes” a csoportra.
  - A panel tetején összesítő („12 / 40 címkézett · 5 ellenőrzött”) és egy `ComboBox` a `ProgressFilter`-hez.
  - Szövegkulcsok:

    | Kulcs | Magyar | Angol |
    |---|---|---|
    | `Progress.All` | Mind | All |
    | `Progress.Unlabeled` | Címkézetlen | Unlabeled |
    | `Progress.Labeled` | Címkézett | Labeled |
    | `Progress.Reviewed` | Ellenőrzött | Reviewed |
    | `Progress.Unsaved` | Nem mentett | Unsaved |
    | `Progress.Summary` | {0} / {1} címkézett · {2} ellenőrzött | {0} / {1} labeled · {2} reviewed |
    | `Dataset.RootGroup` | (gyökér) | (root) |

- [ ] **Step 6: Build és összes teszt → PASS.** Commit: `git commit -m "feat: dataset progress counters, state filter and subfolder groups"`

### Task 6: Kezdőképernyő

**Files:**
- Modify: `src/LabelForge.App/MainWindow.xaml` (az üres állapot, a mostani „Open an image to start annotating” helyett)
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs`
- Modify: `Strings.hu.xaml`, `Strings.en.xaml`

**Interfaces:**
- Consumes: `WorkspaceStore`, `OpenWorkspaceAsync` (Task 3, 4), a `DatasetViewModel` számlálói (Task 5).
- Produces:
  - `MainViewModel.RecentWorkspaces`: a `Workspaces.Recent` megfigyelhető másolata.
  - `OpenRecentCommand(WorkspaceEntry)`, `ForgetRecentCommand(WorkspaceEntry)`.
  - A számlálók mentése `Workspaces.Upsert`-tel: forrásváltáskor és bezáráskor, a `LeaveCurrentSourceAsync` és `PrepareCloseAsync` sikeres ágán.

- [ ] **Step 1: Nézet.** Ha `HasImage` hamis és nincs nyitott mappa, középen egy kártya jelenik meg:
  - cím: `Start.Title` („Kezdés” / „Get started”)
  - három gomb a meglévő parancsokra:
    - `Start.OpenFolder`: „Mappa megnyitása” / „Open folder”
    - `Start.OpenDataset`: „COCO adathalmaz megnyitása” / „Open COCO dataset”
    - `Start.OpenImage`: „Kép megnyitása” / „Open image”
  - lista (`Start.Recent`: „Legutóbbiak” / „Recent”): név, mappa, haladás („{Labeled}/{Total}”, `ProgressBar`) és utolsó megnyitás. Kattintásra megnyit, × gombbal elfelejti. Nem létező mappánál halvány, tooltip: `Workspace.Missing`.
- [ ] **Step 2: Build és összes teszt → PASS.** Kézi ellenőrzés:
  - indításkor a legutóbbiak látszanak, kattintásra megnyílnak;
  - törölt mappa halvány, kattintásra üzenet jön;
  - bezárás és újranyitás után a haladásszám frissült.
- [ ] **Step 3: Commit.** `git commit -m "feat: start screen with recent workspaces"`
