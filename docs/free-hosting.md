# Gratis hosting voorbereiden

Render draait Angular en de API samen. Neon bewaart de relationele gegevens, Supabase bewaart de bestanden, en de sessiesleutels staan versleuteld in PostgreSQL.

## Voorgestelde combinatie

- **Render Free** draait Angular en de ASP.NET API samen in één Dockercontainer. De gratis dienst slaapt na 15 minuten inactiviteit; opnieuw starten kan ongeveer een minuut duren. Lokale bestanden verdwijnen bij herstart/redeploy. Gebruik geen betaald plan of betaalde disk. Zonder betaalmethode worden overschrijdingen van onder meer bandbreedte opgevangen door opschorting in plaats van extra facturatie. Zie [Render Free](https://render.com/docs/free).
- **Neon Free** bewaart accounts en administratieve gegevens in PostgreSQL. Het gratis abonnement vereist geen betaalkaart. Bij het bereiken van de compute- of netwerklimiet kan Neon de compute pauzeren. Houd het MIRA-project op Free. Zie [Neon Free](https://neon.com/pricing).
- **Supabase Free**, uitsluitend een private Storage-bucket, bewaart documenten en afbeeldingen buiten Render. Het gratis plan bevat 1 GB bestandsopslag en heeft gebruikslimieten; gratis projecten kunnen bij inactiviteit worden gepauzeerd. Blijf op Free. Zie [prijzen](https://supabase.com/pricing) en [private opslag](https://supabase.com/docs/guides/storage/quickstart).

Dit is geschikt om een klein persoonlijk project gratis online te proberen. Beschikbaarheid zonder onderbrekingen is binnen deze gratis abonnementen niet gegarandeerd. Gebruik voorlopig de gratis hosting-URL; een eigen domein is niet nodig.

## Render instellen

1. Gebruik een Neon Free-project. Bewaar de directe Npgsql-verbinding van de vorm `Host=<Neon-host>;Port=5432;Database=<database>;Username=<rol>;Password=<geheim>;SSL Mode=VerifyFull` als Render-secret `ConnectionStrings__MiraDatabase`.
2. Maak in een Supabase Free-project een **private** bucket `mira-documents`. Stel de project-URL en server-side sleutel in als `Supabase__Url` en `Supabase__ServiceKey`. Zet deze sleutel alleen in het backendgeheim van Render.
3. Render genereert `DataProtection__Key` bij het aanmaken van de Blueprint. Die AES-sleutel versleutelt de sessiesleutels in PostgreSQL. Bewaar bij een productieback-up ook deze Render-secret.
4. Maak de Render Blueprint uit `render.yaml` aan op **Free**. De API gebruikt de HTTPS-origin die Render toewijst en past de PostgreSQL-migraties toe bij het opstarten.
5. Controleer inloggen, een bezitting toevoegen, document uploaden en downloaden en de detailpagina rechtstreeks openen. Herhaal de controle na een herstart.
6. Activeer de GitHub-deployjob pas nadat de dienst, private opslag en gratis abonnementen zijn geverifieerd.

## Welke code is nu gewijzigd, en waarom?

| Bestand | Wijziging | Wat je ervan leert |
| --- | --- | --- |
| `Dockerfile` | Bouwt Angular met Node 24, publiceert de API met .NET 10 en kopieert beide naar één runtime-image. | Een multi-stage build houdt buildgereedschap buiten de uiteindelijke container. `wwwroot` bevat de publieke Angularbestanden. De runtime gebruikt een niet-rootgebruiker en poort 10000. |
| `.dockerignore` | Sluit lokale builds, dependencies, Git, uploads en gangbare geheimenbestanden uit van de buildcontext. | Docker krijgt alleen de benodigde bronbestanden. Secrets horen als runtime-configuratie op de host; de ignorelijst vervangt geen controle op hardcoded secrets. |
| `src/backend/Mira.API/Program.cs` | Voegt `UseDefaultFiles`, `UseStaticFiles`, `/health` en route-fallbacks toe. | ASP.NET serveert Angular op dezelfde origin als `/api`. Een detail-URL krijgt `index.html`, waarna Angular routeert. Een onbekende API-route krijgt geen HTML-pagina terug. Alleen `wwwroot` wordt publiek geserveerd. |
| `tests/Mira.API.Tests/HostedFrontendTests.cs` | Test directe browserroutes, onbekende API- en bestandsroutes, de healthcheck en afscherming van assets. | Integratietests controleren de echte HTTP-pipeline. De test gebruikt een tijdelijke frontendpagina en heeft geen werkende SQL-server nodig. |
| `docs/free-hosting.md` | Legt de hostingroute, kostenbeperkingen en nog ontbrekende onderdelen vast. | Configuratie en operationele beperkingen horen bij een bruikbare deployment, naast de applicatiecode. |

De Angularbroncode, het wachtwoordbeleid en het datamodel zijn in deze hostingstap niet gewijzigd. De eerder afgeronde frontendfuncties en wachtwoordaanpassing staan al op `main` via PR #9.

## Lokale controle

```powershell
dotnet test Mira.slnx -c Release
npm run build --prefix src/frontend
# Vereist een draaiende Docker Desktop Linux-engine:
docker build -t mira:local .
```

GitHub Actions bouwt en start de Docker-image. De backend gebruikt op Render externe opslag en gebruikt lokaal standaard de private map in de ontwikkelomgeving.

## GitHub CI/CD

De workflow draait bij pull requests naar `main` en pushes naar `main`. Ze test .NET en Angular, bouwt de productiecontainer en controleert de healthcheck, frontendroutering en API-404. Standaard GitHub-runners zijn gratis zolang de repository publiek blijft. De workflow bewaart geen buildartefacten.

Zodra de Render-service volledig is ingericht, zet je de automatische deploys in Render op **Off**. Bewaar de Render Deploy Hook als GitHub-secret `RENDER_DEPLOY_HOOK` in de omgeving `production` en zet de repositoryvariabele `RENDER_DEPLOY_ENABLED` op `true`. GitHub stuurt dan na een groene push naar `main` de geteste commit naar Render. De workflow bevestigt dat Render de aanvraag aanvaardt. De uitkomst van de deployment staat in Render bij **Events**.

## Lokaal ontwikkelen met PostgreSQL

Gebruik een **aparte Neon-branch voor lokaal werk**, binnen het gratis quotum van MIRA. Een eigen lokale PostgreSQL-server werkt ook. Zet de Npgsql-verbinding in de .NET User Secrets van `src/backend/Mira.API` onder `ConnectionStrings:MiraDatabase`. Gebruik voor Neon `SSL Mode=VerifyFull`. Bewaar de productieverbinding apart als Render-secret.

Pas het schema toe op de gekozen ontwikkelomgeving:

```powershell
dotnet ef database update --project src/backend/Mira.Infrastructure --startup-project src/backend/Mira.API
```

De nieuwe migratie maakt een PostgreSQL-schema aan. Bestaande SQL Server-records en lokale bestanden verhuizen pas met een afzonderlijke gecontroleerde gegevensoverdracht.
