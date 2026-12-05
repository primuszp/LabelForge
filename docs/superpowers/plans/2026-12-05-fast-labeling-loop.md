# Gyors címkéző kör (1. fázis) – megvalósítási terv

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Kevesebb kattintás és azonnali képváltás: aktív marad az eszköz, számbillentyű átírja a kijelölt alakzat osztályát, a képek háttérben dekódolódnak és előtöltődnek, a mentés nem blokkolja a váltást.

**Architecture:** Két új, tesztelhető szolgáltatás az App-ban (`ImageCache`: háttérdekódolás + LRU előtöltés; `SaveQueue`: soros, nem blokkoló mentés hibamegőrzéssel), ezekre épül át a `MainViewModel` navigációja. A vászon (`AnnotationCanvas`) kap egy `ResetToolAfterDraw` kapcsolót, egy `AnnotationCreated` eseményt és egy visszavonható `RelabelSelected` műveletet. Felhasználói beállítások egy kis JSON-fájlban.

**Tech Stack:** C# / .NET 10 WPF, CommunityToolkit.Mvvm 8.4.2, xUnit 2.9.3.

**Spec:** `docs/superpowers/specs/2026-12-05-modern-labeling-workflow-design.md` (1. fázis)

## Global Constraints

- WPF `net10.0-windows`; a meglévő MVVM szerkezet marad: `MainViewModel` + panel-VM-ek, `IDialogService`, `IEditorView` (a vászon/viewport felé), code-behind csak nézetlogika.
- Új UI-szöveg mindig kulcs a `Localization/Strings.hu.xaml` **és** `Strings.en.xaml` fájlban, XAML-ben `{DynamicResource Kulcs}`.
- Beállítások helye: `%APPDATA%\LabelForge\` (ahogy a `language.json`).
- Mentési hiba soha nem nyelődik el csendben; képváltáskor módosítás nem veszhet el; meglévő fájlformátumok nem változnak.
- `dotnet` parancsok: a repó `global.json`-ja 10.0.300 SDK-t kér; ha az nincs telepítve, a parancsot a repón **kívüli** mappából futtasd, a projekt/solution teljes útvonalával (pl. `dotnet test D:/Repositories/Primusz/LabelForge/LabelForge.slnx`).
- Commit üzenetekbe **nem** kerül Co-Authored-By sor.

## Eltérések a speciftől

- **Címkefájl előtöltése helyett párhuzamos betöltés:** egy előre betöltött dokumentum elavulhat, mire a mentési sor felülírja a fájlt (adatvesztés-kockázat). Ezért a dokumentum a kép dekódolásával párhuzamosan töltődik, a függő mentés megvárása után.
- **Beállítható memóriakorlát elhagyva:** a tároló 5 képet tart (konstruktorparaméter). shortcut: nagyon nagy (100+ MP) képeknél sok memória; ha ez gond lesz, kapjon méretalapú korlátot.

## Review Focus

1. **Visszalépés egy épp mentés alatt álló képre** – a betöltés megvárja annak a képnek a függő mentését, különben a régi fájlt olvasná be (→ `SaveQueue.WaitForAsync` teszt, 2. feladat; bekötés 3. feladat).
2. **Gyors D-D-D nyomkodás** – csak az utolsó kért kép jelenik meg, a köztes betöltések nem villannak fel és nem írják felül egymást (→ 3. feladat, kézi ellenőrzés + `ImageCache` lemondás teszt).
3. **Mentési hiba (pl. írásvédett mappa)** – piros állapotsor, „nem mentett” jel a böngészőben, újrapróbálható, és bezáráskor az ablak nyitva marad (→ `SaveQueue` hibateszt, 2. feladat; 3. feladat).
4. **Sérült vagy nem kép fájl a mappában** – hibaüzenet, az app nem akad meg és a következő kép betölthető (→ `ImageCache` hibás fájl teszt, 1. feladat).
5. **Nyílbillentyű kijelölt alakzattal** – mozgat, nem lapoz (→ 5. feladat kézi ellenőrzés).

---

### Task 1: Tesztprojekt + `ImageCache` (háttérdekódolás, LRU előtöltés)

**Files:**
- Create: `tests/LabelForge.App.Tests/LabelForge.App.Tests.csproj`
- Create: `src/LabelForge.App/Services/ImageCache.cs`
- Test: `tests/LabelForge.App.Tests/ImageCacheTests.cs`
- Modify: `LabelForge.slnx` (tesztprojekt felvétele)

**Interfaces:**
- Produces:
  - `public sealed class ImageCache(int capacity = 5)`
  - `Task<BitmapSource> GetAsync(string path, CancellationToken ct = default)` – fagyasztott (`Freeze`) kép, a dekódolás `Task.Run`-ban; ugyanarra az útvonalra párhuzamos kérés ugyanazt a feladatot kapja.
  - `void Prefetch(IEnumerable<string> paths)` – háttérben betölti a még nem tárolt képeket, hibát elnyel (a `GetAsync` majd jelzi).
  - `void Invalidate(string path)`

- [ ] **Step 1: Tesztprojekt** – `net10.0-windows`, `<UseWPF>true</UseWPF>`, ugyanazok a csomagok/verziók, mint `tests/LabelForge.Persistence.Tests/LabelForge.Persistence.Tests.csproj`, plusz `ProjectReference` a `src/LabelForge.App/LabelForge.App.csproj`-ra. Felvétel a `LabelForge.slnx`-be.

- [ ] **Step 2: Failing tesztek** (`ImageCacheTests`; segédfüggvény: `PngBitmapEncoder`-rel temp PNG írása adott méretben)

```csharp
[Fact] public async Task GetAsync_ReturnsFrozenBitmapWithPixelSize()
{ var p = WritePng(40, 30); var bmp = await new ImageCache().GetAsync(p);
  Assert.True(bmp.IsFrozen); Assert.Equal(40, bmp.PixelWidth); Assert.Equal(30, bmp.PixelHeight); }

[Fact] public async Task GetAsync_SecondCallReturnsCachedInstance()
{ var c = new ImageCache(); var p = WritePng(8, 8);
  Assert.Same(await c.GetAsync(p), await c.GetAsync(p)); }

[Fact] public async Task Capacity_EvictsLeastRecentlyUsed()
{ var c = new ImageCache(capacity: 2); var a = WritePng(8,8); var b = WritePng(8,8); var d = WritePng(8,8);
  var first = await c.GetAsync(a); await c.GetAsync(b); await c.GetAsync(d);
  Assert.NotSame(first, await c.GetAsync(a)); }

[Fact] public async Task Prefetch_LoadsInBackground()
{ var c = new ImageCache(); var p = WritePng(8, 8); c.Prefetch([p]);
  var t = c.GetAsync(p); Assert.Same(await t, await c.GetAsync(p)); }

[Fact] public async Task GetAsync_CorruptFile_Throws_AndIsNotCached()
{ var c = new ImageCache(); var p = Path.GetTempFileName(); File.WriteAllText(p, "not an image");
  await Assert.ThrowsAnyAsync<Exception>(() => c.GetAsync(p));
  WritePngTo(p, 8, 8); Assert.Equal(8, (await c.GetAsync(p)).PixelWidth); }

[Fact] public async Task GetAsync_Cancelled_Throws()
{ using var cts = new CancellationTokenSource(); cts.Cancel();
  await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new ImageCache().GetAsync(WritePng(8,8), cts.Token)); }
```

- [ ] **Step 3: Futtatás, bukik** – `dotnet test D:/Repositories/Primusz/LabelForge/tests/LabelForge.App.Tests` → FAIL (`ImageCache` nincs).

- [ ] **Step 4: `ImageCache` megvalósítása** – `Dictionary<string, Task<BitmapSource>>` + `LinkedList` LRU, `lock` védi; kulcs `Path.GetFullPath`, kis-nagybetű-független. Dekódolás: `BitmapImage` `CacheOption = OnLoad`, `UriSource`, `Freeze()` a `Task.Run`-on belül (azonos a mai `MainViewModel.LoadBitmap`-pal). Hibás/lemondott feladat kikerül a tárolóból. A lemondás csak a várakozást szakítja meg, a háttérdekódolás befejeződhet és tárolódik.

- [ ] **Step 5: Futtatás, zöld** – ugyanaz a parancs → PASS (6 teszt).

- [ ] **Step 6: Commit** – `git commit -m "feat: background image decoding with LRU prefetch cache"`

### Task 2: `SaveQueue` (soros, nem blokkoló mentés)

**Files:**
- Create: `src/LabelForge.App/Services/SaveQueue.cs`
- Test: `tests/LabelForge.App.Tests/SaveQueueTests.cs`

**Interfaces:**
- Produces:
  - `public sealed class SaveQueue`
  - `void Enqueue(string key, Func<Task> save)` – kulcs = kép teljes útvonala; a mentések egymás után futnak, beküldési sorrendben.
  - `Task WaitForAsync(string key)` – megvárja az adott kulcs minden függő mentését; hibánál nem dob.
  - `Task<bool> FlushAsync()` – mindent megvár; `false`, ha maradt hibás mentés.
  - `Task RetryFailedAsync()` – a hibás mentéseket újra sorba állítja és megvárja.
  - `bool IsPending(string key)`, `bool HasFailures`, `IReadOnlyCollection<string> FailedKeys`
  - `event EventHandler<(string Key, Exception Error)>? SaveFailed`, `event EventHandler<string>? SaveSucceeded`

- [ ] **Step 1: Failing tesztek**

```csharp
[Fact] public async Task RunsSavesInOrder()
{ var q = new SaveQueue(); var log = new List<int>();
  q.Enqueue("a", async () => { await Task.Delay(30); log.Add(1); });
  q.Enqueue("b", () => { log.Add(2); return Task.CompletedTask; });
  Assert.True(await q.FlushAsync()); Assert.Equal([1, 2], log); }

[Fact] public async Task WaitForAsync_WaitsForPendingSaveOfThatKey()
{ var q = new SaveQueue(); var done = false;
  q.Enqueue("a", async () => { await Task.Delay(50); done = true; });
  Assert.True(q.IsPending("a")); await q.WaitForAsync("a"); Assert.True(done); Assert.False(q.IsPending("a")); }

[Fact] public async Task Failure_IsKept_ReportedAndRetryable()
{ var q = new SaveQueue(); var attempts = 0; string? failedKey = null;
  q.SaveFailed += (_, e) => failedKey = e.Key;
  q.Enqueue("a", () => ++attempts == 1 ? throw new IOException("locked") : Task.CompletedTask);
  Assert.False(await q.FlushAsync()); Assert.Equal("a", failedKey); Assert.True(q.HasFailures);
  await q.RetryFailedAsync(); Assert.False(q.HasFailures); Assert.Equal(2, attempts); }

[Fact] public async Task Failure_DoesNotBlockLaterSaves()
{ var q = new SaveQueue(); var ran = false;
  q.Enqueue("a", () => throw new IOException()); q.Enqueue("b", () => { ran = true; return Task.CompletedTask; });
  await q.FlushAsync(); Assert.True(ran); }
```

- [ ] **Step 2: Futtatás, bukik** – `dotnet test D:/Repositories/Primusz/LabelForge/tests/LabelForge.App.Tests` → FAIL.

- [ ] **Step 3: `SaveQueue` megvalósítása** – láncolt `Task` (minden új mentés az előző utáni folytatás, `await`-tel, `Task.Run` nélkül, így UI szálról hívva a folytatás a UI szálon marad); kulcsonkénti függő-számláló; hibás mentés `Func<Task>`-ja megmarad a `FailedKeys`-hez. Ugyanarra a kulcsra újabb sikeres mentés törli a korábbi hibát.

- [ ] **Step 4: Futtatás, zöld** → PASS.

- [ ] **Step 5: Commit** – `git commit -m "feat: serial non-blocking save queue with failure retry"`

### Task 3: Navigáció átkötése (`MainViewModel`, `DatasetViewModel`)

**Files:**
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs` (`NavigateToImageAsync`, `LoadImageAsync`, `ShowDocument`, `LoadBitmap` törlése, `AutoSaveIfDirtyAsync`, `SaveDocumentAsync`, `LeaveCurrentSourceAsync`, `PrepareCloseAsync`)
- Modify: `src/LabelForge.App/ViewModels/DatasetViewModel.cs` (`DatasetImageEntry.IsUnsaved`, `GetNeighbourPaths`)
- Modify: `src/LabelForge.App/ViewModels/StatusBarViewModel.cs`, `src/LabelForge.App/Controls/AppStatusBar.xaml`, `src/LabelForge.App/Controls/DatasetBrowserPanel.xaml`
- Modify: `src/LabelForge.App/Localization/Strings.hu.xaml`, `Strings.en.xaml`
- Test: `tests/LabelForge.App.Tests/DatasetViewModelTests.cs`

**Interfaces:**
- Consumes: `ImageCache` (Task 1), `SaveQueue` (Task 2).
- Produces:
  - `DatasetImageEntry.IsUnsaved` (`bool`, értesít)
  - `IReadOnlyList<string> DatasetViewModel.GetNeighbourPaths(int radius)` – a jelenlegi index ±radius szomszédai a `Images` sorrendjében, a jelenlegi nélkül, közelebbi előbb.
  - `StatusBarViewModel.SaveErrorText` (`string?`) és `MainViewModel.RetrySavesCommand`
  - `Task SaveDocumentAsync(ImageDocument doc, IAnnotationStorePlugin? plugin)` – a mai `SaveDocumentAsync` paraméterezve (a mezők helyett).

- [ ] **Step 1: Failing teszt** (`DatasetViewModelTests`; temp mappa 5 PNG-vel, `LoadFolder`, majd `NextCommand` kétszer)

```csharp
[Fact] public void GetNeighbourPaths_ReturnsClosestFirst_WithoutCurrent()
{ var vm = LoadedVm(5); vm.NextCommand.Execute(null); vm.NextCommand.Execute(null); // index 2
  Assert.Equal(new[] { P(3), P(1), P(4), P(0) }, vm.GetNeighbourPaths(2)); }

[Fact] public void GetNeighbourPaths_ClampsAtEdges()
{ var vm = LoadedVm(3); Assert.Equal(new[] { P(1), P(2) }, vm.GetNeighbourPaths(2)); }
```

- [ ] **Step 2: Futtatás, bukik** → FAIL.

- [ ] **Step 3: `GetNeighbourPaths` + `IsUnsaved`** a `DatasetViewModel.cs`-ben. Futtatás → PASS.

- [ ] **Step 4: Navigáció átírása a `MainViewModel`-ben**
  - `navigationGate` helyett „utolsó nyer”: minden `NavigateToImageAsync` lemondja az előző `CancellationTokenSource`-t; lemondott navigáció semmit nem jelenít meg.
  - Elhagyáskor: ha `Document.IsDirty`, akkor `var doc = Document; var plugin = currentDocumentPlugin ?? <mai AutoSave alapértelmezés>;` → `saveQueue.Enqueue(doc.Image.FilePath, () => SaveDocumentAsync(doc, plugin))`, és `entry.IsUnsaved = true`. Nem várjuk meg.
  - Betöltés: `await saveQueue.WaitForAsync(path)`, majd a dokumentum betöltése (mai `LoadImageAsync` ágai) és `imageCache.GetAsync(path, ct)` **párhuzamosan** (`Task.WhenAll`); `ShowDocument` a kész képet kapja.
  - Utána `imageCache.Prefetch(Dataset.GetNeighbourPaths(2))`.
  - `SaveSucceeded` → `doc.IsDirty = false` a mentett példányon, `entry.IsUnsaved = false`, `Dataset.RefreshAnnotationState`; `SaveFailed` → `Status.SaveErrorText` beállítása (kulcs: `Status.SaveFailed`), entry `IsUnsaved` marad.
  - `RetrySavesCommand` → `saveQueue.RetryFailedAsync()`; siker esetén `SaveErrorText = null`.
  - `LeaveCurrentSourceAsync` és `PrepareCloseAsync`: a jelenlegi dokumentum sorba állítása után `if (!await saveQueue.FlushAsync())` → a mai figyelmeztetés, és `false` (váltás/bezárás megszakad).
  - A kézi mentés (`SaveCurrentAsync`) változatlanul közvetlenül ment.

- [ ] **Step 5: Nézet** – `AppStatusBar.xaml`: piros szöveg `SaveErrorText`-tel és „Újrapróbálás” gomb (`RetrySavesCommand`), csak ha `SaveErrorText` nem üres. `DatasetBrowserPanel.xaml`: kis jel az elemen, ha `IsUnsaved`. Szövegkulcsok: `Status.SaveFailed` („A mentés nem sikerült: {0}” / „Save failed: {0}”), `Status.Retry` („Újrapróbálás” / „Retry”), `Dataset.Unsaved` („Nem mentett” / „Unsaved”).

- [ ] **Step 6: Build + összes teszt** – `dotnet build D:/Repositories/Primusz/LabelForge/LabelForge.slnx` (0 hiba) és `dotnet test D:/Repositories/Primusz/LabelForge/LabelForge.slnx` → PASS.

- [ ] **Step 7: Kézi ellenőrzés** – nagy (20+ MP) képeket tartalmazó mappa: D-vel lapozás folyamatos, a felület nem fagy; D-D-D gyorsan → csak az utolsó kép jelenik meg; rajzolás után D, majd azonnal A → a rajz megvan; a mappát írásvédetté téve rajz + D → piros állapotsor, jel a böngészőben, bezáráskor az ablak nyitva marad.

- [ ] **Step 8: Commit** – `git commit -m "feat: non-blocking image navigation with prefetch and queued saves"`

### Task 4: Aktív marad az eszköz + beállítások

**Files:**
- Modify: `src/LabelForge.Tools/AnnotationCanvas.cs` (eszköz-visszaállítás a 539., 701., 1196., 1211. sor környékén; fogópont-átvétel a 437. sornál)
- Create: `src/LabelForge.App/Services/EditorPreferences.cs`
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs`, `src/LabelForge.App/MainWindow.xaml`, `Strings.hu.xaml`, `Strings.en.xaml`
- Test: `tests/LabelForge.App.Tests/EditorPreferencesTests.cs`

**Interfaces:**
- Produces:
  - `AnnotationCanvas.ResetToolAfterDrawProperty` (`bool`, alapérték `false`)
  - `event EventHandler<Annotation>? AnnotationCreated` az `AnnotationCanvas`-on – minden sikeresen létrejött alakzat után (pont, téglalap, kör, poligon, szabadkézi, vonallánc).
  - `public sealed class EditorPreferences { bool ResetToolAfterDraw; bool AskClassAfterDraw; static EditorPreferences Load(string path); void Save(string path); static string DefaultPath }` – `DefaultPath` = `%APPDATA%\LabelForge\editor.json`; hiányzó/sérült fájl → alapértékek.
  - `MainViewModel.ResetToolAfterDraw`, `MainViewModel.AskClassAfterDraw` (`bool`, változáskor mentés)

- [ ] **Step 1: Failing tesztek**

```csharp
[Fact] public void SaveThenLoad_RoundTrips()
{ var p = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json");
  new EditorPreferences { ResetToolAfterDraw = true, AskClassAfterDraw = true }.Save(p);
  var l = EditorPreferences.Load(p); Assert.True(l.ResetToolAfterDraw); Assert.True(l.AskClassAfterDraw); }

[Fact] public void Load_MissingOrCorrupt_ReturnsDefaults()
{ var p = Path.GetTempFileName(); File.WriteAllText(p, "{nope");
  Assert.False(EditorPreferences.Load(p).ResetToolAfterDraw);
  Assert.False(EditorPreferences.Load(p + ".missing").AskClassAfterDraw); }
```

- [ ] **Step 2: Futtatás, bukik → `EditorPreferences` megvalósítása (System.Text.Json) → futtatás, zöld.**

- [ ] **Step 3: Vászon** – a négy rajzolás utáni `ActiveTool = AnnotationTool.Select` helyére: `AnnotationCreated` kiváltása (ha jött létre alakzat), és csak `ResetToolAfterDraw` esetén vált Select-re. Fogópont-átvételnél (437. sor) a korábbi eszköz megjegyzése, egérfelengedéskor visszaállítása, ha `ResetToolAfterDraw` hamis.

- [ ] **Step 4: Bekötés** – `MainWindow.xaml`: `ResetToolAfterDraw="{Binding ResetToolAfterDraw}"` a vásznon; Nézet menü két bejelölhető eleme (`IsCheckable`, `IsChecked` kötés): kulcsok `Menu.ResetToolAfterDraw` („Eszköz visszaáll rajzolás után” / „Reset tool after drawing”), `Menu.AskClassAfterDraw` („Osztály kérése rajzolás után” / „Ask for class after drawing”). A `MainViewModel` indításkor `EditorPreferences.Load(DefaultPath)`, változáskor `Save`.

- [ ] **Step 5: Build + tesztek → PASS. Kézi ellenőrzés:** R, három doboz egymás után eszközváltás nélkül; fogópont húzása után az eszköz újra Téglalap; menüben bekapcsolva a régi viselkedés; újraindítás után a beállítás megmarad.

- [ ] **Step 6: Commit** – `git commit -m "feat: keep drawing tool active after each shape"`

### Task 5: Billentyűk – osztály átírása, nyíl- és Shift+D lapozás

**Files:**
- Modify: `src/LabelForge.Core/Annotations.cs` (`Annotation.Label` értesít)
- Modify: `src/LabelForge.Tools/AnnotationCanvas.cs` (`RelabelSelected`, `HasSelection`)
- Modify: `src/LabelForge.App/Services/IEditorView.cs`, `src/LabelForge.App/MainWindow.xaml.cs`, `src/LabelForge.App/MainWindow.xaml`
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs` (`HandleShortcut`), `src/LabelForge.App/ViewModels/DatasetViewModel.cs`
- Test: `tests/LabelForge.App.Tests/DatasetViewModelTests.cs`, `tests/LabelForge.Core.Tests/` (Label értesítés)

**Interfaces:**
- Produces:
  - `AnnotationCanvas.HasSelection` (`bool`), `AnnotationCanvas.RelabelSelected(string label, string colorHex)` – visszavonható (`SaveUndoState` előtte), újrarajzol, `Document.IsDirty = true`.
  - `IEditorView`: `bool HasSelection { get; }`, `void RelabelSelected(string label, string colorHex)`
  - `DatasetViewModel.NextUnlabeledCommand` – a jelenlegi utáni első `HasAnnotations == false` elemre lép a betöltött `Images`-ben; ha nincs, nem lép.

- [ ] **Step 1: Failing tesztek**

```csharp
// LabelForge.Core.Tests
[Fact] public void Label_RaisesPropertyChanged()
{ var a = new Annotation(); string? n = null; a.PropertyChanged += (_, e) => n = e.PropertyName;
  a.Label = "car"; Assert.Equal(nameof(Annotation.Label), n); }

// LabelForge.App.Tests / DatasetViewModelTests
[Fact] public void NextUnlabeled_SkipsLabelledImages()
{ var vm = LoadedVm(4); vm.Images[1].HasAnnotations = true; vm.Images[2].HasAnnotations = false;
  vm.NextUnlabeledCommand.Execute(null); Assert.Same(vm.Images[2], vm.SelectedImage); }

[Fact] public void NextUnlabeled_NoneLeft_StaysPut()
{ var vm = LoadedVm(2); vm.Images[1].HasAnnotations = true;
  vm.NextUnlabeledCommand.Execute(null); Assert.Same(vm.Images[0], vm.SelectedImage); }
```

- [ ] **Step 2: Futtatás, bukik → megvalósítás → futtatás, zöld.**

- [ ] **Step 3: `HandleShortcut`**
  - `D1`–`D9`: ha `Editor?.HasSelection == true` és van ilyen hotkeyű osztály → `Editor.RelabelSelected(cls.Name, cls.ColorHex)`, `Labels.RefreshCounts`, `UpdateTitle`; különben a mai viselkedés (aktív osztály).
  - `Left`/`Right`: ha `Editor?.HasSelection != true` → `Dataset.PreviousCommand`/`NextCommand`, `true`; különben `false` (a vászon mozgat).
  - `MainWindow.xaml`: `KeyBinding Modifiers="Shift" Key="D" Command="{Binding Dataset.NextUnlabeledCommand}"`.

- [ ] **Step 4: Build + összes teszt → PASS. Kézi ellenőrzés:** kijelölt doboz + 3 → osztály és szín változik, Ctrl+Z visszaállítja; kijelölés nélkül → nyíl lapoz; kijelöléssel → nyíl mozgat; Shift+D a következő címkézetlen képre ugrik; szövegmezőben gépelve egyik sem fut.

- [ ] **Step 5: Commit** – `git commit -m "feat: relabel selection with number keys, arrow and next-unlabeled navigation"`

### Task 6: Gyors osztályválasztó rajzolás után

**Files:**
- Modify: `src/LabelForge.App/ViewModels/MainViewModel.cs`, `src/LabelForge.App/MainWindow.xaml`, `src/LabelForge.App/MainWindow.xaml.cs`, `Strings.hu.xaml`, `Strings.en.xaml`

**Interfaces:**
- Consumes: `AnnotationCanvas.AnnotationCreated`, `MainViewModel.AskClassAfterDraw` (Task 4).
- Produces:
  - `MainViewModel.OnAnnotationCreated(Annotation a)` – ha `AskClassAfterDraw`: `ClassPickerTarget = a`, `ClassPickerFilter = ""`, `IsClassPickerOpen = true`.
  - `IsClassPickerOpen` (`bool`), `ClassPickerFilter` (`string`), `ClassPickerItems` (`ICollectionView` a `Labels.Classes`-on, név szerinti, kis-nagybetű-független „tartalmazza” szűrő).
  - `AssignPickedClassCommand(LabelClass)` – `ClassPickerTarget.Label/Color` beállítása, `Document.IsDirty = true`, `Redraw`, `Labels.RefreshCounts`, popup zárása.

- [ ] **Step 1: VM** – a fenti tagok; a `MainWindow.xaml.cs` a vászon `AnnotationCreated`-jét a `viewModel.OnAnnotationCreated`-re köti.

- [ ] **Step 2: Nézet** – `Popup` (`Placement="MousePoint"`, `StaysOpen="False"`, `IsOpen` TwoWay) a meglévő téma stílusaival: szűrő `TextBox` (megnyitáskor fókusz – code-behind, `Opened` esemény), alatta `ListBox` a `ClassPickerItems`-szel (szín + név + hotkey). Enter = az első/kijelölt elem, dupla kattintás = elem, szám = az adott hotkeyű osztály, Esc = bezár, az alakzat a rajzoláskori osztályt tartja. Kulcs: `ClassPicker.Filter` („Osztály keresése…” / „Search class…”).

- [ ] **Step 3: Build + összes teszt → PASS. Kézi ellenőrzés:** beállítás be → doboz után megjelenik a választó a kurzornál; „sze” + Enter → Személygépkocsi; Esc → marad az aktív osztály; beállítás ki → nem jelenik meg.

- [ ] **Step 4: Commit** – `git commit -m "feat: quick class picker after drawing"`
