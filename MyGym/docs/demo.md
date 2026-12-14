# Spustenie ukážky MyGym

MyGym je natívna .NET MAUI aplikácia pre Android 10+ a iOS 17+. Predvolený režim DemoLocal vytvorí súkromnú SQLite databázu pri prvom štarte. Na predvedenie stačí aplikácia a zariadenie alebo emulátor.

Režim MyGym Local používa oddelené dáta zo spustiteľného servera. Rovnaké ukážkové účty sa vytvoria v serverovej databáze. [Spustenie MyGym API](api/README.md#lokálne-spustenie)

## Demo účty

Všetky ukážkové účty používajú heslo `MyGym-demo-26`.

| E-mail | Čo predvedie |
| --- | --- |
| `martin@example.test` | Členstvo, počet vstupov, návštevy, rezervácie, vlastné plány, história z dvoch fitiek |
| `peter@example.test` | Trénerský režim, klientka Lucia, pridelenie plánu, oprava výkonu z North Gym |
| `lucia@example.test` | Pridelený plán, vytvorenie osobnej kópie, vlastný tréning |
| `recepcia@example.test` | Schválenie prístupu, párovanie členstva, návštevy, termíny, dochádzka |
| `spravca@example.test` | Poverenia, katalóg, vybavenie, téma |
| `caka@example.test` | North Gym čaká na schválenie |
| `zamietnuta@example.test` | North Gym zamietol prístup |
| `alex@example.test` | Člen bez spárovanej permanentky a bez trénera |
| `marek@example.test` | Druhý tréner pre kontrolu globálnej väzby |

## Predvedenie

1. Prihlás sa ako Martin. Na Domove otvor QR a vyber „PRIME, 10 vstupov“. V ukážkovej čítačke potvrď vstup a na karte Domova skontroluj zostatok. Ukonči návštevu z lišty aktívneho vstupu. Rovnaký panel ponúka MultiSport a UpBalansea s vlastnou ukážkovou čítačkou. Partnerský vstup nemení zostatok PRIME. [Cenník a podmienky overenia](api/memberships.md)
2. V Kalendári otvor Rezervácie a vyber termín. Spinning má v seed obsadené posledné miesto a umožňuje žiadosť trénerovi. Sauna je obsadená bez žiadosti nad kapacitu. Termíny sú relatívne k času vytvorenia demo databázy.
3. V Tréningu otvor Celé telo. V leg presse zapíš jednu alebo viac sérií a nechaj ďalšiu sériu otvorenú. Minimalizuj tréning a na Domove prepni na North Gym. História ukáže iba potvrdené série pri pôvodnom stroji.
4. Prihlás sa ako Peter, v Profile prepni do trénerského režimu a otvor Luciu. V histórii otvor jej výkon z North Gym a oprav sériu s dôvodom. Lucia zostáva vlastníkom záznamu a v detaile pribudne audit.
5. Ako Lucia si otvor plán od trénera a vytvor vlastnú kópiu. Úprava názvu alebo predpisu kópie zachová pridelenú verziu.
6. V Profile otvor Účet → Demo nástroje. Simuluj chybu zápisu alebo stratu odpovede po uložení a pokračuj v rovnakom príkaze. Obnovenie demo dát vyžaduje potvrdenie, vymaže lokálne demo zmeny a znova vytvorí seed.

## Android

Z koreňa solution s nainštalovaným .NET SDK, MAUI workloadom, Android SDK 36 a JDK 21:

```powershell
dotnet restore MyGym/MyGym.csproj
dotnet build MyGym/MyGym.csproj -f net10.0-android -c Debug
dotnet build MyGym/MyGym.csproj -f net10.0-android -c Release -p:RunAOTCompilation=true -p:AndroidEnableProfiledAot=true
adb devices -l
adb install -r MyGym/bin/Debug/net10.0-android/com.companyname.mygym-Signed.apk
adb shell monkey -p com.companyname.mygym -c android.intent.category.LAUNCHER 1
```

Pri prepínaní Century Arena a North Gym over skutočné ikony na domovskej obrazovke vrátane reštartu procesu. Šablónový identifikátor `com.companyname.mygym` slúži na lokálne testovanie.

## iOS

Na Macu najprv over kompatibilný Xcode podľa konkrétneho .NET iOS workloadu. Simulátor vyber podľa výstupu `xcrun simctl list devices available`.

```sh
dotnet --info
dotnet workload list
xcodebuild -version
xcrun simctl list devices available
dotnet restore MyGym/MyGym.csproj
dotnet build MyGym/MyGym.csproj -f net10.0-ios -c Debug -p:RuntimeIdentifier=iossimulator-arm64
xcrun simctl boot <UDID>
xcrun simctl install <UDID> MyGym/bin/Debug/net10.0-ios/iossimulator-arm64/MyGym.app
xcrun simctl launch <UDID> com.companyname.mygym
```

Na kompatibilnom Intel Macu použi zodpovedajúci RID `iossimulator-x64`. Kontrolu zopakuj na iOS 17–25 a iOS 26+. Prvá vetva používa MaterialFrame, druhá Shell tab bar. Pre ikonovú zmenu otestuj aj systémový dialóg. Release/AOT a test na telefóne vykonaj po nastavení lokálneho podpisovania pre zvolený účet a zariadenie.

## Testy vrstiev

```powershell
dotnet test tests/MyGym.Application.Tests/MyGym.Application.Tests.csproj
dotnet test tests/MyGym.Infrastructure.Tests/MyGym.Infrastructure.Tests.csproj
dotnet test tests/MyGym.Contract.Tests/MyGym.Contract.Tests.csproj
```

Ak hostiteľ izoluje spojenie VSTest s testhostom, každý projekt môžeš zostaviť a spustiť vnútroprocesovým xUnit runnerom. Príklad:

```powershell
dotnet run --project tests/MyGym.Infrastructure.Tests/MyGym.Infrastructure.Tests.csproj -- -noLogo
```

[Overenie](../../docs/ODOVZDANIE.md#overenie-a-otvorené-body) · [Obsah a licencie](content.md) · [REST kontrakt](api/README.md)
