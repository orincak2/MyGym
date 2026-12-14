# Poznámka, detail cviku a alternatívy

12. 12. 2026 · **Na schválenie**

Používateľ vybral [štvrtú možnosť D](../vytvorit-plan-v7/README.md) a požiadal o zachovanie všetkých šiestich pôvodných nastavení. V poznámke k cviku aj v osobnej poznámke k stroju má každá položka mínus a plus. Pri silovom cviku sú to sedadlo, opierka, rúčky, úchop, výška a sklon. Pri kardiu sú to sklon, rýchlosť, odpor, sedadlo, riadidlá a tempo. Číslo možno aj napísať. Mínus pri jednotke položku vynechá. Vlastný text zostane zachovaný aj po odstránení všetkých čísel.

Na zbalenej karte ťuknutie na nadpis otvorí kartu. Na rozbalenej vedie názov k detailu cviku a šípka zbalí kartu. K rovnakému detailu vedie „Info o cviku“ v ponuke pod tromi bodkami. Podržanie pri názve je určené na presun.

Pod „Pridať sériu“ sa pri každej nastavenej alternatíve zobrazí červená čiara, názov a šípka. Ťuknutím sa otvorí rozpis s rozbalenou alternatívou. Z ponuky „Rozpis a alternatívy“ sa otvorí hlavný cvik. Ďalšiu alternatívu pridá horné plus alebo akcia pod zoznamom. Platia najviac dve rôzne alternatívy. Každá môže mať vlastné série alebo zostať bez predpisu.

„Hotovo“ prenesie zmeny do rozpracovaného plánu. Až „Uložiť plán“ ich uloží na server. Osobná poznámka k stroju sa naďalej ukladá samostatne.

## Snímky z OnePlus

| Časť editora | Snímky |
| --- | --- |
| Cvik | [Rozbalená karta](oneplus-karta.png) · [Detail otvorený cez názov aj cez ponuku](oneplus-detail.png) |
| Poznámky | [Výška a sklon v pláne](oneplus-poznamka-vyska-sklon.png) · [Nastavenie stroja](oneplus-stroj-vyska-sklon.png) · [Kardio](oneplus-poznamka-kardio.png) |
| Tri bodky | [Pred úpravou](oneplus-pred-ponuka.png) · [Aktuálna ponuka](oneplus-ponuka.png) |
| Nastavenia | [Pauza](oneplus-pauza.png) · [Vzor sérií](oneplus-vzor.png) · [Spojiť](oneplus-superseria.png) · [Rozpojiť](oneplus-rozpojit.png) · [Potvrdenie odstránenia](oneplus-odstranit.png) |
| Rozpis pred úpravou | [Série](oneplus-pred-rozpis.png) · [Alternatívy pod sériami](oneplus-pred-alternativy.png) |
| Nový rozpis | [Hlavný cvik](oneplus-rozpis.png) · [Otvorená alternatíva](oneplus-alternativa.png) · [Jej vlastná séria](oneplus-seria-alternativy.png) |
| Pridávanie | [Výber z ponuky fitka](oneplus-vyber-alternativy.png) · [Dve alternatívy](oneplus-dve-alternativy.png) |

## Overenie

Na OnePluse som porovnal obidve cesty k detailu leg pressu. Snímky boli zhodné. Vyskúšal som presun supersérie vyššie aj nižšie, zmenu hodnôt cez plus a mínus, pridanie série k drepu a pridanie druhej alternatívy. Pri odstránení cviku a rozpojení supersérie som otvoril potvrdzovacie okno a zavrel ho bez vykonania akcie. Skúšobné úpravy som zahodil. Uložený plán a osobná poznámka zostali nezmenené.

Pri [návrate k poslednému cviku](oneplus-navrat-k-cviku.png) sa editor pôvodne posunul na začiatok zoznamu. Po oprave je snímka pred otvorením detailu zhodná so snímkami po návrate z detailu aj z rozpisu. Zostáva otvorený ten istý cvik na rovnakom mieste.

Po doplnení všetkých šiestich riadkov prešlo 104 testov. Na OnePluse som overil zmenu výšky a sklonu v oboch poznámkach, zachovanie vlastného textu a zobrazenie všetkých položiek pri behu na páse. Testy zahŕňajú aj opätovné načítanie a vymazanie každej polohy, samostatné série alternatívy a kontrolu duplicitných možností. Pre iOS som overil kompiláciu pre simulátor.
