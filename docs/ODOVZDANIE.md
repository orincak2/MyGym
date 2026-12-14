# Odovzdanie MyGym

Stav k 14. 12. 2026. Hlavná pracovná verzia je MAUI klient so spoločným API. Ukážkový server a mobilný klient už zdieľajú kontrakt pre účty, členstvá, plány, rozpisy sérií a výber cvikov. [Spustenie a prehľad priečinkov](../README.md)

## Profil · 14. december

Na Androide 16 je overený [pracovný profil v piatich rozloženiach](../navrh/vizualy/profil-trofeje/README.md) so svetlou aj tmavou témou. Predvolený je Prehľad. Na výber finálneho rozloženia a potvrdenie podmienok čaká [50 trofejí](../navrh/vizualy/profil-trofeje/TROFEJE.md). Na iOS ešte treba skontrolovať rozmery, veľké písmo a grafiku. Klient používa `GET /v1/me/progress`, preto pri nasadení aktualizuj aj server.

## Čo sa menilo od 7. do 13. decembra

| Oblasť | Aktuálne správanie |
| --- | --- |
| Domov | Pripnutá hlavička s hodinami a zvončekom. Celá časť s názvom fitka otvára posúvateľný spodný panel. Ak je zapnutý oznam fitka, zostáva hore. Pod ním je pred návštevou prvá permanentka, počas potvrdenej návštevy tréning. Zostatok vstupov je zvýraznený. Karta tréningu je klikateľná a ukazuje dva prvé cviky. Týždeň má fajku za návštevu, krížik za uplynulý deň bez návštevy a prázdne dnešné a budúce dni bez návštevy. |
| Vstup a permanentky | Produkty konfiguruje každé fitko. QR panel je dostupný z Domova. Pred prvou potvrdenou návštevou v miestny deň sa do 200 m od nakonfigurovaného vstupu môže otvoriť pri povolenej polohe. Lišta návštevy ukazuje príchod, čas a akciu na odchod. |
| Tréning | Pripnutý názov a menšie kruhové plus do editora. Prepínač Moje plány / Od trénera, dnešný plán, ďalšie fotokarty a posledné odcvičenie. Domov a Tréning čítajú rovnaké odporúčanie. Platný plán pridelený na ďalší tréning má prednosť. Pri vlastných plánoch sa berie do úvahy 12 posledných tréningov za najviac 42 dní a dostupnosť cvikov. Pri chýbajúcej histórii je pripravený predvolený plán. |
| Detail plánu | Pripnutá hlavička s názvom a počtom cvikov. Grafitové karty s fotografiou, jemným poradovým číslom a samostatným riadkom pre každú sériu. Kruhové šípky pri alternatíve prepínajú cvik a jeho vlastný predpis pre nový tréning. Dole je pevné červené Začať tréning. |
| Editor | Rozbaliteľné karty, živý presun poradia, vlastný typ série, hmotnosť, opakovania alebo čas a upraviteľné pauzy. Pod poslednou sériou je pauza, keď nasleduje ďalší cvik. Pod tromi bodkami sú pokročilé akcie vrátane supersérie, informácií a červenej akcie Pridať alternatívu. Každý cvik môže mať najviac dve rôzne alternatívy. Úpravy plánu sa odošlú cez Uložiť plán. Poznámka k stroju má samostatný životný cyklus. |
| Poznámky | Vlastný text aj nastaviteľné položky s plusom a mínusom. Pri silovom cviku sú sedadlo, opierka, rúčky, úchop, výška a sklon. Pri kardiu sú sklon, rýchlosť, odpor, sedadlo, riadidlá a tempo. Uloženú poznámku vidno aj na zbalenej karte. |
| Výber cvikov | Silové sú predvolené, Kardio má výber aktivity a prevedenia. Pri silových sa partia a zameranie dopĺňajú podľa dostupných možností. Výber vybavenia funguje v oboch poradiach. V ukážkovom inventári je overených 255 cvikov, z toho 235 silových a 20 kardio. Dolný hrudník s veľkou činkou ponúkne dva tlaky hlavou nadol. |
| Navigácia | Korene Domov, Tréning, Cviky, Kalendár a Profil sa pripravujú dopredu. Pri zmene karty ostáva načítaný obsah a obnovuje sa na pozadí. Vodorovné gesto prepína hlavné karty. Vlastné vodorovné zoznamy prijímajú vlastný posun. Android skrýva horný systémový riadok. |

[Merania navigácie](../MyGym/docs/navigation-performance.md) · [Editor a poznámky](../navrh/vizualy/vytvorit-plan-v8/README.md) · [Posledná revízia alternatív](../navrh/vizualy/vytvorit-plan-v9/README.md) · [Katalóg a overenie filtrov](../navrh/vizualy/filtre-cvikov-v6/README.md)

## Overenie a otvorené body

- Na OnePlus bol overený Domov, Tréning, detail, editor aj výber cviku z editora. Posledné overenie zahŕňalo opakovaný štart, všetky polohy posúvateľného radu, krátky rad pri kardiu a dve možnosti pri kombinácii dolného hrudníka s veľkou činkou. [Snímky výberu](../navrh/vizualy/filtre-cvikov-v6/README.md)
- Automatické overenie pokrýva 44 aplikačných, 60 infraštruktúrnych a 20 kontraktových testov. Pri iOS prešla kompilácia C# pred zmenou profilu. Overenie vzhľadu, gest a podpisovanej zostavy na iPhone ostáva otvorené.
- Pred nasadením treba dohodnúť produkčnú e-mailovú službu, vlastnú HTTPS adresu, podpisovanie aplikácií a overiť Google, Facebook a Apple s reálnou konfiguráciou. Lokálne prihlásenie a e-maily sú simulované. [Nastavenie poskytovateľov](../MyGym/docs/api/social-login.md)
- NuGet audit pri obnovovaní balíkov upozornil na tranzitívny `Microsoft.Bcl.Cryptography` 10.0.2. Pred nasadením aktualizuj závislosť aj runtime na opravenú verziu z oznámenia a zopakuj testy s obnovenými balíkmi. [Oznámenie Microsoftu](https://github.com/advisories/GHSA-jhxf-6qff-p2jg)
- Pri MultiSport a UpBalansea je pripravená evidencia vstupu na recepcii po potvrdení v oficiálnom systéme. Automatické overenie kartou a produkčné napojenie závisia od podmienok partnerov. Doriešiť treba aj produkčný hardvér pre vstup a odchod. [Permanentky a partnerské vstupy](../MyGym/docs/api/memberships.md)
- Kalendár, rezervácie a trénerské toky majú širšie pokrytie v DemoLocal. Pri úprave serverového toku over mapovanie konkrétnej trasy v API. Niektoré operácie v OpenAPI sú súčasťou plánovaného kontraktu a server môže vrátiť 501. Platby a prepojenie s hodinkami sú mimo aktuálneho rozsahu. [API](../MyGym/docs/api/README.md)
- Predvolená ukážková SQLite databáza sa vytvorí zo seed dát. Prevádzky si neskôr nakonfigurujú vlastný inventár a dostupnosť. Priradenie zameraní je katalógový filter. Vlastné obrázky fitka a ukážkové fotografie sa v produkcii vyberú podľa prevádzky. [Obsah, pôvod a import](../MyGym/docs/content.md)

## Kde začať pri ďalšej zmene

- Spoločné rozhranie a tému hľadaj v `ThemeManager.cs`, `DesignComponents.cs`, `FeaturePage.cs` a `FeaturePage.Sheets.cs` v priečinku `MyGym/MyGym/Presentation`.
- Filtre upravuj spolu v `CatalogFilterSheet.cs`, používateľskom toku `CatalogViews.cs` a zdieľaných podmienkach v `MyGym.Core/CatalogFilters.cs`. Katalógové dáta importuj zo slovenských TSV so zachovaním stabilných ID.
- Používateľský tok over z bežného vstupu do aplikácie. Pri zmene témy alebo panelu skontroluj stav bez údajov, ponechanie polohy pri návrate a poradie dotyku a posunu na fyzickom zariadení. [Vizuálne pravidlá](VIZUALNY-STYL.md)
