# Vizuálny štýl MyGym

Vychádza z vybraného smeru Apple Midnight a z obrazoviek overených na OnePlus. Téma patrí fitku. Android aj iOS zdieľajú obsah, komponenty a pravidlá výberu, systémové ovládanie sa prispôsobuje platforme.

## Paleta a prvky

| Použitie | Predvolený tmavý režim |
| --- | --- |
| Pozadie obrazovky | `#000000` |
| Grafitové karty | `#1C1C1E` |
| Zvýšené plochy | `#272729` |
| Hlavný text | `#FFFFFF` |
| Doplnkový text | `#98989F` |
| Akcent a hlavná akcia | `#DB2639` |
| Voliteľný neutrálny obrys | `#48484A` |

- Rozloženie je úsporné. Nadpis, popis a akciu pridaj tam, kde pomáhajú identifikovať obsah alebo ďalší krok. Fonty v MAUI spravuje `ThemeManager` a `MauiProgram`.
- Téma fitka má samostatné nastavenie polomerov kariet a tlačidiel, farieb tlačidiel aj obrysu kariet. Kruhové tlačidlá späť, pridať a upozornenia majú pevný kruh, menšiu bielu ikonu a jemne priesvitné pozadie.
- Primárna akcia má plnú farbu, sekundárna neutrálny obrys alebo grafitovú plochu podľa obrazovky, terciárna používa text. Kartu s jasnou akciou možno otvoriť z celej plochy.
- Segmenty majú spoločnú zaoblenú lištu bez obrysu. Tréning aj filtre používajú aktívnu červenú výplň, Návštevy používajú neutrálny segment. Zaoblenie vnútorného segmentu sleduje vonkajší tvar a jeho odsadenie.
- Hore je jemný prechod z hlavnej farby fitka. Pri posúvaní vyhasína do čiernej a pripnuté ovládanie zostáva čitateľné. Na fotografických kartách zabezpečí kontrast plynulý tmavý prechod pod textom. Spodné panely majú malé uchytenie na potiahnutie a konzistentné zatváranie.

## Referenčné obrazovky

| Obrazovka | Pravidlo pre ďalšiu úpravu | Referencia |
| --- | --- | --- |
| Domov | Vstup dostupný na prvý dotyk, poradie podľa návštevy, dva rozpoznateľné cviky v náhľade | [Snímka](../navrh/vizualy/domov-oznam-navstevy/oneplus-domov-2026-12-13.png) · [Prechod pri posune](../navrh/vizualy/domov-oznam-navstevy/android-paleta-a-prechod-140dp.jpg) |
| Tréning | Nadpis a plus hore, červený segment, jeden celoplošný dnešný plán, štvorcové fotokarty s dátumom | [Snímka](../navrh/vizualy/trening-maui-v2/oneplus-trening-2026-12-13.png) · [Vybrané rozloženie](../navrh/vizualy/trening-maui-v2/kombinovany-navrh.png) |
| Detail plánu | Každá séria samostatne, veľmi jemné číslo v strede hornej hrany, fotka ustupuje textu, červená akcia dole | [Snímky a zvolený variant](../navrh/vizualy/detail-planu-v12/README.md) |
| Editor plánu | Hlavné údaje priamo na karte, rozšírené akcie v detaile, veľká fotografia v hornom rohu, viditeľná poznámka pri zbalení | [Snímky editora](../navrh/vizualy/vytvorit-plan-v6/README.md) · [Poznámky](../navrh/vizualy/vytvorit-plan-v7/README.md) |
| Filtre | Postava pri silových cvikoch, dynamické zamerania, fotky po celej ploche vybavenia. Iba tento rad siaha po okraje a jemne mizne v smere ďalších kariet. | [Snímky](../navrh/vizualy/filtre-cvikov-v6/README.md) |
| Prihlásenie a výber fitka | Schválený základ prihlasovania, panel overenia s obálkou a výber fitka vo farbách prevádzky | [Prihlásenie a registrácia](../navrh/vizualy/auth-v2/A-schvalene.png) · [Predloha overenia](../navrh/vizualy/overenie-emailu-v1/C-s-obalkou.png) · [Výber fitka na OnePlus](../navrh/vizualy/vyber-fitka-v1/android-vyber-a-trening.jpg) |
