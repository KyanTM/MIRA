# Gratis hosting voorbereiden

Status: de gezamenlijke Dockerbuild en frontend-routing zijn voorbereid. **Nog niet deployen met persoonlijke gegevens.** Externe documentopslag, blijvende versleutelde Data Protection-sleutels en configuratie voor de hostingproxy en database-migraties zijn nog niet geïmplementeerd. De automatische goedkeuringscontrole vraagt hiervoor expliciete toestemming.

## Voorgestelde combinatie

- **Render Free** draait Angular en de ASP.NET API samen in één Dockercontainer. De gratis dienst slaapt na 15 minuten inactiviteit; opnieuw starten kan ongeveer een minuut duren. Lokale bestanden verdwijnen bij herstart/redeploy. Gebruik geen betaald plan of betaalde disk. Zonder betaalmethode worden overschrijdingen van onder meer bandbreedte opgevangen door opschorting in plaats van extra facturatie. Zie [Render Free](https://render.com/docs/free).
- **Azure SQL Free** bewaart accounts en administratieve gegevens. De gratis aanbieding omvat maandelijks 100.000 vCore-seconden en 32 GB data per database. Kies expliciet **Auto-pause the database until next month**; zo wordt deze database gepauzeerd wanneer de gratis compute op is. Andere Azure-resources kunnen wel kosten veroorzaken. Beschikbaarheid hangt af van je abonnement. Zie [Azure SQL Free](https://learn.microsoft.com/en-us/azure/azure-sql/database/free-offer?view=azuresql).
- **Supabase Free**, uitsluitend een private Storage-bucket, bewaart documenten en afbeeldingen buiten Render. Het gratis plan bevat 1 GB bestandsopslag en heeft gebruikslimieten; gratis projecten kunnen bij inactiviteit worden gepauzeerd. Blijf op Free. Zie [prijzen](https://supabase.com/pricing) en [private opslag](https://supabase.com/docs/guides/storage/quickstart).

Dit is geschikt om een klein persoonlijk project gratis online te proberen. Beschikbaarheid zonder onderbrekingen is binnen deze gratis abonnementen niet gegarandeerd. Gebruik voorlopig de gratis hosting-URL; een eigen domein is niet nodig.

## Wat jij straks stap voor stap doet

De stappen hieronder beschrijven de gekozen route. De ontbrekende code en exacte aanvullende omgevingsvariabelen moeten eerst worden afgerond en getest.

1. Maak een Azure-account met toegang tot de SQL Free-aanbieding. Maak de database via die aanbieding, kies de automatische pauze bij het gratis maandlimiet en controleer de kostenraming voordat je bevestigt. Bewaar de SQL-verbindingsgegevens privé.
2. Maak een Supabase-project binnen een Free-organisatie en een **private** bucket `mira-documents`. Maak de bucket niet publiek en voeg geen publieke toegangspolicy toe. De backend-secret blijft uitsluitend op de server; nooit in Angular, Git of een screenshot.
3. Verbind Render met je GitHub-account en selecteer de MIRA-repository. Maak een Web Service met runtime **Docker**, repository-root als buildcontext en `Dockerfile` als Dockerfile. Kies **Free**, geen betaalde toevoegingen. Wacht met de eerste bruikbare deployment tot de ontbrekende hostingcode is afgerond.
4. Noteer de toegewezen HTTPS-URL. Stel `FrontendOrigin` op exact die origin in, zonder pad of afsluitende slash. Stel `ConnectionStrings__MiraDatabase` in via Render Environment met de Azure SQL-connectionstring en versleutelde verbinding (`Encrypt=True;TrustServerCertificate=False`). Deel of commit deze waarden niet.
5. Sta in de Azure SQL-firewall alleen de benodigde uitgaande Render-IP-adressen toe. Voor een eenmalige lokale databasebewerking kun je ook tijdelijk je eigen IP toestaan. Kies niet zomaar toegang voor alle IP-adressen.
6. Voeg na afronding van de implementatie de instellingen voor private documentopslag, persistente sleutels, proxyverwerking en migraties toe. Hiervoor volgen dan exacte namen en een gecontroleerd sleutelgeneratiecommando; deze opties bestaan nu nog niet.
7. Stel Render Health Check Path in op `/health`. Deze route controleert of de webserver draait en spreekt de database niet aan. Zij bewijst dus niet dat inloggen of opslag werkt.
8. Deploy de afgeronde Git-branch na review. Controleer registratie, inloggen, een bezitting aanmaken, document uploaden/downloaden, een garantie toevoegen en rechtstreeks openen/verversen van een detailpagina. Test daarna nogmaals na een herstart: documenten en sessiesleutels moeten behouden blijven.
9. Controleer regelmatig de gratis quota. Bewaar daarnaast een eigen back-up van belangrijke documenten en gegevens. Activeer geen betaalde upgrade om een gratis limiet automatisch te omzeilen.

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

De afzonderlijke frontend- en backendbuild zijn uitgevoerd. De Docker-image zelf is nog niet gebouwd omdat de Docker-engine niet draaide. De huidige lokale bestandsopslag is niet geschikt voor de voorgestelde tijdelijke Render-container.

## GitHub CI/CD

De workflow draait bij pull requests naar `main` en pushes naar `main`. Ze test .NET en Angular, bouwt de productiecontainer en controleert de healthcheck, frontendroutering en API-404. Standaard GitHub-runners zijn gratis zolang de repository publiek blijft. De workflow bewaart geen buildartefacten.

Zodra de Render-service volledig is ingericht, zet je de automatische deploys in Render op **Off**. Bewaar de Render Deploy Hook als GitHub-secret `RENDER_DEPLOY_HOOK` in de omgeving `production` en zet de repositoryvariabele `RENDER_DEPLOY_ENABLED` op `true`. GitHub stuurt dan na een groene push naar `main` de geteste commit naar Render. De workflow bevestigt dat Render de aanvraag aanvaardt. De uitkomst van de deployment staat in Render bij **Events**.
