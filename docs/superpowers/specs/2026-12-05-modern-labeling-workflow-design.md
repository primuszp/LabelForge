# LabelForge – modern, univerzális címkéző munkafolyamat

Dátum: 2026-12-05 · Állapot: jóváhagyásra vár

## Cél és miért

A LabelForge legyen modern, jól használható, univerzális képcímkéző: bármilyen képmappát megnyit, többféle címketípust és formátumot kezel. A felhasználó két fő panasza:

1. **Túl sok kattintás.** Minden kész alakzat után a vászon visszaáll Kijelölés eszközre (`AnnotationCanvas.cs`, több helyen `ActiveTool = AnnotationTool.Select`). Az osztályt előre, a panelen vagy 1–9 gombbal kell választani.
2. **Lassú képváltás.** `MainViewModel.NavigateToImageAsync` sorban fut: megvárja a mentést, betölti a címkefájlt, majd a teljes képet a UI szálon dekódolja (`LoadBitmap`, `BitmapCacheOption.OnLoad`). Nincs előtöltés.

Siker: egy tipikus mappán a felhasználó egérrel csak rajzol, minden más billentyűből megy, és a következő képre váltás azonnalinak érződik (cél: előtöltött képnél < 100 ms, amíg a kép látszik).

## Célok

- Gyors címkéző kör: rajzolás → osztály → következő kép, minimális kattintással.
- Azonnali képváltás: előtöltés, háttérben futó dekódolás és mentés.
- Munkaterület: mappa megnyitásakor a formátum és a címkekészlet automatikusan beáll, haladás látszik.
- Több címketípus: a meglévők mellé képszintű osztályozás, kulcspont, forgatott doboz, ecsetes maszk.
- Modern keret: parancspaletta, billentyű-segédlet, egységes (magyar/angol) szövegek, kezdőképernyő.

## Nem cél

- Többfelhasználós/szerveres működés, böngészős változat.
- Linux/macOS (a WPF marad, A irány).
- Videó címkézése.
- Új, általános exportformátum a meglévő YOLO/COCO/VOC mellé. Kivétel: a 3. fázis új címketípusainak saját exportjai (YOLO-OBB, YOLO-pose, COCO keypoints, YOLO-classification) részei a tervnek, mert nélkülük a típus nem használható. *(saját döntés)*

## Anti-célok (akkor is kudarc, ha „működik”)

- Adatvesztés: a háttérmentés soha nem nyelhet el hibát csendben, és képváltáskor nem veszhet el módosítás.
- A meglévő fájlformátumok (LabelMe JSON, HAWKwood maszk, COCO) megtörése vagy csendes átírása.
- Lassabb képváltás nagy (20+ MP) képeknél, mint ma.
- Olyan „modern” felület, ami több kattintást kér, mint a mostani.

## Megkötések

- WPF, .NET 10, CommunityToolkit.Mvvm; a most kialakított MVVM szerkezet (`MainViewModel` + panel-VM-ek, `IDialogService`, `IEditorView`) marad és erre épül.
- Rétegek maradnak: `LabelForge.Core` (modell), `LabelForge.Persistence` (formátumok, index), `LabelForge.Tools` (vászon), `LabelForge.ImageControl` (viewport), `LabelForge.App`.
- Meglévő projektfájl (`ProjectFile`: mappa, címkeosztályok, AI-leképezések) bővül, visszafelé kompatibilisen.
- Minden fázis után működő, kiadható app.

## Megfontolt utak

| Út | Mit ad | Mibe kerül |
|---|---|---|
| **A) WPF továbbfejlesztése** (választott) | Meglévő modell, formátumok, AI, vászon marad; fázisonként működő app | Csak Windows |
| B) Avalonia új felület | Cross-platform, modernebb vezérlők | Vászon (~1700 sor) és minden panel újraírása, hetekig nincs kész app |
| C) Böngészős app | Többfelhasználós, telepítés nélkül | Szinte nulláról, szerver kell |

A felhasználó az A-t választotta: a két fő panasz munkafolyamat-probléma, nem technológiai.

## Terv fázisokban

### 1. fázis – Gyors címkéző kör (a két panasz)

**Aktív marad az eszköz.** Rajzolás után az eszköz nem vált Kijelölésre. Esc vagy V vált vissza. Kijelölni rajzoló eszközzel is lehet meglévő alakzat fogópontjára kattintva (ez ma is így működik). Beállítás: „Eszköz visszaáll rajzolás után” (alapból ki).

**Osztály gyorsan.**
- A számbillentyűk az osztályok saját `HotKey` értékét használják (ma is így van, `ProjectLabelClass.HotKey`); hotkey nélküli osztály a lista szerinti első szabad számot kapja. Rajzolás előtt az aktív osztályt állítja (ma is), kijelölt alakzaton **átírja az osztályát**. *(saját döntés)*
- Rajzolás után opcionálisan gyors osztályválasztó jelenik meg a kurzornál (szűrhető lista, Enter/szám), beállítás: „Osztály kérése rajzolás után” (alapból ki).

**Képváltás billentyűvel.** A/D már működik (`MainViewModel.HandleShortcut`). Új: → / ← ugyanígy, ha nincs kijelölt alakzat (kijelöltnél a nyilak mozgatnak, ahogy ma); Shift+D: következő *címkézetlen* kép.

**Azonnali képváltás.**
- Képdekódolás háttérszálon (`BitmapFrame`/`BitmapImage` + `Freeze`), a UI csak a kész képet kapja.
- Előtöltés: az aktuális kép ±2 szomszédja (a böngésző sorrendjében) dekódolva LRU-gyorsítótárba (méret: 5 kép; beállítható felső memóriakorlát).
- A címkefájl betöltése is előtöltődik.
- Mentés nem blokkolja a váltást: a régi dokumentum pillanatképe sorba kerül egy egyszálú mentési sorba; hiba esetén az állapotsor piros jelzést ad, a kép „nem mentett” jelet kap a böngészőben, és újrapróbálható. Bezáráskor a sor kiürül (a `PrepareCloseAsync` megvárja).
- Gyors egymás utáni váltásnál csak az utolsó kért kép töltődik be (a köztes kérések törlődnek).

### 2. fázis – Munkaterület (univerzális mappakezelés)

- **Kezdőképernyő:** legutóbbi munkaterületek (név, mappa, haladás %), „Mappa megnyitása”, „COCO adathalmaz megnyitása”.
- **Formátum felismerése** mappa megnyitásakor: LabelMe JSON, HAWKwood mellékfájlok, COCO `annotations.json`, YOLO `labels/*.txt` + `classes.txt`/`data.yaml`. Ha több is van, a felhasználó választ; az eredmény a projektfájlba kerül.
- **YOLO olvasás és helyben mentés** detect és seg változatra (új tároló a Persistence-ben, az `IAnnotationStorePlugin` mintájára); OBB és pose a 3. fázisban. Osztályindexek stabilak: YOLO munkaterületen új osztály csak a lista végére kerülhet, átnevezni szabad, törölni/átrendezni nem (a felület letiltja, magyarázattal). *(saját döntés)*
- **Címkekészlet** a talált címkékből automatikusan (ahogy a COCO-nál ma), szerkeszthető, projektfájlban tárolva.
- **Haladás:** a böngészőben képenként állapot (nincs címke / címkézett / ellenőrzött / nem mentett). Ez nézet a meglévő adatokon: címkeszám + `WorkflowStatus` (Reviewed/Approved = ellenőrzött) + a mentési sor memóriabeli „nem mentett” jelzője; új tárolás nem kell. *(saját döntés)* mappánként és összesen számláló. Szűrés állapotra (ma: hónap + review-állapot).
- Almappák fa nézetben (ma csoportosított lista).

### 3. fázis – Új címketípusok

Javasolt sorrend (érték/költség szerint):

1. **Képszintű osztályozás:** egy vagy több címke a teljes képre, billentyűvel (pl. Shift+1–9). Tárolás: `ImageDocument` szinten; LabelMe `flags`, COCO-ban kategória-attribútum, YOLO-classification mappaexport.
2. **Forgatott doboz (OBB):** új `RotatedRectangleShape` (közép, méret, szög), forgató fogópont. Export: YOLO-OBB, COCO-ban poligonként.
3. **Kulcspontok / csontváz:** osztályonként definiált pontlista és élek; rajzolás pontonként sorban, láthatósági jelző. Export: COCO keypoints, YOLO-pose.
4. **Ecsetes maszk:** ecset/radír eszköz, amelynek vonása **poligonná alakul** (hozzáad a kijelölt poligonhoz / kivon belőle); nincs új raszteres alakzat a modellben. Finom pixelrészletek elsimulhatnak – ez elfogadott. *(felhasználó döntése)*

Minden új típus: Core modell + vászon eszköz + legalább egy formátum oda-vissza + exportálók frissítése + teszt.

**Ha a munkaterület formátuma nem tudja tárolni a típust** (pl. képszintű címke vagy kulcspont YOLO-detect, VOC vagy HAWKwood mappán): a kép mellé **LabelMe JSON tartalékfájl** kerül, amely a teljes dokumentumot tartalmazza; betöltéskor ez elsőbbséget kap az eredeti formátummal szemben, és az eredeti formátum a saját részét változatlanul írja tovább. A felület jelzi, hogy a képhez tartalékfájl tartozik. Ehhez a tárolók megadják, mely típusokat tudják tárolni (képességjelző az `IAnnotationStorePlugin`-on). *(felhasználó döntése)*

### 4. fázis – Modern keret

- **Parancspaletta** (Ctrl+K): minden parancs kereshetően, billentyűvel együtt.
- **Billentyű-segédlet** (?): átfedő lap az összes gyorsbillentyűvel.
- **Egységes szövegek:** minden UI szöveg a `LocalizationService`-en át (ma vannak beégetett angol/magyar szövegek, pl. „Open an image to start annotating”).
- **Kompakt elrendezés:** összecsukható oldalsávok, a vászon kapja a helyet; eszköztár ikonok tooltippel és billentyűvel.
- **Visszajelzés:** nem blokkoló értesítések (toast) MessageBox helyett, ahol nem kell döntés.

## Tervezési hatókör

Az 1. fázis kerül részletes megvalósítási tervbe; a 2–4. fázis mindegyike saját tervet kap, amikor sorra kerül. *(saját döntés)*

## Ami a megvalósítóra marad

- Gyorsítótár- és mentési sor pontos API-ja, osztályok elnevezése.
- A gyors osztályválasztó vizuális kialakítása a meglévő témán (`Themes/`) belül.
- Hogyan jelenik meg a fa nézet a `DatasetBrowserPanel`-ben.
- Tesztek: VM-szintű tesztek (előtöltés, mentési sor, formátumfelismerés) a Persistence-tesztek mintájára.
