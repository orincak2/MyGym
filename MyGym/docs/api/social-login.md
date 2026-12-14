# Google, Facebook a Apple v MyGym

## Konfigurácia

Serverové údaje sa zadávajú do `MyGym.Api/appsettings.SocialAuth.local.json`. Predlohou je `MyGym.Api/appsettings.SocialAuth.example.json`. Súbor s údajmi a kľúče `.p8` sú vynechané zo správy verzií. Pri nasadení umiestni konfiguračný súbor do pracovného adresára servera alebo dodaj hodnoty cez premenné prostredia, napríklad `SocialAuth__Google__ClientSecret`.

| Poskytovateľ | Nastavenie v serveri | Nastavenie u poskytovateľa |
| --- | --- | --- |
| Google | `Google.ClientId`, `Google.ClientSecret` | OAuth klient typu **Web application**. Povolený návrat `https://api.vasa-domena.sk/v1/auth/social/google/callback`. Povoľ cieľové publikum OAuth aplikácie. [Google OAuth pre webový server](https://developers.google.com/identity/protocols/oauth2/web-server) |
| Facebook | `Facebook.ClientId` je App ID. `Facebook.ClientSecret` je App Secret. `FacebookGraphVersion` má predvolenú hodnotu `v26.0`. | Pridaj Facebook Login, povoľ režim webového OAuth a návrat `https://api.vasa-domena.sk/v1/auth/social/facebook/callback`. Tlačidlo žiada `email` a `public_profile`. Pri vývojovom režime Meta používaj účet s rolou v Meta aplikácii. [Meta Facebook Login](https://developers.facebook.com/docs/facebook-login/) · [Verzie Graph API](https://developers.facebook.com/docs/graph-api/changelog/versions?locale=en_US) |
| Apple | `Apple.BundleId`, `Apple.TeamId`, `Apple.KeyId` a `Apple.PrivateKeyPath` k súboru `.p8`. | Povoľ **Sign in with Apple** pre iOS App ID a použi tomu zodpovedajúci provisioning profil. `BundleId` musí zodpovedať `ApplicationId` v iOS zostave. Natívny tok používa App ID a kód z iOS. [Nastavenie Apple](https://developer.apple.com/documentation/signinwithapple/configuring-your-environment-for-sign-in-with-apple) · [Overenie Apple na serveri](https://developer.apple.com/documentation/signinwithapple/verifying-a-user) |

`SocialAuth.ApiBaseUrl` je verejná HTTPS adresa vrátane `/v1/`. Adresy návratu v portáloch musia presne zodpovedať tejto adrese a trase v tabuľke. Android a iOS vracajú Google a Facebook zo systémového prehliadača do aplikácie na `com.companyname.mygym.auth://callback`. Apple na iOS používa systémový dialóg. [WebAuthenticator v MAUI](https://learn.microsoft.com/en-us/dotnet/maui/platform-integration/communication/authentication?view=net-maui-10.0)

Mobilná konfigurácia je v `MyGym/Rest.local.props` podľa `MyGym/Rest.example.props`. Obsahuje HTTPS adresu API a ID aplikácie. Načítava sa v režime `Rest`. Zostavu pre Android možno vytvoriť z koreňa solution:

```powershell
dotnet build MyGym/MyGym.csproj -f net10.0-android -c Release -p:MyGymDataMode=Rest
```

Pre iOS použi `-f net10.0-ios -p:MyGymDataMode=Rest` na hoste s Xcode a nastav podpis aplikácie s povoleným Apple prihlásením. Po zmene serverových údajov reštartuj API. Vývojová aplikácia `MyGym Local` používa ukážkové účty a simulované tlačidlá.

## Účet v databáze MyGym

Po úspešnom overení vznikne väzba v `auth_identities` s identifikátorom používateľa u poskytovateľa. Ďalšie prihlásenie vedie do rovnakého účtu MyGym aj pri zmene e-mailu u poskytovateľa. Pri novej identite sa vytvorí účet, keď poskytovateľ poskytne použiteľný e-mail.

Pre existujúci účet s rovnakým e-mailom sa najprv prihlás pôvodným spôsobom. V **Profil → Účet → Prepojené účty** potvrď príslušného poskytovateľa. Prepojenie vyžaduje reláciu pôvodného účtu a súhlas v prihlasovacom okne poskytovateľa.

API overuje účty u poskytovateľov a potom vydáva vlastné tokeny MyGym. Návrat z prehliadača obsahuje jednorazový lístok pripútaný k pôvodnému pokusu v aplikácii. Natívny tok Apple posiela kód, identifikačný token a dôkaz pokusu cez HTTPS. Mobil uchováva tokeny MyGym v SecureStorage.
