# Poznámka pri cviku

12. 12. 2026 · Používateľ následne vybral **D · Číselné polohy**. [Aktuálne riešenie](../vytvorit-plan-v8/README.md)

Na [zbalenej karte](oneplus-zbalena-karta.png) je pri poznámke červený špendlík. Ťuknutie na poznámku otvorí priamo jej úpravu. Zobrazia sa najviac dva riadky, celý text zostane dostupný v editore.

[Pôvodné okno na OnePluse](oneplus-pred.png) · [Nová poznámka](oneplus-poznamka.png) · [Doplnenie opierky](oneplus-opierka.png) · [Úprava sedadla](oneplus-zmena-sedadla.png)

## Štyri spôsoby zadávania

| Návrh | Ako sa zadáva poznámka |
| --- | --- |
| A · Rýchle voľby | Pod textom sú skratky. Ťuknutím na „Sedadlo“ sa otvorí jedno pole na číslo alebo slovo. Hodnota sa ihneď doplní do vety. |
| B · Tri krátke polia | Sedadlo, opierka a rúčky majú vlastné polia nad poznámkou. Pri pravidelnom striedaní strojov sú všetky tri hodnoty poruke. |
| C · Priamo do textu | Tlačidlo vloží začiatok riadka a presunie kurzor za názov. Zvyšok vety píše používateľ. |
| D · Číselné polohy | Polohu menia malé tlačidlá plus a mínus. Textové pokyny majú vlastné pole. |

Pracovná voľba v aplikácii je A. Zachováva miesto na [samostatný vlastný text](oneplus-vlastny-text.png) aj na [kombináciu s nastaveniami](oneplus-vlastny-text-aj-polozky.png). „Sedadlo 4, opierka 2.“ vznikne z dvoch hodnôt. Prázdne položky sa vynechajú. Pri silovom cviku sú k dispozícii sedadlo, opierka, rúčky, úchop, výška a sklon. Pri kardiu sú to sklon, rýchlosť, odpor, sedadlo, riadidlá a tempo.

V pláne sa zmena potvrdí cez „Uložiť poznámku“ a uloží spolu s plánom. Samostatnú osobnú poznámku pre konkrétny stroj otvorí voľba „Pripnúť k stroju“ pod tromi bodkami. Tá sa ukladá samostatne pre vlastníka účtu.

## Overenie

Na OnePluse funguje otvorenie poznámky priamo zo zbalenej karty aj prvé otvorenie [prázdnej poznámky k stroju](oneplus-stroj.png) so staršou verziou lokálneho servera. Ukážkové hodnoty na snímkach som zadal bez uloženia zmeny plánu.

Prešlo 97 automatizovaných testov. Na samostatnej skúšobnej databáze som cez API overil uloženie, načítanie a vymazanie osobnej poznámky aj oddelenie poznámok rôznych strojov. Pre iOS som overil kompiláciu pre simulátor.
