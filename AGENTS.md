# Práca na MyGym

- Komunikuj a dokumentuj po slovensky. Stav produktu a najbližšie kontroly sú v [odovzdaní](docs/ODOVZDANIE.md).
- Pri zmene obrazovky vychádzaj zo [zvoleného vizuálneho štýlu a štyroch referenčných obrazoviek](docs/VIZUALNY-STYL.md). Zachovaj jednoduché rozloženie a spoločné komponenty. Pracovný návrh označ za schválený po potvrdení používateľom.
- Režim LocalApi používa skutočné REST volania na lokálny vývojový server. Do aplikačného kódu nevkladaj adresy ani kľúče konkrétnej prevádzky. Osobné a trénerské funkcie sa riadia oprávneniami spoločného účtu.
- Pri zmene filtrov zachovaj rovnakú logiku dostupnosti v počítadlách aj vo výsledkoch. Pri úprave katalógu zachovaj ID cvikov a aktualizuj manifest. Testy spustíš podľa [README](README.md#testy).
- Do repozitára pridávaj ukážkové dáta zo zdrojového kódu a čitateľné konfigurácie s príkladmi hodnôt. Lokálne databázy, kľúče a profily podpisovania ukladaj mimo Git.
