# Architektúra

Core obsahuje prenosové typy a porty. Application zodpovedá za pravidlá a koordináciu. Infrastructure implementuje autoritatívne demo nad SQLite a transport REST. MyGym skladá služby cez DI a vykresľuje slovenské obrazovky.

Z Breathie je použitý princíp oddelenej inicializácie dát a čistého tréningového runtime, ako aj voľba natívneho menu na iOS 26+. MyGym používa parametrizované príkazy nad Microsoft.Data.Sqlite na serializovanom pracovnom vlákne. Demo stavy členstva, návštevy a výkonu majú oddelené životné cykly.

[SQLite async obmedzenia](https://learn.microsoft.com/en-us/dotnet/standard/data/sqlite/async) · [MAUI 10](https://learn.microsoft.com/en-us/dotnet/maui/whats-new/dotnet-10) · [Shell tabs](https://learn.microsoft.com/en-us/dotnet/maui/fundamentals/shell/tabs?view=net-maui-10.0)
