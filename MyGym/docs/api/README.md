# MyGym API

[OpenAPI 0.7.0](openapi.yaml) opisuje rozhranie `/v1`. Projekt `MyGym.Api` je server v ASP.NET Core 10. Obsluhuje registráciu, overenie e-mailu, opravu adresy pred overením, prihlásenie, obnovu relácie, odhlásenie a zmenu hesla. Po prihlásení poskytne aj profil, dostupné fitká, aktívne fitko, tému a údaje na Domov. Existujúce obrazovky volajú aplikačné rozhrania cez REST adaptér.

`GET /v1/me/progress` vráti [mapu svalových partií a zbierku trofejí](../../../navrh/vizualy/profil-trofeje/README.md) prihláseného používateľa. Identita sa preberá z relácie aj v trénerskom režime. Dáta zahŕňajú dokončené tréningy vlastníka zo všetkých fitiek. Z cudzích účtov sa vracia iba agregovaná vzácnosť. Pri menej než desiatich cvičiacich je `communityPercent` rovné `null`.

`GET /v1/gyms` vracia aj voliteľné `weeklyOpeningHours` pre každú prevádzku. Časy sú v minútach od polnoci a deň sa určuje podľa `timeZoneId` fitka. Interval cez polnoc tvorí koniec prvého dňa do 1440 a pokračovanie ďalšieho dňa od 0. Pri chýbajúcom rozpise Domov zobrazí „Hodiny nezadané“. Lokálne demo používa ukážkové hodiny podľa existujúcej natívnej aplikácie Android.

Téma fitka v `GET /v1/gyms/{gymId}/theme` môže mať samostatné hodnoty `cardRadius` a `buttonRadius` od 0 do 32 dp. Predvolená téma používa 18 dp pre karty a 14 dp pre tlačidlá. Pri staršej vlastnej téme sa použije uložená hodnota `radius`. Zmenu zapisuje `PUT /v1/gyms/{gymId}/theme` s oprávnením `ThemeManage` alebo `Admin`, aktuálnou verziou v `If-Match` a identifikátorom požiadavky v `Idempotency-Key`.

Voliteľný objekt `buttons` obsahuje farby `light.background`, `light.text`, `dark.background` a `dark.text` v tvare `#RRGGBB`. Pri chýbajúcej farbe sa použije zodpovedajúca hodnota z palety fitka. Pri vynechaní celého objektu v zápise zostane uložené nastavenie dostupné starším klientom. Prázdny objekt obnoví predvolené farby.

`GET /v1/gyms` môže vrátiť `pickerColors.light` a `pickerColors.dark` s farbami z témy fitka pre jeho dlaždicu vo výbere. Pri chýbajúcich farbách klient použije paletu MyGym. Čítanie úplnej témy cez `/v1/gyms/{gymId}/theme` vyžaduje schválený prístup do fitka.

Téma fitka má voliteľný objekt `cardOutline` s vlastnosťami `enabled`, `lightColor` a `darkColor`. Hodnota `enabled` zapne alebo vypne obrysy kariet. Pri `null` sa použije predvolený vzhľad príslušnej obrazovky. Voliteľné farby majú tvar `#RRGGBB` a pri chýbajúcej farbe sa použije `border` z danej palety. Starší klient môže pri ukladaní `cardOutline` vynechať, pričom uložené nastavenie sa zachová. Objekt `{}` obnoví predvolený režim a farby.

Pre schválených členov vracia `GET /v1/gyms` voliteľný `announcement`. Nastavenie `MyGym:GymAnnouncements:<gymId>` obsahuje nadpis `Title`, voliteľný text `Message` a adresu grafiky `ImageUrl`. Adresa môže byť verejné HTTPS URL alebo cesta ako `/gym-banners/oznam.jpg` k súboru v `MyGym.Api/wwwroot/gym-banners`. Pri `ImageOnly: true` sa hotový obrázok zobrazuje v celej ploche bannera. Na hotovú grafiku je vhodný nepriehľadný JPG s pomerom 2,6 : 1. Nadpis a správa slúžia čítačke obrazovky a zobrazia sa pri chýbajúcom obrázku. Prázdny nadpis skryje banner. Vianočný banner je nakonfigurovaný v `MyGym.Api/appsettings.Development.json`.

Karta Dnešný tréning číta vlastné a pridelené plány cez `GET /v1/users/{ownerId}/plans`. Pri spustení server overí oprávnenie na tréning v aktívnom fitku a poskytne históriu na predvyplnenie série. Výber cviku využíva katalóg fitka. Rozpracovaný tréning sa uchováva v databáze klienta. Pri dokončení klient odošle potvrdené série a identifikátor operácie na `POST /v1/workouts/complete` alebo `POST /v1/me/finish-workout-and-switch-gym`. Server overí autora, oprávnenie k účtu a fitku a uloží výsledok s potvrdením v jednej transakcii. Opakované podanie rovnakej operácie vráti pôvodné potvrdenie.

Domov a Tréning čítajú zhodné odporúčania a dátumy z `GET /v1/users/{ownerId}/plan-overview?gymId=…`. Server zohľadňuje aktívne priradenia trénera, dostupné cviky a 12 posledných odcvičených tréningov za najviac 42 dní. `GET /v1/gyms` pre schváleného člena vráti aj súradnice vstupu, ak sú pre fitko nakonfigurované `MyGym:GymLocations:<gymId>` s hodnotami `Latitude` a `Longitude` v desatinných stupňoch. Aplikácia počíta vzdialenosť na zariadení. Pri otvorení do 200 metrov a pred prvou potvrdenou návštevou v miestny deň môže zobraziť existujúci vstupný panel.

## Lokálne spustenie

Spusti z koreňa solution. Vývojový profil počúva na `127.0.0.1:8123` a `/health` vráti stav servera. Databáza je predvolene v `MyGym.Api/.build/data`. Cestu možno nastaviť konfiguráciou `MyGym:DataDirectory`.

```powershell
dotnet run --project MyGym.Api/MyGym.Api.csproj
```

Pre fyzický Android pripojený cez ADB spusti v druhom termináli:

```powershell
adb reverse tcp:8123 tcp:8123
dotnet build MyGym/MyGym.csproj -f net10.0-android -c Debug -r android-arm64 -p:MyGymDataMode=LocalApi -p:EmbedAssembliesIntoApk=true
adb install -r MyGym/bin/Debug/net10.0-android/android-arm64/com.companyname.mygym.localapi-Signed.apk
```

`MyGym Local` je samostatná vývojová aplikácia. Volá `http://127.0.0.1:8123/v1/` a má vlastný SecureStorage aj databázu rozpracovaných tréningov. ADB presmeruje spojenie z telefónu na vývojový počítač. HTTP je v klientovi povolené pre loopback v tomto režime. [Android konfigurácia siete](https://developer.android.com/privacy-and-security/security-config)

Server v režime `Development` má rovnaké ukážkové účty ako demo aplikácia. Martin sa prihlási cez `martin@example.test` s heslom `MyGym-demo-26`. Nové registrácie sa ukladajú do serverovej databázy. Aplikácia MyGym Local používa simulované overenie, obnovu hesla a prihlásenie cez poskytovateľov. [Ukážkové účty](../demo.md#demo-účty)

## Základ pre ďalšie časti

- `MyGym.Api` mapuje verziované HTTP trasy a overuje bearer token. Úložisko identít zdieľa databázové migrácie a existujúce pravidlá účtov. Pri volaní služieb fitka vychádza identita z overeného tokenu. [Autentifikácia ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/security?view=aspnetcore-10.0)
- Prístupový token platí 15 minút. Obnovovací token sa pri použití rotuje a relácia má maximálnu dĺžku 14 dní. Server ukladá odtlačky tokenov. Zmena hesla ruší serverové relácie daného účtu. Odhlásenie ruší príslušnú reláciu.
- Výber fitka zachováva schvaľovanie a idempotenciu podľa identifikátora operácie. Domov a Profil čítajú údaje zo servera. Lokálne API podporuje uloženie verzie plánu, jeho archiváciu, priradenie, osobnú kópiu a dokončenie tréningu. Časť správy katalógu a rezervácií ostáva v plánovanom kontrakte. Trasa mimo aktuálnej implementácie vráti `501` so stavom `notConfigured`.
- Server obsluhuje katalóg permanentiek, ich vydanie a evidenciu potvrdených príchodov a odchodov. Poverená recepcia môže zaevidovať platný vstup prijatý v oficiálnom systéme MultiSport alebo UpBalansea. [Podmienky, nastavenie a trasy](memberships.md)
- Pre vlastný HTTPS server sa zostaví s `-p:MyGymDataMode=Rest -p:MyGymApiEndpoint=https://api.vasa-domena.sk/v1/`. Rovnaký klient používa rovnaký kontrakt. Google, Facebook a natívne Apple prihlásenie sa aktivujú konfiguráciou poskytovateľov. Produkčná e-mailová služba a nasadenie API majú samostatnú konfiguráciu. [Nastavenie sociálneho prihlásenia](social-login.md) · [JSON príklady kontraktu](fixtures)

## Detail cviku a obsah v3

Klient používa `GET /v1/exercises/{exerciseId}?gymId={gymId}`. Katalógový cvik obsahuje slovenský opis a pole `steps` so štyrmi alebo piatimi položkami. Na detail sa prenáša aj voliteľné `imageKey` komponentov vybavenia. O zmene medzi postupom a svalmi rozhoduje klient z prijatých dát. Pri aktualizácii servera z obsahu v2 sa upravia len opisy a kroky dodaných cvikov. Vlastné cviky môžu mať naďalej vlastný rozsah inštrukcií.

Poznámka využíva `GET` a `PUT /v1/users/{ownerId}/exercise-notes/{exerciseId}/{optionId}`. Odpojené vybavenie používa nulové GUID. Pri prvom otvorení Pokroku alebo Histórie klient načíta záznamy cez `GET /v1/users/{ownerId}/workouts?exerciseId={exerciseId}&offset=0&limit=100` a podľa potreby pokračuje ďalšou stránkou.

## Dynamické filtre cvikov

Panel načíta `GET /v1/gyms/{gymId}/exercise-filters` s voliteľnými parametrami `search` a `favoritesOnly`. API vyžaduje reláciu a prístup do fitka. Odpoveď obsahuje `rows` s ID cviku, príznakom kardia, partiou, zameraniami a zostavami vybavenia s ich dostupnosťou. Pole `equipment` obsahuje ID, názov a voliteľný kľúč fotografie. Aplikácia z nich odvodí počty a ďalšie voľby.

MAUI načíta pri otvorení dáta pre panel aj katalóg cez `GET /v1/gyms/{gymId}/exercises` so `scope=2` po najviac 100 položkách. Zmena textu, partie alebo filtra sa vyhodnotí zo spoločného indexu. Detail vybavenia používa `GET /v1/gyms/{gymId}/equipment` a načíta stránky zoznamu cvikov s `equipmentId` a `availability=0`. Na serveri ostávajú dostupné aj filtre `cardio`, `targetGroup`, `focus` a zoradenie `descending`.

Obľúbené cviky sa menia cez `PUT /v1/me/favorites/exercise/{exerciseId}` s poľami `gymId` a `favorite`. Vlastný cvik vznikne cez `POST /v1/me/exercises` s poľami `gymId`, `name`, `instructions`, `muscle` a `scheme`. Obe operácie určia vlastníka z prihlásenej relácie a overia prístup do fitka.

Ak je vybraná dostupnosť, vybrané náradie musí patriť do tej istej dostupnej zostavy. Nulové GUID v `equipmentId` vyberie cviky bez vybavenia. Výsledky sa filtrujú pred stránkovaním. [Priradenia a ukážky](../../../navrh/vizualy/filtre-cvikov-v6/README.md)
