# Profil MyGym · päť pracovných návrhov

14. decembra 2026 · Android 16 · 1080 × 2400

[Výber rozloženia a trofejí v prehliadači](vyber.html) · [Zoznam 50 trofejí a pravidlá](TROFEJE.md)

![Päť návrhov profilu v tmavom režime](porovnanie.png)

[Svetlá verzia porovnania](svetly/porovnanie.png)

| Návrh | Hlavná informácia | Tmavá téma | Svetlá téma |
| --- | --- | --- | --- |
| 01 Prehľad | Dve postavy, počty cvikov a posledná trofej | [Otvoriť](01-prehlad.png) | [Otvoriť](svetly/01-prehlad.png) |
| 02 Sieň slávy | Trofeje sú prvé, pod nimi je najčastejšie cvičená partia | [Otvoriť](02-sien-slavy.png) | [Otvoriť](svetly/02-sien-slavy.png) |
| 03 Pod lupou | Veľká predná postava, pruhy podľa počtu cvikov a kruhový postup | [Otvoriť](03-pod-lupou.png) | [Otvoriť](svetly/03-pod-lupou.png) |
| 04 Športová karta | Súhrn tréningov, cvikov a sérií, partie zoskupené podľa pravidelnosti | [Otvoriť](04-sportova-karta.png) | [Otvoriť](svetly/04-sportova-karta.png) |
| 05 Symetria | Počty uprostred medzi postavami a najbližšia trofej | [Otvoriť](05-symetria.png) | [Otvoriť](svetly/05-symetria.png) |

Všetky snímky návrhov pochádzajú priamo z emulátora s rovnakou syntetickou históriou. Profil má 33 tréningov, 49 silových cvikov v tréningoch a 15 z 50 trofejí. [Skutočný stav demo účtu](demo.png) zobrazuje šesť tréningov nôh a tri trofeje.

## Ovládanie

Na karte Profil otvor ikonu vrstiev vedľa mena a vyber rozloženie. Výber sa uloží pre účet na danom zariadení. V zostave Debug sa dá z rovnakého menu zapnúť aj náhľad s ukážkovými údajmi. Pri obnovení profilu sa opäť načíta história účtu. Náhľad nemení žiadne uložené výkony.

V súbore `vyber.html` možno porovnať obe témy, zväčšiť snímky, vybrať návrh, filtrovať trofeje a stiahnuť výber ako text. Tento zoznam slúži na rozhodnutie o ďalšej verzii.

## Mapa

[Detail siedmich partií](partie.png) používa rovnakú postavu a zaradenie cvikov ako filtre. Započíta sa reálne odcvičená alternatíva. Zobrazený počet je súčet rôznych cvikov v jednotlivých tréningoch za posledné tri kalendárne mesiace. Tri série jedného cviku v jednom tréningu sú jeden cvik. Rovnaký cvik v ďalšom tréningu zvýši počet na dva. Do detailu sa dopĺňajú série, preskočenia, posledný dátum a názvy cvikov. Kardio má vlastné trofeje.

- **Zelená** vyžaduje aspoň jednu pracovnú sériu v troch zo štyroch sedemdňových období končiacich dneškom a žiadny cvik tejto partie označený ako preskočený za 28 dní.
- **Oranžová** znamená aspoň jeden cvik za tri mesiace pri nižšej pravidelnosti alebo výslovnom preskočení cviku v posledných 28 dňoch.
- **Červená** znamená tri mesiace bez pracovnej série. Cvik spred presne troch mesiacov už do okna nepatrí.
- **Sivá** sa použije na novom účte bez dokončeného tréningu s pracovnou sériou.

Farba opisuje zaznamenanú aktivitu. Reálny tréning sa môže od histórie v aplikácii líšiť.

## Zbierka

[Detail trofejí](trofeje.png) · [Filter pre platinu](platina.png)

Po uložení tréningu sa zobrazia nové trofeje vlastníka. Stav možno filtrovať podľa triedy a získania. Keď je málo účtov, vzácnosť ostane prázdna. Podmienky, vzácnosť a postup opisuje [zoznam trofejí](TROFEJE.md).
