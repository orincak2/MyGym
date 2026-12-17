# Cviky · 15. 12. 2026

Používateľ vybral variant 1 s ikonami v hlavičke. Pod nadpisom je rovnaký červený prepínač ako na Tréningu.

| Stav | Vybraný návrh | Aplikácia na OnePluse |
| --- | --- | --- |
| Cviky | [Hlavička a karty](navrh-1.png) | [Zoznam](oneplus-cviky.png) · [Posun po abecede](posun-v2.png) |
| Vybavenie | [Zoznam vybavenia](vybavenie-1.png) | [Vybavenie](oneplus-vybavenie.png) · [Detail veľkej činky](detail-vybavenia.png) |
| Bez fitka | [Samotné Cviky](bez-fitka-1.png) | Vstup do aplikácie zatiaľ vyžaduje vybrané fitko. |

## Posun po abecede a filtre

[Video z OnePlusu pred úpravou pravého okraja, 20 sekúnd](oneplus-cviky-gesta.mp4) ukazuje posun medzi poslednými cvikmi, pohyb po abecede oboma smermi a prechod medzi hrudníkom, nohami a chrbtom.

| Ukážka z OnePlusu | Správanie |
| --- | --- |
| [Naposledy cvičené](oneplus-posledne-prechod.png) · [Koniec radu](oneplus-posledne-koniec.png) | Karta je o 20 jednotiek MAUI užšia. Začiatok ďalšej karty pred abecedou jemne mizne do pozadia. Na konci radu je vidieť celú fotku aj srdiečko. |
| [Ťahanie po abecede](oneplus-abeceda.png) | Písmená pri prste sa vyhnú doľava najviac o 11 jednotiek. Vedľa prsta sa zobrazí aktuálne písmeno. Po pustení sa abeceda vyrovná. |
| [Celá postava](oneplus-filter.png) · [Hrudník](oneplus-hrudnik.png) · [Nohy](oneplus-nohy.png) | Výška panela je rovnaká. Postava sa plynulo priblíži alebo oddiali. Názvy majú menšie okraje a dotyková plocha ostáva vysoká aspoň 44 jednotiek. |
| [Kardio](oneplus-kardio.png) · [Posun vybavenia](oneplus-posun-vybavenia.png) | Vybavenie zostáva na mieste. Na menšom displeji sa dá posúvať obsah medzi hlavičkou a potvrdením. |

[Návrh s malými ikonami pri partiách](navrh-filtre-ikony.png) vznikol v ImageGen zo snímky s vybraným hrudníkom. Je určený na posúdenie. V aplikácii ostávajú textové voľby s označením výberu.

## Kontrola na Androide

- Pri prvom otvorení po prednačítaní trvala najdlhšia snímka na OnePluse 7 Pro 12,2 ms oproti 167 ms v pôvodnej verzii. Android `gfxinfo` meral trvanie jednotlivých snímok v zostave Debug. Pri prvom prepnutí na Nohy a Kardio sa ešte vyskytli snímky 86 a 120 ms. Po zrušení filtra a návrate z dvoch na 235 výsledkov sa vyskytla snímka 255 ms.
- Ukážkový člen má v testovacom fitku 235 silových a 20 kardio cvikov. [Hrudník](filter-v2.png) dáva 37 výsledkov. Dolná časť s veľkou činkou dáva dva.
- Hľadanie „velka cinka“ vráti Veľkú činku s 54 cvikmi. Cviky a Vybavenie si pamätajú vlastné vyhľadávanie.
- [Obľúbené](oneplus-oblubene.png) s jedinou zhodou skryjú duplicitnú kartu poslednej série. Pri najviac piatich výsledkoch alebo jednom písmene sa abeceda skryje.
- Pri pridávaní do plánu Celé telo sa vynechajú jeho tri silové cviky a beh. Zostáva [232 silových](vyber-plan.png) a [19 kardio cvikov](vyber-plan-kardio.png).
- Overené v samostatnej zostave LocalApi pre OnePlus 7 Pro s demo účtom. Údaje z predlohy sú ilustračné. Na iOS ešte treba otestovať hlavne posúvanie abecedy a vodorovnej histórie.
