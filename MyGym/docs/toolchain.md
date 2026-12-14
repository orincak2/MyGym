# Nástroje

| Komponent | Lokálne prostredie |
| --- | --- |
| Host | Windows x64 |
| SDK a runtime | .NET SDK 10.0.402 a runtime 10.0.13 |
| UI | Microsoft.Maui.Controls 10.0.110, SourceGen |
| Android | compile/target SDK 36, minimum API 29, build-tools 36.0.0, JDK 21.0.8, balené arm64-v8a a x86_64 |
| iOS | Deklarované minimum iOS 17. Windows má balíky .NET iOS. Mac a Xcode neboli pripojené. |
| Balíky | Centrálne verzie v `Directory.Packages.props` a lockfiles |
| SQLite | Microsoft.Data.Sqlite.Core 10.0.10 a SQLitePCLRaw 3.0.3 s natívnym SQLite 3.50.4.5 |

Použil sa lokálny NuGet cache, pretože sandbox nemal prístup k NuGet feedu. V izolovanom Windows procese neprešiel VSTest handshake a Release linker nedokázal nadviazať spojenie s MSBuild task hostom. Testy prebehli priamym xUnit runnerom. Android Release/AOT sa overoval v lokálnom procese mimo sandboxu.

Na inom hoste použi [demo postup](demo.md). Výber natívnej alebo vlastnej spodnej lišty sa robí počas behu. Prípadný workaround zo Shell renderera Breathie sa musí podložiť reprodukciou na Macu alebo iPhone s MAUI 10.0.110.
