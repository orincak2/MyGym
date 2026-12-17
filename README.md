# MyGym

MyGym je slovenská .NET MAUI aplikácia pre viac fitiek. Člen si vyberie aktívne fitko, používa permanentku, plánuje a zapisuje tréningy. Tréner pracuje s klientmi podľa svojich oprávnení. Fitká majú vlastné vybavenie, tému, otváracie hodiny, oznamy a typy permanentiek. Century Arena a North Gym sú ukážkové prevádzky.

**Stav k 17. 12. 2026** · Funkčný vývojový prototyp s MAUI klientom a lokálnym ASP.NET Core API nad SQLite. Hotové toky a medzery pred nasadením sú v [odovzdaní projektu](docs/ODOVZDANIE.md).

V [katalógu Cviky](navrh/vizualy/cviky-maui-v3/README.md) sú rýchle filtre, posledné série a vybavenie. Pri aktualizácii klienta spusti aj aktuálnu verziu API.

[Detail cviku](navrh/vizualy/detail-cviku-katalog-v3/README.md) má v karte návodu prepínač Postup / Svaly. Všetkých 255 katalógových cvikov používa štyri alebo päť krokov. V režime LocalApi spusti aktuálny server, aby prebehla aktualizácia obsahu na verziu 3.

## Spustenie na Androide

Potrebuješ .NET SDK 10.0.402 alebo kompatibilnú novšiu verziu v rámci .NET 10, workload `maui-android`, Android SDK 36, JDK 21 a ADB. Android aplikácia podporuje API 29 a vyššie. Príkazy sú z koreňa repozitára.

```powershell
dotnet workload install maui-android
dotnet run --project MyGym/MyGym.Api/MyGym.Api.csproj
```

V druhom termináli over server a pripoj Android s povoleným ladením cez USB. Pri viacerých zariadeniach doplň do ADB príkazov `-s <serial>`.

```powershell
Invoke-RestMethod -Uri http://127.0.0.1:8123/health
adb devices -l
adb reverse tcp:8123 tcp:8123
dotnet build MyGym/MyGym/MyGym.csproj -f net10.0-android -c Debug -r android-arm64 -t:SignAndroidPackage -p:MyGymDataMode=LocalApi -p:EmbedAssembliesIntoApk=true -p:AndroidUseAssemblyStore=true -p:AndroidEnableMarshalMethods=false -p:AndroidIncludeDebugSymbols=false
adb install -r MyGym/MyGym/bin/Debug/net10.0-android/android-arm64/com.companyname.mygym.localapi-Signed.apk
```

Na telefóne otvor **MyGym Local**. Ukážkový člen používa `martin@example.test` a heslo `MyGym-demo-26`. Vývojový profil automaticky založí ukážkovú SQLite databázu s účtami, fitkami a katalógom. Pri chybe spojenia skontroluj `/health`, presmerovanie ADB a názov otvorenej aplikácie. Interná zostava **MyGym Ukážka** so simulovaným dátumom štandardne používa port 8128. [Demo účty a iOS postup](MyGym/docs/demo.md) · [Konfigurácia API](MyGym/docs/api/README.md)

## Architektúra

| Priečinok | Obsah |
| --- | --- |
| `MyGym/MyGym` | MAUI UI, Shell navigácia, téma a lokálne rozpracované tréningy |
| `MyGym/MyGym.Core` | Doménové typy, porty a kontrakty |
| `MyGym/MyGym.Application` | Aplikačné pravidlá a koordinácia |
| `MyGym/MyGym.Infrastructure` | SQLite migrácie, demo dáta, relácie a REST klient |
| `MyGym/MyGym.Api` | ASP.NET Core API pod `/v1` |
| `MyGym/tests` | Aplikačné, integračné a kontraktové testy |
| `MyGym/content`, `shared-media/assets` | Vstupy importu, licenčné záznamy a obrázky |
| `docs`, `navrh/vizualy` | Odovzdanie, vizuálny štýl a snímky z OnePlus |

Štandardný vývojový tok používa **LocalApi**. **DemoLocal** je samostatná ukážka so SQLite v telefóne. **Rest** používa rovnaké aplikačné porty s vlastnou HTTPS adresou. Pre REST nasadenie sú pripravené šablóny konfigurácie a samostatný postup pre Google, Facebook a Apple. [Architektúra](MyGym/docs/architecture.md) · [Nastavenie prihlásenia](MyGym/docs/api/social-login.md)

## Profil a trofeje

V profile otvor ikonu vrstiev pri mene a vyber si z piatich pracovných rozložení. Mapa ukáže pravidelnosť tréningu siedmich svalových partií a zbierka sleduje 50 osobných trofejí naprieč fitkami. [Porovnanie obrazoviek](navrh/vizualy/profil-trofeje/README.md) · [Pravidlá a zoznam trofejí](navrh/vizualy/profil-trofeje/TROFEJE.md)

## Štyri referenčné obrazovky

| Domov | Tréning | Detail plánu | Editor plánu |
| --- | --- | --- | --- |
| [![Domov](navrh/vizualy/domov-oznam-navstevy/oneplus-domov-2026-12-13.png)](navrh/vizualy/domov-oznam-navstevy/oneplus-domov-2026-12-13.png) | [![Tréning](navrh/vizualy/trening-maui-v2/oneplus-trening-2026-12-13.png)](navrh/vizualy/trening-maui-v2/oneplus-trening-2026-12-13.png) | [![Detail](navrh/vizualy/detail-planu-v12/oneplus-cele-telo.png)](navrh/vizualy/detail-planu-v12/oneplus-cele-telo.png) | [![Editor](navrh/vizualy/vytvorit-plan-v9/oneplus-karta.png)](navrh/vizualy/vytvorit-plan-v9/oneplus-karta.png) |

[Paleta a ovládacie prvky](docs/VIZUALNY-STYL.md) · [Dynamické filtre a priradenia 255 cvikov](navrh/vizualy/filtre-cvikov-v6/README.md)

## Testy

```powershell
dotnet test MyGym/tests/MyGym.Application.Tests/MyGym.Application.Tests.csproj
dotnet test MyGym/tests/MyGym.Infrastructure.Tests/MyGym.Infrastructure.Tests.csproj
dotnet test MyGym/tests/MyGym.Contract.Tests/MyGym.Contract.Tests.csproj
```

Na OnePluse bola pri predchádzajúcej verzii overená navigácia a výber cviku. Pre nový detail sa zostavili obe vývojové APK a prešlo 133 testov. Kontrola nového detailu na OnePluse aj iPhone zostáva otvorená. [Stav overenia](docs/ODOVZDANIE.md#overenie-a-otvorené-body) · [Nástroje](MyGym/docs/toolchain.md)
