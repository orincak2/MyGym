# Filtre cvikov v MyGym

Používateľ 13. 12. 2026 vybral [tretí variant s postavou](../filtre-cvikov-v5/navrh-3.png). Požiadal o kontrolu všetkých 255 cvikov, funkčný výber dolného hrudníka s veľkou činkou a posúvanie vybavenia prstom.

[Priradenie každého cviku vrátane kompletnej zostavy vybavenia](katalog-255.csv)

## Snímky z OnePlus

| Čo sa dá skontrolovať | Obrazovky z MyGym Ukážka |
| --- | --- |
| Posun vybavenia pri hrudníku | [Začiatok](hrudnik.png) · [Po posunutí](vybavenie-posun.png) · [Koniec](vybavenie-koniec.png) |
| Dlhý a krátky rad | [Silové](silove.png) · [Kardio](kardio.png) · [Beh s dvomi možnosťami](beh.png) |
| Veľká činka pri dolnom hrudníku | [Zameranie](dolna-cast.png) · [Výber činky](dolna-cinka.png) · [Oba cviky](vysledky.png) · [Potrebné vybavenie](zostava.png) |

## Vzhľad vybavenia

Používateľ zvolil pre vybavenie štýl fotografií z [prvého návrhu partií](../filtre-cvikov-v5/navrh-1.png). Fotka vypĺňa kartu. Pod bielym názvom je tmavý prechod. Ak chýba samostatný záber náradia, zobrazí sa fotografia cviku, pri ktorom sa používa.

Iba vodorovný rad vybavenia siaha až k okraju obrazovky. Prvá karta začína zarovno s nadpisom. Jemný prechod na každej strane naznačuje, že v danom smere sú ďalšie karty. Keď sa zmestia všetky, oba prechody zmiznú. Fotky sa načítavajú pre viditeľné karty a susedné karty do vzdialenosti jednej šírky displeja.

## Ako funguje výber

- Základom sú Silové. Na postave alebo pri nej sa dá zvoliť partia. Ďalšie možnosti vrátane krku sú vo výbere Všetky. Kardio používa aktivitu a rozlíšenie Na stroji alebo Bez stroja.
- Po výbere partie sa zobrazí zameranie. Pri výbere vybavenia ako prvého zostanú dostupné zodpovedajúce partie a zamerania. Opätovným ťuknutím sa výber zruší. Celým radom vybavenia možno posúvať vodorovne.
- Pri zapnutej dostupnosti musí overená zostava s vybraným vybavením obsahovať všetky potrebné aktívne pomôcky. Vlastná váha bez náradia má samostatnú voľbu.
- Vyhľadávanie a obľúbené cviky zostávajú v platnosti. Výsledky sa filtrujú pred stránkovaním. Číslo na tlačidle znamená počet rôznych cvikov. Zatvorenie panela zahodí jeho neuložené zmeny.

## Kontrola dát

V ukážkovom fitku má 235 silových cvikov a 20 kardio aktivít aspoň jedno zameranie alebo spôsob cvičenia. Pri 14 cvikoch chýbala celá zostava. Všetkých 255 má v ukážkovom fitku nastavený spôsob vykonania. Vybavenie slúži ako príklad pre testovanie. Dostupnosť v konkrétnej prevádzke závisí od jej inventára.

| Partia | Počet rôznych cvikov |
| --- | ---: |
| Hrudník | 37 |
| Ramená | 31 |
| Chrbát | 34 |
| Brucho | 32 |
| Ruky vrátane predlaktia | 33 |
| Nohy vrátane lýtok | 66 |
| Krk | 2 |

Pri 81 cvikoch sa prekrýva viac zameraní. Značky slúžia na vyhľadávanie a neurčujú mieru izolácie svalu. Pri hrudníku je pracovným pravidlom rozlíšenie podľa sklonu lavičky a smeru pohybu. Štúdie neukazujú pri všetkých sklonoch rovnaký rozdiel v aktivácii. [Prehľad variantov bench pressu](https://www.mdpi.com/2076-3417/13/8/5203). Pri lopatkových kľukoch je doplnená voľba Pílovitý sval. [Prehľad variantov kľuku s dotlačením lopatiek](https://pubmed.ncbi.nlm.nih.gov/31584855/). Pri ramenách sa rozlišuje predná, bočná a zadná časť. [Systematický prehľad cvikov na ramená](https://pubmed.ncbi.nlm.nih.gov/39593452/).

## Hrudník s veľkou činkou

| Zameranie | Zdrojové ID | Zostava |
| --- | --- | --- |
| Horná časť | 0047, 1257 | Veľká činka, nastaviteľná lavička, stojan |
| Stred | 0025, 0122 | Veľká činka, rovná lavička, stojan |
| Dolná časť | 0033, 0036 | Veľká činka, lavička so záporným sklonom, stojan |

Súbory `MyGym/content/*-sk.tsv` obsahujú po stĺpci vybavenia názov skupiny a zamerania oddelené čiarkou. Pri ďalšom importe sa zachovajú. Balík obsahu v2 doplní existujúcim záznamom priradenia podľa stabilných identifikátorov. Testy porovnávajú výsledky s ponúknutými možnosťami pre 32 dvojíc skupiny a zamerania a 180 kombinácií s vybavením.
