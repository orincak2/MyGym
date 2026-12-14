# Permanentky a partnerské vstupy v MyGym

## Nastavenie pre každé fitko

MyGym je spoločný systém pre viac fitiek. Poverená osoba v **Profil → Správa fitka → Permanentky** pripraví vlastné názvy, ceny, dĺžky platnosti, počet vstupov alebo neobmedzené čerpanie, zľavnené varianty a rozsah povolených zón. Počet jeden vytvorí jednorazový vstup. V súčasnej schéme má fitko k dispozícii päť zón so stabilnými identifikátormi. Každé fitko im v tom istom menu nastavuje vlastné názvy a pre každý produkt vyberie potrebné zóny. Úprava produktu sa použije pri ďalšom vystavení. K už vydanej permanentke patrí pôvodný názov, cena, rozsah aj platnosť.

## Ukážkový cenník zo snímky

Nasledujúce ceny a názvy sú referenčné dáta dodané používateľom. Vývojový server ich načíta pre ukážkové fitko. Produkčný katalóg sa vytvorí samostatne pre každú prevádzku.

| Produkt | Cena | Čerpanie v ukážke | Aktivity |
| --- | ---: | --- | --- |
| Vstup PRIME (zľavnený) | 5 € | Jeden vstup, v deň uvedený pri vydaní | PRIME |
| Vstup HYBRID | 5 € | Jeden vstup, v deň uvedený pri vydaní | HYBRID |
| Mesačná PRIME | 49 € | Vstupy bez počtového limitu, jeden kalendárny mesiac | PRIME |
| Mesačná PRIME (zľavnená) | 42 € | Vstupy bez počtového limitu, jeden kalendárny mesiac | PRIME |
| Mesačná HYBRID | 35 € | Vstupy bez počtového limitu, jeden kalendárny mesiac | HYBRID |
| Mesačná VITALITY | 59 € | Vstupy bez počtového limitu, jeden kalendárny mesiac | VITALITY |
| 3-mesačná PRIME | 130 € | Vstupy bez počtového limitu, tri kalendárne mesiace | PRIME |
| Ročná PRIME | 450 € | Vstupy bez počtového limitu, 12 kalendárnych mesiacov | PRIME |
| PRIME, 10 vstupov | 59 € | Desať vstupov, platnosť 60 dní | PRIME |

- **PRIME** pokrýva Fitness, HYROX, CrossFit a Fight Zone. **HYBRID** pokrýva HYROX, CrossFit a Fight Zone. **VITALITY** pridáva k PRIME Recovery Room.
- Snímka výslovne uvádza 60 dní pri desiatich vstupoch a nárok na zľavu pre študenta, dôchodcu a osobu so ZŤP. Recepcia pri vydaní potvrdí nárok na zľavu. Záznam obsahuje potvrdenie, dátum a autora. Číslo dokladu, fotografia a konkrétny dôvod zľavy sa neukladajú.
- Pri ukážke vykladáme „mesačná“ ako kalendárny mesiac od zvoleného dňa, používame jeden deň pre jednorazový vstup a rozsah PRIME dedia aj jeho dlhšie a zľavnené varianty. Pred reálnym nasadením fitko potvrdí tieto podmienky, spúšťanie platnosti a prípadné časové obmedzenia. Nečitateľná časť cenníka nad riadkami jednorazových vstupov zostáva otvorená.

## Ako sa čerpá vlastná permanentka

**Produkt** opisuje ponuku fitka a dĺžku v dňoch alebo mesiacoch, povolené aktivity, cenu v centoch a prípadný počet vstupov. **Vydaná permanentka** má vlastné dátumy, názov, cenu a rozsah aktivít. Úprava cenníka sa použije pri ďalšom vydaní. Oprávnená recepcia priradí produkt k overenému účtu prostredníctvom e-mailu a môže ho s odôvodnením zneplatniť.

Platnosť začína na začiatku zvoleného dňa v časovej zóne fitka. Končí sa začiatkom dňa po uplynutí dĺžky. Napríklad 60 dní od 5. decembra 2026 sa skončí 3. februára 2027 o 00.00 miestneho času. Posledný platný deň je 2. februára. Mesiace používajú posun kalendárneho dátumu vrátane kratších mesiacov. Domov a QR panel zobrazujú posledný platný dátum v zóne fitka.

Server rozlišuje budúci začiatok, aktívne, vyčerpané, exspirované a zneplatnené členstvo. Pri súbehu si člen vyberie konkrétnu permanentku alebo partnerskú metódu v existujúcom vstupnom paneli. Domov číta údaje pre aktívne fitko a používa existujúcu kartu. Rezervácia využíva doterajšie pravidlá a návšteva vznikne až po potvrdení vstupu.

Vlastný QR odkazuje na vydaný jednorazový pokus platný dve minúty. Pri príjme server overí oprávnenie recepcie, fitko, vlastníka, platnosť, pokrytú aktivitu a otvorenú návštevu. Ak je permanentka počtová, návšteva, záznam o čerpaní a potvrdenie sa zapíšu v jednej transakcii. Opakovanie operácie s rovnakým obsahom vráti pôvodné ID návštevy. Druhý pokus s použitým kódom sa odmietne. Odchodový QR aj ručné ukončenie pracujú s existujúcou návštevou. Tento rozsah pokrýva evidenciu a vstup, platby zostávajú mimo mobilu.

## MultiSport a UpBalansea

| Partner | Ako sa overuje | Čo eviduje MyGym |
| --- | --- | --- |
| MultiSport | Povolená forma závisí od zmluvy a prevádzky. Benefit Systems používa čítačku alebo partnerskú zónu. V podporovaných prevádzkach sa používa plastová karta s dokladom alebo virtuálna karta z My MultiSport. | Povolená aktivita a forma, interná návšteva, potvrdenie recepcie a referenčné číslo potvrdenia, ak ho poskytuje terminál. [Partnerské podmienky](https://multi-sport.sk/obchodne-podmienky-k-spolupraci-s-partnerom/) |
| UpBalansea | Zákazník ukáže QR v oficiálnej aplikácii a preukáže totožnosť. Recepcia ho uplatní pred aktivitou v UpKasa alebo schválenom riešení. Platí ponuka a limity konkrétneho programu a zmluvy. | Rovnaký typ záznamu návštevy, forma je oficiálna aplikácia. Aktívne zóny sa nastavujú podľa dohody pre dané fitko. [UpKasa pre partnerov](https://up-dejeuner.sk/partneri/nasa-ponuka/upbalansea) · [Pravidlá UpKasa](https://up-dejeuner.sk/partneri/nasa-ponuka/upbalansea-aplikaciaUpKasa-pravidla) · [Podmienky Balansea](https://cms.up-slovensko.sk/media/2807/1774967044-Pouzivatel_VPVP_BEN_05-26.pdf#page=4) |

Autoritou pre oprávnenie, akceptovanú aktivitu, typ karty, doplatok a limit v celej sieti je poskytovateľ. MultiSport spravidla povoľuje jeden vstup denne a Basic má navyše limit do 10 vstupov mesačne. Balansea tiež uvádza najviac jeden vstup za kalendárny deň a mesačný rozsah podľa zmluvy. MyGym navyše zabráni druhému záznamu toho istého programu, účtu a miestneho dňa vo vlastnej evidencii. Platné potvrdenie partnera samostatne preverí aj využitie v iných fitkách. Partnerská návšteva nemení zostatok domácej permanentky. [Podmienky MultiSport](https://multi-sport.sk/podmienky-uzivania-karty-multisport/) · [Podmienky Basic pre partnerov](https://multi-sport.sk/obchodne-podmienky-k-spolupraci-s-partnerom/) · [Limity Balansea](https://cms.up-slovensko.sk/media/2807/1774967044-Pouzivatel_VPVP_BEN_05-26.pdf#page=4)

### Aktivácia recepčného toku

1. Pre konkrétne fitko potvrď partnerstvo, identifikáciu prevádzky, aktivity a povolené formy. Správca v **Profil → Správa fitka → Partnerské vstupy** zapne ponuku daného partnera.
2. Recepcia overí držiteľa, aktivitu a výsledok v oficiálnom systéme. V tom istom menu cez **Zaevidovať vstup** zadá e-mail overeného člena a potvrdí prijatú návštevu. Ak systém partnera vstup neprijal alebo ho nevie potvrdiť, pracovník partnerský vstup nezaeviduje.
3. Použi jedno `operationId` na jedno prijatie. Ak terminál vracia stabilné referenčné číslo potvrdenej návštevy, zapíš ho ako `receiptReference`. Duplicitné referencie sa kontrolujú aj po zmene názvu prevádzky. Surový QR, číslo karty a fotografie dokladov nepatria do tohto poľa ani do logov MyGym.

### Automatické prepojenie

- **MultiSport.** Zverejnená zmluva Benefit Systems opisuje API pre externý vstupný systém. Sprístupnenie prevádzkovateľovi systému viaže na osobitnú zmluvu alebo dodatok a vydanie prístupových údajov. GYMIFY dokumentuje vlastné prepojenie, ktoré načíta kartu a synchronizuje potvrdený vstup. [Zmluva Benefit Systems, príloha Používanie API](https://www.tszh.sk/data-files/www/docpublishing/contracts/zmluva-benefit.pdf#page=10) · [Dokumentácia GYMIFY](https://docs.gymify.app/multisport-management/)
- **UpBalansea.** Up Déjeuner zverejňuje oficiálny postup s UpKasa. OnGym uvádza vlastnú API integráciu UpBalansea pre vstupný systém. Podmienky, rozsah a technické podklady pre samostatný MyGym musí potvrdiť Up Déjeuner. [Pravidlá UpKasa](https://up-dejeuner.sk/partneri/nasa-ponuka/upbalansea-aplikaciaUpKasa-pravidla) · [OnGym o vlastnej integrácii](https://ongym.sk/typy-prevadzok/klasicke-fitko/)

Po schválení spolupráce potrebujeme rozhranie a testovacie prístupy pre MyGym, identifikátory prevádzok a činností, oficiálny spôsob načítania dokladu a presnú interpretáciu výsledkov, opakovaní a stornovania. Overenie bude serverové po načítaní originálnej partnerskej karty alebo QR. Potvrdený vstup sa uloží k členskému účtu a prevádzke. Integrácia vstupu sama osebe nedáva oprávnenie vystavovať virtuálne karty poskytovateľa.

## API a oprávnenia

Trasy sú pod `/v1`. Identita a povolenia sa určujú z bearer relácie. `MembershipManage` spravuje katalóg a vydáva či zneplatňuje permanentky, `EntryConfirm` potvrdzuje prijatý vstup alebo odchod a `Admin` zapína partnerov. Tréner potrebuje zvlášť pridelené oprávnenie pre dané fitko.

| Trasa | Výsledok |
| --- | --- |
| `GET /me/memberships?gymId=…` | Moje vydané permanentky so zostatkom a rozsahom aktivít |
| `GET/PUT /gyms/{gymId}/membership-products` | Cenník, zmeny vykonáva `MembershipManage` |
| `GET/PUT /gyms/{gymId}/entry-areas` | Názvy vstupných zón, zmeny vykonáva `MembershipManage` |
| `POST /gyms/{gymId}/memberships` | Priradenie produktu podľa e-mailu, dátumu a `operationId` |
| `POST /gyms/{gymId}/memberships/{id}/revoke` | Zneplatnenie s evidenciou dôvodu |
| `GET /gyms/{gymId}/entry-partners` | Povolené formy a aktivity partnerov pre fitko |
| `GET/PUT /gyms/{gymId}/entry-partners/{partner}` | Správa konkrétnej schválenej prevádzky, vrátane vypnutej ponuky |
| `POST /gyms/{gymId}/entry-passes` | Vlastný časovo obmedzený QR pokus |
| `POST /gyms/{gymId}/entry-passes/{id}/confirm` | Prijatie vlastného vstupu pracovníkom |
| `POST /gyms/{gymId}/partner-entries` | Záznam vstupu prijatého v oficiálnom systéme partnera |
| `POST /visits/{id}/exit-pass` a `POST /gyms/{gymId}/exit-passes/{id}/confirm` | Vydanie a potvrdenie QR na odchod |
| `POST /visits/{id}/manual-exit` | Ručné ukončenie návštevy jej vlastníkom |

Správca zapne len potvrdzovaný rozsah. Napríklad `PUT /v1/gyms/{gymId}/entry-partners/1` s telom nižšie povolí vo fitku MultiSport pre Fitness a obe formy. `venueReference` nahraď identifikátorom zo spolupráce. Pre UpBalansea použi segment `2` a `formats: 1`.

```json
{
  "venueReference": "IDENTIFIKATOR-PREVADZKY-ZO-ZMLUVY",
  "areas": 1,
  "formats": 3,
  "enabled": true
}
```

Pri vydávaní permanentky najprv načítaj `productId` z katalógu fitka. Do `POST /v1/gyms/{gymId}/memberships` pošli `operationId`, `productId`, `email`, miestny deň `startsOn` vo formáte `YYYY-MM-DD` a pri zľavnenej verzii `discountEligibilityConfirmed: true`. Pri opakovaní po strate odpovede použije klient rovnaké `operationId` a rovnaké údaje.

Príklad prijatého vstupu MultiSport do ukážkového fitness. Hodnoty `partner` sú 1 pre MultiSport a 2 pre UpBalansea. `format` je 1 pre oficiálnu aplikáciu a 2 pre plastovú kartu. `area` je jedna aktivita z katalógu. Vývojové príklady používajú testovacie účty a referencie.

```json
{
  "operationId": "98102189-4126-44d3-bbd4-0eb0e2187703",
  "email": "martin@example.test",
  "partner": 1,
  "area": 1,
  "format": 1,
  "receiptReference": null
}
```

V `LocalApi` je možné skúsiť vlastný aj partnerský vstup cez označenú simulovanú čítačku. Vývojové trasy sa mapujú len v prostredí `Development`. Ostrý partnerský záznam vytvára pracovník na základe potvrdenia partnera. Produkčné aktivácie sa robia pre konkrétne fitko a dohodnutý rozsah. [Úplný OpenAPI kontrakt](openapi.yaml)
