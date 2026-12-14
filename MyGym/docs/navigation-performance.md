# Načítanie a prepínanie kariet v MAUI

## Príčina

- Každé zobrazenie stránky spustilo `FeaturePage.ReloadAsync`. Tá odstránila obsah a pätičku ešte pred dokončením požiadaviek, takže čakanie vyplnila prázdna tmavá plocha s indikátorom.
- Domov čítal prístup k fitku, členstvá, partnerské vstupy, návštevy, rezervácie a ďalšie údaje prevažne za sebou. Pri zostavení spodnej lišty sa návštevy čítali druhýkrát. Tréning čítal prehľad plánov ešte raz aj pri prepnutí segmentu, hoci prehľad obsahuje obe skupiny.
- Shell vytváral jednotlivé korene kariet až pri prvej návšteve. Aj uložená inštancia stránky pri návrate zahodila svoj už vykreslený obsah.

## Správanie po úprave

- `AppShell` pripraví Tréning popri načítaní Domova a následne prednačíta Cviky, Kalendár a Profil. Cviky pripravujú prvých 32 položiek. Detaily a ďalšie strany zoznamu sa načítavajú podľa potreby. [Microsoft Learn – výkon v .NET MAUI](https://learn.microsoft.com/en-us/dotnet/maui/deployment/performance?view=net-maui-10.0)
- Koreň karty drží načítaný obsah v pamäti. Pri prepnutí znovu použije tú istú stránku. Obsah starší ako 20 sekúnd sa pri návrate obnovuje na pozadí. Prvé načítanie má viditeľný stav pri názve karty. Zmena cez detail, návrat z tréningu, explicitná obnova a prebudenie aplikácie zneplatňujú údaje, aby sa obnovili aj závislé karty.
- Nezávislé čítania Domova bežia súbežne. Domov a Tréning zdieľajú prehľad plánov, Domov, Kalendár a lišta zdieľajú návštevy, Domov a Profil zdieľajú upozornenia. Spoločná pamäť patrí aktívnemu účtu, fitku a režimu. Pri zmene kontextu sa rozpracované čítania zrušia. Pri serverom potvrdenej strate prístupu sa pôvodný kontext zatvorí.
- Moje plány a Od trénera prepnú hotovú časť obsahu v tej istej stránke. Kalendár si pri obnove zachová vybraný dátum a režim. Domov a Tréning aktualizujú obsah vo svojom existujúcom posuvnom kontajneri. Počas obnovy zostáva posledný načítaný obsah viditeľný. Na Androide výmena počká na skončenie dotyku a posunu.
- Vodorovné potiahnutie vpravo vyberie predchádzajúcu kartu a vľavo nasledujúcu. Gesto patrí koreňom kariet. Zvislé posúvanie, bočné systémové gestá, zadávanie a vlastné vodorovné zoznamy majú svoj priestor.

## Meranie na OnePlus

Rovnaká skúšobná databáza, rovnaké gestá a dotyky, pridaných 180 ms na každý GET. Čas meria interval od odoslania dotyku cez ADB po odber prvej snímky s cieľovým obsahom. Zahŕňa spracovanie dotyku aj odber snímky cez USB. Kontrolný dotyk na už vybraný Domov trval v tomto meraní 1 398 ms. Počítali sa prázdne odobraté snímky a spustené GET v tomto intervale.

| Akcia | Čas pred | Čas po | Prázdne snímky pred | Prázdne snímky po | GET pred | GET po |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| Prechod na Domov | 4 163 ms | 1 453 ms | 8 | 0 | 8 | 0 |
| Návrat do Tréningu | 2 348 ms | 1 318 ms | 3 | 0 | 3 | 0 |
| Prepnutie na Od trénera | 1 856 ms | 1 245 ms | 2 | 0 | 3 | 0 |
| Prepnutie na Moje plány | 2 220 ms | 1 272 ms | 3 | 0 | 3 | 0 |

Prvé otvorenie Tréningu bolo viditeľné na prvej odobratej snímke aj počas prednačítania ďalších kariet. Pri následnom otvorení Cvikov, Kalendára a Profilu bol ich obsah na prvej snímke a v intervale sa nespustil GET.

Prešiel prechod Tréning → Domov potiahnutím vpravo a späť potiahnutím vľavo. Zvislý ťah posunul obsah a zachoval aktívnu kartu. Pri návrate na Domov po 21 sekundách a s oneskorením 1,5 sekundy na GET zostala viditeľná pôvodná poloha. Zvislý ťah počas načítania posunul stránku nahor a poloha sa zachovala aj po dobehnutí obnovy.

Android zostava a gestá prešli na OnePlus. Kompilačný cieľ iOS prešiel s lokálnymi referenciami. Merania gest na zariadení sú z Androidu.

## Ďalšie obrazovky

- Koreň spodnej karty vytvárať cez `AppShell` a `BuildTab`. Pripraviť prvý viditeľný obsah, podrobnosti a ďalšie strany čítať na vyžiadanie.
- Rovnaké serverové čítanie pre viac kariet zdieľať v `TabReads`. Nezávislé čítania spustiť naraz a preberať ich výsledky po spoločnom dokončení. API je zdrojom oprávnení a uložených záznamov.
- Pri prepínači v rámci stránky použiť dáta už načítané pre danú stránku. Po zmene serverových údajov využiť invalidáciu, aby sa obnovili karty, ktoré ich zobrazujú.
- Pri overení odlíšiť prvé načítanie, návrat na už pripravenú kartu a obnovu pri pomalej sieti. Pri gestách overiť oba smery, kraje spodného menu a súbeh so zvislým posúvaním.
