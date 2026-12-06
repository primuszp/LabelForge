# 4. fázis – Modern keret

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** A LabelForge kapjon:
- parancspalettát (Ctrl+K),
- billentyű-segédletet (F1 / `?`),
- egységesen fordított szövegeket,
- nem blokkoló értesítéseket,
- és kompaktabb, megjegyzett elrendezést.

**Architecture:**
- **A menü az egyetlen forrás.** A paletta és a segédlet a főmenüből épül (fejléc, `InputGestureText`, parancs), így nincs második parancslista, amit karban kellene tartani. A segédletbe ezen felül egy rögzített lista kerül a vászon menün kívüli gesztusairól.
- **Toastok:** a `DialogService.ShowMessage` mostantól toastot mutat MessageBox helyett, így a nézetmodellek hívásai változatlanok maradnak. A döntést kérő `AskYesNoCancel` modális marad.
- **A szövegek egységességét teszt őrzi:**
  - a két nyelvi fájl kulcsai egyeznek;
  - minden hivatkozott kulcs létezik;
  - a XAML-ben nincs beégetett felirat.

**Tech Stack:** WPF .NET 10, CommunityToolkit.Mvvm, xUnit. Új függőség nincs.

**Spec:** `docs/superpowers/specs/2026-12-05-modern-labeling-workflow-design.md` (4. fázis).

## Global Constraints

- „**Parancspaletta** (Ctrl+K): minden parancs kereshetően, billentyűvel együtt.”
- „**Billentyű-segédlet** (?): átfedő lap az összes gyorsbillentyűvel.”
- „**Egységes szövegek:** minden UI szöveg a `LocalizationService`-en át (ma vannak beégetett angol/magyar szövegek, pl. „Open an image to start annotating”).”
- „**Kompakt elrendezés:** összecsukható oldalsávok, a vászon kapja a helyet; eszköztár ikonok tooltippel és billentyűvel.”
- „**Visszajelzés:** nem blokkoló értesítések (toast) MessageBox helyett, ahol nem kell döntés.”
- Anti-cél: „Olyan „modern” felület, ami több kattintást kér, mint a mostani.”
- Új UI-szöveg mindkét nyelvi fájlba kerül (`Strings.hu.xaml`, `Strings.en.xaml`). A nézetek `{DynamicResource}`-ot, a nézetmodellek `Localize(key, fallback)`-ot, a dialógusok kódja `TryFindResource`-ot használnak.
- A commitokban nincs Co-Authored-By sor.
- Build/teszt: `cd C:/Users/primuszpeter/AppData/Local/Temp/claude/s/433981838844/scratchpad && dotnet test D:/Repositories/Primusz/LabelForge/LabelForge.slnx`.

## Rögzített döntések *(saját döntés)*

- **A paletta forrása a főmenü:**
  - Minden levél-`MenuItem` bejegyzés lesz:
    - cím: a fejléc szövege;
    - csoport: a felső menü fejléce;
    - gesztus: az `InputGestureText`;
    - művelet: parancs a paraméterével, vagy az `IsCheckable` elemnél `IsChecked` váltása.
  - A tiltott parancs (`CanExecute` false) látszik a listában, de Enterre nem fut le.
  - Ami ma csak billentyűvel érhető el, az menüpontot kap, hogy a palettában is szerepeljen:
    - előző / következő kép: A / D;
    - következő címkézetlen: Shift+D;
    - felülvizsgálati állapotok: Alt+1–4.
- **Keresés:** kis- és nagybetűre, valamint ékezetre érzéketlen.
  - Sorrend: előtagos találat, utána szókezdő, végül részsztring.
  - Egyenlő helyezésnél a menü sorrendje dönt.
  - Üres keresés esetén a teljes lista jelenik meg a menü sorrendjében.
- **A segédlet megnyitása:** F1 és a `?` karakter, a `PreviewTextInput`-ból, így magyar billentyűzeten is működik. Bezárás: Esc, F1 vagy `?`.
- **A segédlet tartalma:**
  - a gesztussal rendelkező menübejegyzések, menücsoportonként;
  - egy „Vászon” csoport rögzített listával: A/D, ←/→, Shift+D, 1–9, Shift+1–9, Esc, Enter, Backspace, Del, Ctrl+D, nyilak, Shift+nyilak, kulcspontnál `N` és Ctrl+kattintás, Shift+görgő, szóköz+húzás.
- **Toastok:**
  - Időtartam: információ 4 mp, figyelmeztetés 8 mp. A hiba addig marad, amíg a felhasználó be nem zárja (✕).
  - Egyszerre legfeljebb 4 látszik, újabbnál a legrégebbi tűnik el.
  - Az ablak jobb alsó sarkában jelennek meg, az állapotsor felett.
- **Ami modális marad:**
  - a modális dialógusok saját belső üzenetei (AutoLabel, Export, Import), mert a főablak toastja a dialógus mögött lenne;
  - minden `AskYesNoCancel`.
- **Panelek:**
  - Ctrl+B: adathalmaz-panel be/ki.
  - Ctrl+I: inspector be/ki.
  - Mindkét állapot megmarad az `editor.json`-ban (`EditorPreferences`).
  - Régi fájl, amelyben ezek a mezők nincsenek: mindkét panel látszik.
- **Eszköztár-tooltip:** a szerszám neve, mellette halványan a billentyű (pl. „Téglalap  R”). Két `Run`-ból áll, a szöveg a meglévő `Tool.*` kulcsokból jön.
- **Az őrző teszt hatóköre:**
  - XAML: a `Text`, `Content`, `ToolTip`, `Header` és `Title` attribútumok.
  - Kivételek:
    - csak jelekből, számokból vagy szóközből álló értékek (pl. `✕`, `…`, `0`);
    - egy explicit lista tulajdonnevekkel és mintaadattal (`LabelForge`, `YOLO ONNX`, `SAM3 API`, `Height`, az AutoLabel osztálynév-mintája és a séma tooltip-mintái).
  - C#: literális első argumentum a `ShowMessage(`, `AskYesNoCancel(`, `OpenFolder(` és `MessageBox.Show(this, ` hívásokban.

## Review Focus

1. **Nyelvváltás menet közben:** a palettán és a segédleten a következő megnyitáskor már az új nyelv látszik, mert a lista minden megnyitáskor a menüből épül (→ 3. feladat: a bejegyzés címe a menü aktuális fejlécéből jön, nem gyorsítótárból).
2. **Tiltott parancs a palettán:** nyitott kép nélkül a „Mentés” Enterre nem fut le, és nem dob kivételt (→ 3. feladat teszt).
3. **Toastáradat:** egy hibás mappa 30 hibaüzenete nem tölti meg a képernyőt, legfeljebb 4 toast látszik (→ 2. feladat teszt).
4. **Ékezet a keresésben:** a „mentes” keresés megtalálja a „Mentés” menüpontot (→ 3. feladat teszt).
5. **Régi `editor.json`:** a panelmezők nélküli fájllal mindkét panel látszik (→ 5. feladat teszt).

---

### Task 1: Szövegek – őrző teszt és teljes átállás

**Files:**
- Create: `tests/LabelForge.App.Tests/LocalizationCoverageTests.cs`
- Modify:
  - minden XAML-fájl a `src/LabelForge.App` alatt, amelyben beégetett felirat van: `MainWindow.xaml`, `Controls/*.xaml`, `Dialogs/*.xaml`;
  - a beégetett C# üzenetek: `ViewModels/MainViewModel.cs`, `ViewModels/LabelClassesViewModel.cs`, `ViewModels/DatasetViewModel.cs` (a hónap- és állapotszűrő feliratai), `Dialogs/*.xaml.cs`;
  - `Localization/Strings.hu.xaml`, `Strings.en.xaml`.

**Interfaces:**
- Produces: az új kulcsok a meglévő névterek szerint: `Menu.*`, `Action.*`, `Panel.*`, `Dialog.<Név>.*`, `Message.*`, `Filter.*`. Az implementáló választja a pontos neveket. A meglévő kulcsokat nem nevezi át.

- [ ] **Step 1: Failing tests** (`LocalizationCoverageTests`). A repo gyökerét a tesztszerelvénytől felfelé haladva a `LabelForge.slnx` alapján keresi meg.
  - `LanguageFiles_HaveSameKeys`: a `Strings.hu.xaml` és a `Strings.en.xaml` `x:Key` halmaza azonos. Hiba esetén a különbséget írja ki.
  - `EveryReferencedKey_Exists`: minden `{DynamicResource X}`, ahol X-ben van pont, és nem `Brush`/`Style`/`Color`/`Font` végű, továbbá minden `Localize("X"` és `TryFindResource("X"` szerepel a magyar fájlban.
  - `Xaml_HasNoHardcodedText`: a fenti szabály szerint az összes XAML-ben. Hiba esetén `fájl:sor: érték` listát ad.
  - `CSharp_DialogCallsHaveNoLiteralText`: a fenti C#-minták szerint.
- [ ] **Step 2: Futtasd** → FAIL. A `Xaml_HasNoHardcodedText` kb. 150 találatot listáz (mai állapot), a C#-teszt kb. 30-at.
- [ ] **Step 3: Állítsd át** a listázott helyeket kulcsokra. Minden új kulcs mindkét nyelvi fájlba kerül; a magyar szöveg ékezetes (a mai „Kereses fajlnev alapjan” → „Keresés fájlnév alapján”). A `DatasetViewModel` szűrőfeliratai `Localize`-on át készülnek.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot, és válts nyelvet. A menü, a panelek és a dialógusok szövege angolra vált.
- [ ] **Step 5: Commit** `feat: every UI string goes through the language files, guarded by a test`

### Task 2: Toast értesítések

**Files:**
- Create: `src/LabelForge.App/ViewModels/ToastsViewModel.cs`
- Modify: `Services/DialogService.cs` (`ShowMessage`), `MainViewModel.cs` (a `ToastsViewModel` példány kiajánlása), `MainWindow.xaml` és `.xaml.cs` (átfedés és időzítő), nyelvi fájlok
- Test: `tests/LabelForge.App.Tests/ToastsViewModelTests.cs`

**Interfaces:**
- Produces:
  - `sealed record Toast(string Text, MessageKind Kind, DateTime? ExpiresAt)`.
  - `sealed class ToastsViewModel`:
    - `ObservableCollection<Toast> Items`;
    - `void Show(string text, MessageKind kind, DateTime now)`;
    - `void Dismiss(Toast toast)`;
    - `void Expire(DateTime now)`.
    - Időtartam és felső korlát a Rögzített döntések szerint. A hiba `ExpiresAt` értéke null.
  - `MainViewModel.Toasts`: `ToastsViewModel`.
  - A `DialogService` a konstruktorban kapja a `ToastsViewModel`-t. A `ShowMessage(text, title, kind)` a `Toasts.Show(text, kind, DateTime.UtcNow)`-t hívja, a `title`-t figyelmen kívül hagyja (a toast cím nélküli).
- [ ] **Step 1: Failing tests:**
  - `Show_Info_ExpiresAfterFourSeconds`: `Show(…, Information, t0)`, majd `Expire(t0+3s)` → 1 elem; `Expire(t0+4s)` → 0.
  - `Show_Error_NeverExpires`: `Expire(t0+1h)` → 1 elem; `Dismiss` → 0.
  - `Show_Fifth_DropsOldest`: 5 hívás → 4 elem, az első szöveg nincs köztük.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - Az átfedés egy `ItemsControl` a `Toasts.Items` fölött, jobb alsó sarokban.
  - Színes bal szegély jelzi a fajtát, ✕ gomb `Dismiss`-szel.
  - Egy `DispatcherTimer` 500 ms-onként `Expire(DateTime.UtcNow)`-t hív.
  - Új szöveg: `Toast.Close` („Bezárás” / „Close”).
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot, és nyitott kép nélkül nyomj Ctrl+S-t. Toast jelenik meg, MessageBox nem.
- [ ] **Step 5: Commit** `feat: non-blocking toasts instead of message boxes`

### Task 3: Parancspaletta (Ctrl+K)

**Files:**
- Create: `src/LabelForge.App/Services/CommandPalette.cs` (bejegyzés, szűrés, menüből építés), `src/LabelForge.App/Controls/CommandPalettePopup.xaml(.cs)`
- Modify: `MainWindow.xaml` (az új menüpontok, a popup elhelyezése, `KeyBinding` Ctrl+K), `MainWindow.xaml.cs`, `MainViewModel.cs` (`IsCommandPaletteOpen`), nyelvi fájlok
- Test: `tests/LabelForge.App.Tests/CommandPaletteTests.cs`

**Interfaces:**
- Produces:
  - `sealed record PaletteEntry(string Title, string Group, string Gesture, Action Execute, Func<bool> CanExecute)`.
  - `static class CommandPalette`:
    - `IReadOnlyList<PaletteEntry> Filter(IReadOnlyList<PaletteEntry> entries, string query)`: a sorrend a Rögzített döntések szerint. Az ékezetet `NormalizationForm.FormD` bontással és a nem-szóköz jelek elhagyásával távolítja el.
    - `IReadOnlyList<PaletteEntry> FromMenu(ItemsControl menu)`: a levél-`MenuItem`-ekből. Szeparátort és almenüt tartalmazó elemet nem ad vissza. A `Header` stringként vagy `ToString()`-ként kerül be.
  - `bool MainViewModel.IsCommandPaletteOpen` (megfigyelhető).
  - Új menüpontok:
    - Nézet menü: `Action.PreviousImage` (A), `Action.NextImage` (D), `Action.NextUnlabeled` (Shift+D) → `Dataset.PreviousCommand`, `Dataset.NextCommand`, `Dataset.NextUnlabeledCommand`.
    - Szerkesztés menü: `Review.Pending` (Alt+1), `Review.Reviewed` (Alt+2), `Review.Approved` (Alt+3), `Review.Rejected` (Alt+4) → `SetReviewStatusCommand`. Ha ezek a kulcsok már léteznek, azokat használd.
    - Nézet menü: `Action.CommandPalette` (Ctrl+K).
  - Új szövegek: `Palette.Placeholder` („Parancs keresése…” / „Search commands…”), `Palette.Empty` („Nincs találat” / „No match”).

- [ ] **Step 1: Failing tests** (`CommandPaletteTests`; a `PaletteEntry`-ket kézzel építsd fel, a `FromMenu`-t STA szálon, a `CanvasDraftTests.OnSta` mintáján):
  - `Filter_Empty_ReturnsAllInOrder`.
  - `Filter_PrefixBeforeWordStartBeforeSubstring`: a „Mentés másként”, „Projekt mentése”, „Automentés” bejegyzésekre a „ment” keresés ugyanezt a sorrendet adja.
  - `Filter_IgnoresCaseAndAccents`: a „mentes” megtalálja a „Mentés” bejegyzést.
  - `Filter_NoMatch_Empty`.
  - `FromMenu_ReadsLeavesWithGroupAndGesture`: egy `Menu`, benne „File” → [„Open” (Ctrl+O, parancs), `Separator`, „Recent” → [„a.png”]] → 2 bejegyzés:
    - („Open”, „File”, „Ctrl+O”);
    - („a.png”, „File”, „”).
  - `FromMenu_DisabledCommand_CanExecuteFalse`: egy `RelayCommand(() => {}, () => false)` → `CanExecute()` false.
  - `FromMenu_Checkable_TogglesIsChecked`: `IsCheckable` elem → `Execute()` után `IsChecked` megfordul.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - **Popup:** a gyors osztályválasztó (`ClassPicker*` a `MainWindow`-ban) mintáján: szűrőmező, lista, fókusz a megnyitáskor. Soronként a cím, a csoport halványan, a gesztus jobbra igazítva.
  - **Billentyűk:**
    - ↑ / ↓: választás.
    - Enter: a kijelölt (vagy az első) bejegyzés `CanExecute()` esetén zár és futtat.
    - Esc: zár.
  - **Ctrl+K:**
    - Megnyitáskor a lista `CommandPalette.FromMenu(MainMenu)`-ből épül, így mindig a menü aktuális fejléceiből és nyelvén.
    - A `MainWindow.OnPreviewKeyDown` korai kilépése (szövegmező, nyitott választó) a palettát is fedi: nyitott palettánál a szimpla billentyűk nem futnak le.
  - **Futtatás:** a parancs a popup bezárása után, `Dispatcher.BeginInvoke`-kal fusson, hogy egy dialógust nyitó parancs ne a popup alatt induljon.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot. Kézi ellenőrzés:
  - Ctrl+K, „ment”, Enter → mentés;
  - Ctrl+K, „pol”, Enter → poligon eszköz;
  - nyelvváltás után Ctrl+K → angol címek.
- [ ] **Step 5: Commit** `feat: command palette built from the main menu`

### Task 4: Billentyű-segédlet (F1 / ?)

**Files:**
- Create: `src/LabelForge.App/Controls/ShortcutSheet.xaml(.cs)`
- Modify: `Services/CommandPalette.cs` (`ShortcutSheet.Build`), `MainWindow.xaml(.cs)` (átfedés, F1, `PreviewTextInput`), `MainViewModel.cs` (`IsShortcutSheetOpen`), nyelvi fájlok
- Test: `tests/LabelForge.App.Tests/CommandPaletteTests.cs`

**Interfaces:**
- Consumes: `PaletteEntry`, `CommandPalette.FromMenu` (3. feladat).
- Produces:
  - `sealed record ShortcutGroup(string Title, IReadOnlyList<(string Gesture, string Text)> Items)`.
  - `static IReadOnlyList<ShortcutGroup> ShortcutSheet.Build(IReadOnlyList<PaletteEntry> entries, Func<string, string> localize)`:
    - a gesztussal rendelkező bejegyzések a menü csoportjai szerint, a menü sorrendjében;
    - utolsó csoportként a „Vászon” (`Help.CanvasGroup`) a rögzített listával. A lista elemei `(gesztus, kulcs)` párok `Help.*` kulcsokkal, a `localize` oldja fel őket.
  - `bool MainViewModel.IsShortcutSheetOpen`.
  - Új szövegek:
    - `Help.Title`: „Billentyűparancsok” / „Keyboard shortcuts”
    - `Help.CanvasGroup`: „Vászon” / „Canvas”
    - a rögzített lista `Help.*` kulcsai, mindkét nyelven.
- [ ] **Step 1: Failing tests:**
  - `Build_KeepsOnlyEntriesWithGesture_GroupedInMenuOrder`: 3 bejegyzés („File”: „Open” Ctrl+O; „File”: „Recent” gesztus nélkül; „Edit”: „Undo” Ctrl+Z) → az első két csoport [„File”: (Ctrl+O, „Open”)], [„Edit”: (Ctrl+Z, „Undo”)].
  - `Build_EndsWithCanvasGroup`: az utolsó csoport címe `localize("Help.CanvasGroup")`, és tartalmazza a `("Shift+D", …)` és a `("N", …)` sort.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - **Átfedés:** a vászon fölött, félig áttetsző háttérrel. A csoportok oszlopokban (`WrapPanel`); soronként a gesztus kiemelt dobozban, mellette a szöveg.
  - **Nyitás és zárás:** F1, valamint a `PreviewTextInput` `?` karaktere szövegmezőn kívül (`e.Text == "?"`). Esc és újabb F1 vagy `?` zárja.
  - **Tartalom:** megnyitáskor a `ShortcutSheet.Build(CommandPalette.FromMenu(MainMenu), key => Localize(key))` hívásból épül.
  - **Menü:** `Action.Shortcuts` menüpont (F1) a Nézet menüben.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot. Kézi ellenőrzés: magyar billentyűzeten Shift+, (`?`) nyitja, Esc zárja.
- [ ] **Step 5: Commit** `feat: keyboard shortcut sheet from the menu plus canvas gestures`

### Task 5: Kompakt elrendezés

**Files:**
- Modify: `Services/EditorPreferences.cs`, `MainViewModel.cs` (panelállapot betöltése és mentése), `MainWindow.xaml` (Ctrl+B, Ctrl+I `KeyBinding`, menü-gesztusok, eszköztár-tooltipek)
- Test: `tests/LabelForge.App.Tests/EditorPreferencesTests.cs`

**Interfaces:**
- Produces: `EditorPreferences.ShowDatasetPanel` és `ShowInspector` (bool, alapból true). A `MainViewModel` indításkor ezekből állítja az `IsDatasetPanelVisible` és `IsInspectorVisible` értékét, váltáskor a meglévő `SavePreferences()`-szel ment.
- [ ] **Step 1: Failing tests:**
  - `Panels_RoundTrip`: `ShowDatasetPanel = false`, `ShowInspector = false` mentés után visszatöltve is false.
  - `Panels_OldFileWithoutFields_DefaultVisible`: a `{"ResetToolAfterDraw":true}` fájlból betöltve mindkettő true.
- [ ] **Step 2: Futtasd** → FAIL.
- [ ] **Step 3: Valósítsd meg:**
  - **Billentyűk:** Ctrl+B → `ToggleDatasetPanelCommand`, Ctrl+I → `ToggleInspectorCommand`. A két menüpont `InputGestureText`-et kap, így a paletta és a segédlet is mutatja.
  - **Tooltipek:** minden eszköztár-rádiógomb tooltipje két `Run`: a `Tool.*` név, utána halványan a billentyű (V, R, E, P, B, L, O, T, K, M, Shift+M).
  - **Mentés:** a `SavePreferences()` a panelállapotot is írja.
- [ ] **Step 4: Futtasd** az összes tesztet → PASS. Indítsd el az appot. Kézi ellenőrzés: Ctrl+B és Ctrl+I elrejti a paneleket, a vászon kitölti a helyet, újraindítás után is rejtve maradnak. Az eszköztár tooltipjein ott a billentyű.
- [ ] **Step 5: Commit** `feat: remembered collapsible panels and toolbar tooltips with keys`
