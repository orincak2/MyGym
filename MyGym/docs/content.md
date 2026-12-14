# Obsah demo knižnice

Import vytvoril 255 záznamov so zdrojovým ID, stabilným MyGym ID, slovenským názvom, stručnými adaptovanými krokmi, pôvodným anglickým opisom, hlavnou partiou, typom pohybu a schémou merania. Kurátorované jadro má 50 cvikov. Pripravené kombinácie sú viazané na konkrétne vybavenie v dvoch ilustračných fitkách. Dostupnosť znamená existenciu kompletnej potvrdenej kombinácie. Ukážkový inventár nepredstavuje inventár prevádzky.

Verzia obsahu je 2. Zahŕňa partie, dynamické zamerania a doplnené zostavy vybavenia pre 255 cvikov. Migrácia aktualizuje existujúce záznamy podľa stabilných ID a zachová používateľské plány a výbery. Zdrojový commit exercises-dataset je `7455efae41b330c265e7cd4b78dfa848e7ce5ebd`. [Manifest a SHA-256](../MyGym.Infrastructure/Content/manifest.json) · [Import a slovenské podklady](../content) · [MIT licencia dát](../content/EXERCISES-DATASET-LICENSE.txt) · [Tabuľka priradení](../../navrh/vizualy/filtre-cvikov-v6/katalog-255.csv)

## Médiá

[Manifest médií](../MyGym.Infrastructure/Content/media-manifest.json) eviduje zdroj a stav práv pre všetkých 255 položiek. Pre použitie v MyGym chýba písomné oprávnenie Gym visual na konkrétne súbory a rozsah distribúcie. V balíku je nula GIFov z archívu. Pripravený prehrávač prijme položku označenú `licensed-for-app`, overí SHA-256, uloží do obmedzenej cache a zobrazí atribúciu. Momentálnu animáciu zastavuje pri odchode z detailu a pri prechode aplikácie do pozadia. Funkčnosť prehrávania s licencovaným balíkom treba overiť na zariadeniach.

Po doložení oprávnenia doplň relatívne cesty, hash a atribúciu a ulož súbory do app balíka pod `exercise-media/`. Zmena obsahu musí zvýšiť verziu a aktualizovať hash manifestu. [Pôvodný NOTICE](../content/EXERCISES-DATASET-NOTICE.md).

Ilustračný vizuál voľných váh pochádza z používateľovej lokálnej referencie Century Arena, zo súboru `site/assets/gym-reel/02-volne-vahy.png`. V demo balíku sú aj pôvodné fonty Open Sans z MAUI šablóny. Druhé fitko používa písmo zariadenia. Slovenské kroky sú implementačné adaptácie, nezávislá odborná revízia prekladov a párovania k médiám neprebehla.
