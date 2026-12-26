# CrossSellIQ | Logboek en portfolio

**Nicolas Diaz Valencia** · Applied Data Intelligence · Thomas More

**Cloud & Ops en Artificial Intelligence** · Academiejaar 2026–2027 · Stand op 26 december 2026

[Live demo](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/) · [Opdracht](Cloud%26Ops_INTRO.pdf) · [Handleiding](../README.md) · [Cloudarchitectuur](deployment.md)

## Mijn project in het kort

**Welke vijf producttypes en welke twaalf producten zal een bestaande H&M-klant de komende zeven dagen waarschijnlijk kopen?**

Ik vergelijk twee ranglijsten voor dezelfde klant. De eerste volgt wat de voorbije week populair was. De tweede houdt ook rekening met de eigen aankoopgeschiedenis. De assistent kan de lijst filteren of een aanbeveling toelichten.

Bij de [test met 31.485 kopers](#laatste-modelresultaten) steeg het gemiddelde aandeel gekochte producten dat in de top twaalf stond van **5,77% naar 11,51%**. De [live demo](#voorbereiding-op-de-demo) laat zien hoe de rangschikking per klant verschilt.

## Planning en uitvoering

Mijn projectvoorstel werd goedgekeurd. De deadline voor het voorstel was 30 september. De sessies hieronder vonden plaats in 2026. De aankoopgegevens komen uit de periode 2018 tot 2020.

| Milestone | Deadline | Bereikt op | Wat toen werkte | Bewijs |
|---|---|---|---|---|
| [1. Lokale aanbevelingen](#1-lokale-aanbevelingen) | 16 okt | 10 okt | Pipeline, API en webpagina | [PR #3](https://github.com/r1057802/crosssell-iq/pull/3) |
| [2. Docker en automatische builds](#2-docker-en-automatische-builds) | 13 nov | 12 nov | Twee containers en CI, met de CSV-bestanden vooraf lokaal | [PR #7](https://github.com/r1057802/crosssell-iq/pull/7) |
| [3. Azure en automatische deployment](#3-azure-en-automatische-deployment) | 4 dec | 20 nov | Publieke site, automatische deployment en kostenbewaking | [PR #16](https://github.com/r1057802/crosssell-iq/pull/16) |
| [4. Personalisatie en AI-assistent](#4-personalisatie-en-ai-assistent) | 18 dec | 11 dec | Aanbevelingen op twee niveaus, vergelijking en assistent | [PR #22](https://github.com/r1057802/crosssell-iq/pull/22) |

De documentatie van milestone 4 volgde op 13 december. Na de deadlines volgden de [correctie en publicatie op 21 december en de proeven en publicatie van 24 tot 26 december](#controle-na-de-milestones). Daarna bespreek ik mijn [persoonlijke eindreflectie](#persoonlijke-eindreflectie), de [leerbewijzen](#leerpaden-en-bewijs) en de [demo](#voorbereiding-op-de-demo).

### Planning en geschatte werktijd

Voor de vier milestones samen schat ik **34 tot 43 uur** werk. Mijn oorspronkelijke planning vermeldt taken en deadlines. De geplande en bestede uren staan nergens volledig genoteerd. De Microsoft Learn-modules en het werk na de milestones vallen buiten deze schatting.

| Milestone | Oorspronkelijk plan | Werkdagen volgens de notities en projectbestanden | Geschatte tijd |
|---|---|---|---:|
| 1. Lokale versie | Pipeline 1 t/m 5 okt, API 6 t/m 12 okt, webpagina 13 en 14 okt, eindtest 15 okt | 1, 2, 4, 8 en 10 okt | 13–15 uur |
| 2. Containers | API en pipeline apart bouwen, daarna samen starten en testen | 4, 7, 8 en 12 nov | 4–6 uur |
| 3. Cloud | De app publiceren en automatische deployment instellen vóór 4 dec | 19 en 20 nov | 5–6 uur |
| 4. Model en assistent | Persoonlijke aanbevelingen vergelijken met populariteit en de lijst via de assistent verfijnen vóór 18 dec | 20, 21 en 29 nov en 4, 5, 10, 11 en 13 dec | 12–16 uur |

<details>
<summary>Hoe heb ik de uren geschat?</summary>

Ik vergeleek de [oorspronkelijke sessienotities](https://github.com/r1057802/crosssell-iq/blob/68835781957609c40630d00c7ac4165a56ae9194/docs/logbook.md) met de 64 commits tot en met PR #23, lokale Git-activiteiten zoals branchwissels en pushes, en tijdstippen van projectbestanden. Op 8 oktober lagen de eerste en laatste commit ruim zes uur uit elkaar. Hoeveel van die tijd ik actief werkte, is onbekend. Op 11 december bundelde ik werk van verschillende dagen in enkele commits.

1. Per werkdag telde ik de tijd tussen opeenvolgende activiteiten op, met een maximum van één uur per tussenperiode. Op 20 november rekende ik de middag bij de cloud en de late avond bij de productaanbevelingen. Op 10 december liet ik de lange pauze tussen 16.30 en 21.38 uur rond de modeltraining volledig buiten beschouwing.
2. Dat geeft per milestone achtereenvolgens 602, 143, 268 en 497 minuten. Voor voorbereiding en afronding buiten de zichtbare activiteiten rekende ik per vermelde werkdag met een halfuur tot één uur extra. Op een dag met één of geen tijdstip, zoals de modelplanning van 4 december, is dat de volledige schatting.
3. Ik rondde per milestone af op hele uren. Bij Docker zijn dat bijvoorbeeld 143 minuten plus vier keer 30 tot 60 minuten, afgerond 4 tot 6 uur. De uitkomst blijft onzeker omdat Git ook pauzes kan meetellen en lezen of testen vaak geen sporen achterlaat.

</details>

## 1. Lokale aanbevelingen

Ik wilde een klant kunnen kiezen op een lokale webpagina en met één API-oproep een eerste lijst met aanbevelingen krijgen.

| Sessie | Datum | Gepland | Uitgevoerd en gecontroleerd |
|---|---|---|---|
| 1 | 1 okt | Project starten en H&M-data inladen | Ik downloadde drie CSV-bestanden, maakte de Python-omgeving aan en bouwde Bronze met een laadlogboek. |
| 2 | 2 okt | Bronze controleren en Silver bouwen | In VS Code stond nog een oude versie van het notebook zonder laadlogboek open. Na herstel slaagden de 17 Silver-controles. Een tweede run vond geen nieuwe bestanden. |
| 3 | 4 t/m 8 okt | Gold en uitvoerbare scripts maken | Ik maakte de populariteitslijst en twaalf voorbeeldklanten. Alle 43 controles op de drie lagen slaagden. |
| 4 | 8 okt | Pipeline samenvoegen en API starten | Ik draaide de pipeline twee keer en controleerde dat de data gelijk bleef. De regel `data/` sloot ook de API-map `Data` uit. Met `/data/` negeert Git alleen de datamap in de hoofdmap. |
| 5 | 10 okt | API, tests, webpagina en handleiding afwerken | De lokale versie gaf aanbevelingen via `GET /api/recommendations/{customerId}`. Alle 24 tests slaagden. |

### Van aankoop naar aanbeveling

De drie CSV-bestanden bevatten 31.788.324 transacties van 20 september 2018 tot en met 22 september 2020, 1.371.980 klanten en 105.542 artikelen. Met DuckDB kon ik die transacties in SQL verwerken zonder het volledige bestand in pandas te laden.

| Laag | Wat ik deed | Waarom |
|---|---|---|
| Raw | De originele Kaggle-bestanden apart bewaren | Ik kan opnieuw beginnen vanaf de bron. |
| Bronze | Alle velden als tekst inladen en het bronbestand en de laadtijd bijhouden | De nul vooraan in een artikelnummer blijft bewaard. Een geslaagde lading en de registratie ervan horen bij elkaar. |
| Silver | Types corrigeren, transacties toevoegen en klant- en artikelrecords bijwerken met `MERGE` | Zonder aantalkolom kan ik identieke transactieregels niet veilig verwijderen. Ik controleer daarom per bestand wat al geladen is. |
| Gold | Kopers per productgroep tellen en de aankoopgeschiedenis per klant samenvatten | De API kan met kleine tabellen werken. In deze eerste versie sloot ik al gekochte groepen uit. |

### Wat ik in de notebooks controleerde

In [Bronze](../notebooks/01_bronze.ipynb) bewaarde ik per rij het bronbestand en de laadtijd. De gegevens en het laadlogboek worden samen opgeslagen. Als ik een bestand vervang en de naam behoud, slaat een gewone run het over. Dan moet ik de laag opnieuw opbouwen met `FULL_REFRESH`.

In [Silver](../notebooks/02_silver.ipynb) liet ik ontbrekende waarden voor `FN` en `Active` op `NULL` staan. Een leeg veld zegt onvoldoende om te besluiten dat de klant inactief is. Ik liet de postcode weg omdat ik die voor de aanbevelingen niet nodig had. De prijs is geschaald en kan ik dus niet als eurobedrag tonen.

### Een fout die ook de gebruiker zou zien

Bij de controle vond ik 506 klanten die alleen artikelen uit de groep `Unknown` kochten. Ze hadden net als klanten zonder aankopen nul groepen in de aanbevelingstabel. De melding dat ze nog nooit iets hadden gekocht zou dus fout zijn. Ik liet de API en de pagina specifiek spreken over aankopen in een **aanbeveelbare categorie**.

Ik verdeelde het werk in de API over drie lagen. De controller verwerkt de aanvraag, de service bepaalt de aanbevelingen en de repository leest Gold. Zo kon ik de beslisregels ook met een testversie van de repository controleren. Op de echte database gaf een ongeldig nummer `400`, een onbekende klant `404` en een verkeerd databasepad `503`.

De pipeline was op 8 oktober klaar, drie dagen later dan gepland. De API en webpagina waren op 10 oktober af, waardoor de geplande testbuffer van 15 oktober overbleef.

**Bewijs**

[Bronze](../notebooks/01_bronze.ipynb) · [Silver](../notebooks/02_silver.ipynb) · [Gold](../notebooks/03_gold.ipynb) · [Pipeline](../pipeline/run_pipeline.py) · [Kwaliteitscontroles](../pipeline/check_quality.py) · [PR #3](https://github.com/r1057802/crosssell-iq/pull/3)

## 2. Docker en automatische builds

Ik wilde dat iemand anders de toepassing kon starten en dat GitHub bij iedere push zou controleren of de code bouwt en de tests slagen.

| Sessie | Datum | Gepland | Uitgevoerd en gecontroleerd |
|---|---|---|---|
| 6 | 4 nov | Docker installeren en de aanpak kiezen | Ik werkte mijn lokale `main` bij en splitste de opdracht op in de API, de pipeline, Compose en de automatische build. |
| 7 | 7 nov | Beide containers bouwen en CI instellen | Ik maakte twee Dockerfiles, koppelde de services met Compose en liet GitHub Actions de .NET-tests en beide builds uitvoeren. |
| 8 | 8 nov | De eerste versie samenvoegen | Ik voegde PR #4 samen en controleerde hoe de webpagina en API hetzelfde adres gebruiken. |
| 9 | 12 nov | De Dockerfiles vereenvoudigen | Ik verduidelijkte de bouwstappen en verwijderde overbodige instellingen voor de gebruiker van de pipelinecontainer. |

### Waarom de volgorde telt

De Python-container schrijft de database. De API start pas na een geslaagde pipeline en krijgt alleen leestoegang tot het databasebestand. Anders zou de API al vragen kunnen ontvangen terwijl de tabellen nog opgebouwd worden. De HTML, CSS en JavaScript staan in `wwwroot`. Daardoor volstaat één adres voor de volledige toepassing.

Voor de API gebruikte ik een aparte bouwomgeving met de .NET SDK. In het uiteindelijke image komen alleen de runtime en de gepubliceerde toepassing. Beide containers draaien zonder rootrechten. De Docker-build neemt alleen de toegelaten mappen en bestanden mee.

### Starten vanaf een nieuwe clone

De gebruiker downloadt de drie CSV-bestanden met een eigen Kaggle-account en plaatst ze in `data/raw`. Daarna start de volledige stack met `docker compose up --build -d`. Die handmatige voorbereiding blijft een voorwaarde bij een nieuwe clone. De [installatiehandleiding](../README.md) beschrijft de stappen.

Op 12 november maakte ik meerdere pull requests in beide richtingen om twee branches gelijk te houden. In de volgende milestone vertrok ik van een bijgewerkte `main` met een nieuwe werkbranch.

**Bewijs**

[API-image](../Dockerfile) · [Pipeline-image](../Dockerfile.pipeline) · [Compose](../compose.yaml) · [GitHub Actions](../.github/workflows/ci.yml) · [PR #4](https://github.com/r1057802/crosssell-iq/pull/4) · [PR #7](https://github.com/r1057802/crosssell-iq/pull/7)

## 3. Azure en automatische deployment

Ik wilde de toepassing bereikbaar maken via één publieke URL en geteste wijzigingen op `main` automatisch uitrollen.

| Sessie | Datum | Gepland | Uitgevoerd en gecontroleerd |
|---|---|---|---|
| 10 | 19 nov | De eerste cloudversie publiceren en CD instellen | Ik exporteerde Gold, koppelde Azure Files en publiceerde het API-image. Na een correctie aan de aanmelding slaagden alle drie de jobs. De website, aanbevelingen, HTTPS en foutcodes werkten. |
| 11 | 20 nov, voormiddag | Privacy en gebruiksvoorwaarden afwerken | Ik documenteerde onder meer logbewaring en contactmogelijkheden. De 29 tests slaagden en ik controleerde de pagina’s op de publieke site. |

### Twee aparte routes naar Azure

| Onderdeel | Werkwijze bij milestone 3 |
|---|---|
| Applicatie | Na een merge naar `main` bouwde en testte GitHub Actions de code, publiceerde het image in GitHub Container Registry en rolde het uit naar Azure Container Apps. Daarna controleerde de workflow `/health`. |
| Data | Ik draaide de pipeline lokaal, vergeleek bij de export de aantallen per Gold-tabel met de bron, uploadde de database naar Azure Files en herstartte de revisie. De API las het bestand via een alleen-lezenkoppeling. |

Bij de uitbreiding met modeltabellen zette ik eerst de bijgewerkte database klaar. De oude applicatie kon de extra tabellen negeren en de nieuwe had ze nodig. Voor volgende updates staat er sinds 25 december een [procedure met aparte bestandsversies](deployment.md#updating-the-database-in-the-cloud) klaar. De eerste volledige publicatie staat bij [sessie 23](#van-training-naar-de-live-demo).

### Drie problemen bij de eerste deployment

| Wat ging mis? | Wat heb ik gedaan? | Hoe heb ik het gecontroleerd? |
|---|---|---|
| Mijn studentenabonnement liet de gekozen regio niet toe. De eerste containeromgeving ondersteunde ook geen gekoppelde opslag. | Ik controleerde het Azure-beleid, koos Germany West Central en maakte de omgeving opnieuw aan met `WorkloadProfiles`. | De container kon de database op de share lezen. |
| Azure weigerde de aanmelding van GitHub Actions met `AADSTS700213`. | Ik vergeleek het OIDC-subject uit het foutbericht met de ingestelde vertrouwensregel en corrigeerde die voor de repository en `main`. | Na het herstarten van de mislukte job draaide Azure het image van de juiste commit. |
| De upload stopte bij 9,9%. De live app las een onvolledig bestand. | Ik herhaalde de upload tot 100% en herstartte de revisie. | Ik controleerde de healthcheck én een echte aanbeveling en documenteerde het herstel. |

### Kosten en beschikbaarheid

De app schaalt tussen nul en één actieve container met 0,5 vCPU en 1 GiB geheugen. Dat bespaart rekentijd bij weinig verkeer. Het eerste bezoek kan daardoor langer duren. Ik stelde een maandbudget van 10 in de facturatievaluta van het abonnement in. Bij 50%, 80% en 100% volgt een e-mail. De resources blijven draaien als het budget bereikt is. De opslagshare had op 25 december een quotum van 1 GiB.

**Bewijs**

[Architectuur, kosten en herstel](deployment.md) · [Containerconfiguratie](../deploy/containerapp.template.yaml) · [Gold-export](../pipeline/export_gold.py) · [PR #12](https://github.com/r1057802/crosssell-iq/pull/12) · [PR #16](https://github.com/r1057802/crosssell-iq/pull/16)

## 4. Personalisatie en AI-assistent

Ik wilde voor twee klanten verschillende aanbevelingen kunnen tonen, het model vergelijken met een eenvoudige populariteitslijst en de lijst via een vraag kunnen verfijnen.

| Sessie | Datum | Gepland | Uitgevoerd en gecontroleerd |
|---|---|---|---|
| 12 | 20 nov, avond | Categorieën concreter maken | Ik voegde de vijf populairste producten per categorie toe. Met `product_code` telde ik de kleuren van hetzelfde artikel samen. |
| 13 | 21 nov | De modelaanpak plannen | Ik controleerde de productlijsten op de website en werkte de eerste opzet uit voor een chronologische evaluatie en de assistent. |
| 14 | 29 nov | Controleren wat al op GitHub stond | Ik vergeleek de export met de tabellen die de API gebruikt, controleerde de resultaten van het Gold-notebook en vulde het logboek aan met de leerbewijzen. |
| 15 | 4 en 5 dec | De eerste persoonlijke aanbevelingen bouwen | Ik trainde een eerste model voor nieuwe productgroepen binnen 30 dagen. De winst tegenover populariteit was klein. De assistent had nog geen werkende API-sleutel. |
| 16 | 10 dec | Onderzoeken waarom het model zo weinig toevoegde | Ik vergeleek productgroepen en producttypes, wijzigde de vraag en trainde voor beide niveaus met vier opeenvolgende validatieweken. |
| 17 | 11 dec | De baseline, modellen en assistent publiceren | Ik uploadde eerst de Gold-export van ongeveer 667 MB. Daarna volgden de baseline, de gepersonaliseerde versie en de oplossing voor de Gemini-fout. Ik controleerde beide modi en stelde de assistent een vraag op de live site. |
| 18 | 13 dec | Documentatie afronden | Ik beschreef de modelkeuze voor de assistent en werkte het logboek bij. PR #23 voegde de documentatie samen. |

### Waarom de onderzoeksvraag veranderde

In de eerste versie wilde ik raden in welke **nieuwe productgroep** een klant binnen 30 dagen zou kopen. Op 46.035 kopende klanten haalde de baseline al een recall@5 van 0,9546. Het model kwam op 0,9557. Dat verschil van 0,11 procentpunt liet weinig ruimte om de waarde van personalisatie te tonen.

Een productgroep zoals schoenen is breed. Bij een fijnere indeling kan het model bijvoorbeeld sneakers en laarzen apart rangschikken. In een tussenproef met producttypes steeg recall@5 van 0,4150 naar 0,4509. De populatie en het doel veranderden tussen de proeven. De cijfers zijn daarom alleen binnen elke proef te vergelijken.

Op 10 december koos ik voor **de volgende aankoop binnen zeven dagen**. Iemand die al een trui kocht, kan opnieuw een trui kopen. Dat gedrag was uitgesloten in de oorspronkelijke vraag. De naam CrossSellIQ bleef behouden.

Bij uitvoering van het [Gold-notebook](../notebooks/03_gold.ipynb) slaagden de 14 controles voor de nieuwe indeling. Ik telde 73 producttypes, 12 voorbeeldklanten en 12 producten voor de algemene populariteitslijst. Van die 12 klanten hebben er 9 voorspellingen op beide niveaus. Alleen die 9 verschijnen in de app. De notebooks bevatten de controlecode en zijn zonder uitvoer opgeslagen.

### Hoe ik de lijsten maak en vergelijk

Voor de API is een product één `product_code`. De kleuren van dezelfde trui tellen dus samen. Een `article_id` verwijst naar één kleurvariant. Daardoor kan ik twaalf verschillende producten tonen zonder dezelfde trui in meerdere kleuren aan te bevelen.

1. **Baseline.** Ik tel het aantal verschillende kopers per type en product in de zeven dagen vóór de voorspelling. Elke klant krijgt dezelfde rangschikking.
2. **Personalisatie.** Het model gebruikt onder meer hoe vaak en hoe recent iemand iets kocht, de populariteit in de leeftijdsgroep en de voorkeur voor bepaalde producttypes. Voor producten maak ik eerst een kandidatenlijst uit recente aankopen en populaire producten in het algemeen, binnen de leeftijdsgroep en binnen favoriete types.
3. **Modelkeuze.** Elke ronde gebruikt acht trainingsweken gevolgd door één validatieweek. De vier validatieweken starten op 19 en 26 augustus en op 2 en 9 september 2020. De hoogste gemiddelde MAP bepaalt per niveau de keuze. Het [modeloverzicht](../README.md#model-status) geeft per model de rol in de app en de experimenten.
4. **Evaluatie.** Ik vergelijk de ranglijsten met de aankopen van 16 tot en met 22 september 2020. Producten buiten de kandidatenlijst blijven meetellen als gemiste aankopen. De test meet welke producttypes en producten kopende klanten kozen. Of een klant überhaupt zou kopen, is een andere vraag.

### Wat ging er mis en hoe loste ik dat op?

- **Geheugen.** Bij een eerste poging gebruikte de pc 10 tot 12 GB en begon hij naar schijf uit te wijken. Ik stelde de geheugenlimiet van DuckDB in op 3 GB en gebruikte voor training en validatie een vaste steekproef van één achtste van de klanten. De selectie op het eerste teken van de klantcode maakt de proef herhaalbaar.
- **Opslag.** Een nieuwe productcategorie paste niet in het `ENUM` dat DuckDB uit de eerste trainingsweek had afgeleid. Ik schreef de categorieën daarna als `VARCHAR` weg en bewaarde het model vóór het schrijven van de tabellen.
- **Uitleg.** Een score van 0,98 bij een producttype betekent dat het hoger scoort dan ongeveer 98% van de referentiekandidaten. Bij producten combineert het model twee percentielscores. De scores geven geen aankoopkans. De toelichting komt uit logistische regressie en benadert de beslissing van de gekozen modellen.
- **Assistent.** De eerste live vraag gaf een `502`. Het ingestelde Gemini-model was voor de gebruikte sleutel niet beschikbaar. Via `Agent__Model` kon ik overschakelen naar `gemini-3.5-flash-lite` en de vraag opnieuw testen. De sleutel staat als geheim in Azure. De assistent kan aanbevelingen ophalen, ze filteren, een item uitleggen of de evaluatiematen opvragen.

**Bewijs**

[Kenmerken voor types](../ml/features.py) · [Kandidaten voor producten](../ml/product_features.py) · [Training](../ml/train.py) · [Evaluatie](../ml/evaluation.py) · [Agentfuncties](../src/CrossSellIQ.Api/Services/AgentTools.cs) · [PR #20](https://github.com/r1057802/crosssell-iq/pull/20) · [PR #21](https://github.com/r1057802/crosssell-iq/pull/21) · [PR #23](https://github.com/r1057802/crosssell-iq/pull/23)

## Controle na de milestones

### Sessie 19 · 21 december 2026 · Lokale verbeteringen

De opdracht voor deze sessie was nagaan of de historische selectie klopte, wat er na een onderbroken modelrun zou gebeuren en of de demo de juiste gegevens toonde.

| Bevinding | Wijziging | Controle |
|---|---|---|
| De grens van 5.000 unieke kopers werd voor alle weken berekend met de volledige dataset. Zo telden latere aankopen mee bij de selectie van types. | Voor elke referentiedatum tellen alleen eerdere kopers mee. Dezelfde selectie geldt voor kenmerken, kandidaten en aankoopdoelen. | Op 24 juni 2020 voldeden 69 types aan de grens. Op de scoredatum van 23 september waren het er 73. |
| Een onderbroken run kon een nieuw model combineren met oude aanbevelingen. | Het modelbestand en de database delen een run-ID. De aanbevelingen krijgen pas na de controles de status voltooid. | Een test simuleerde een fout bij het opslaan. Een tweede test controleerde dat een onvolledige run de vorige export ongemoeid laat. |
| De healthcheck controleerde alleen de populariteitstabel. | De API controleert alle negen tabellen en de geselecteerde testresultaten op beide niveaus. | De tests behandelen ontbrekende en lege tabellen en een onvoltooide run. |
| De assistent kon vrije tekst van Gemini als antwoord doorgeven. | Gemini kiest de functie en de filters. De server gebruikt de geselecteerde klant en stelt het antwoord samen met de resultaten uit de API. | Geautomatiseerde tests met een gesimuleerde Gemini-respons controleerden de klantkeuze, foutafhandeling en ongefundeerde tekst. |
| Drie van de twaalf voorbeeldklanten kregen alleen de populariteitslijst. | De keuzelijst en Shuffle gebruiken uitsluitend klanten met voorspellingen voor beide niveaus. Dezelfde voorwaarde geldt voor handmatig ingevoerde klantcodes. | Voor alle negen geschikte voorbeelden toonde de webpagina vijf producttypes en twaalf producten. De drie overige codes werden in beide standen geweigerd. |
| Een aanvraag van meer dan 16 KiB aan de assistent gaf HTTP 500. | De foutafhandeling behoudt nu de status 413 van de webserver. | Een test met Kestrel en een aparte controle op de draaiende lokale app gaven beide HTTP 413. |

#### Lokale controle

De lokale run startte om 14.59 uur. Het modelbestand werd om 16.19 uur opgeslagen en de database om 17.21 uur bijgewerkt. De run kreeg de status voltooid. Voor 1.360.868 klanten zijn er 6.804.340 aanbevelingen voor producttypes en 16.330.416 voor producten. De aantallen in alle negen tabellen van de Gold-export kwamen overeen met de bron.

Lokaal slaagden 74 .NET-tests en 7 Python-tests. Daarnaast heb ik de assistent via de lokale API met de echte Gemini-dienst gecontroleerd. Voor dezelfde klant bleven bij een minimumscore van 0,8 alle zeventien aanbevelingen over. Bij 0,99 bleef er één over. Gemini koos beide keren de filterfunctie. De namen en scores kwamen overeen met de aanbevelingen uit de API.

Ook na de correctie blijft er een beperking. Het klantenbestand bevat één momentopname. Ik kan aankopen per historische week afbakenen, maar ik kan niet voor elke week reconstrueren welke leeftijd toen in het klantprofiel stond.

Vóór de publicatie gaf de publieke API nog twaalf voorbeeldklanten en een MAP@5 van 0,3362 voor producttypes. Die twee waarden gebruikte ik om na de publicatie te controleren of de wijzigingen ook online zichtbaar waren.

**Bewijs**

[Python-tests](../tests/test_pipeline_ml.py) · [Healthchecks](../tests/CrossSellIQ.Api.Tests/HealthTests.cs) · [Agenttests](../tests/CrossSellIQ.Api.Tests/AgentTests.cs) · [Klantselectie](../tests/CrossSellIQ.Api.Tests/RecommendationsApiTests.cs) · [Webpagina](../src/CrossSellIQ.Api/wwwroot/index.html)

#### Resultaten van de testweek

Gradient boosting won op beide niveaus. Over de vier validatieweken bedroeg de gemiddelde MAP@5 voor producttypes 0,3183 tegenover 0,2840 voor populariteit. Voor producten was de gemiddelde MAP@12 0,0518 tegenover 0,0186.

De tabel toont de aparte testweek van 16 tot en met 22 september 2020 met **31.485 kopende klanten**. Ik berekende de verschillen vóór het afronden. Precision@1 is gelijk aan MAP@1 en heeft hier hetzelfde interval.

| Maatstaf | Populariteit | Gradient boosting | Verschil met 95%-bootstrapinterval |
|---|---:|---:|---:|
| Producttypes · precision@1 | 0,2940 | 0,3343 | +0,0403 (+0,0355 tot +0,0449) |
| Producttypes · recall@5 | 0,4620 | 0,5077 | +0,0458 (+0,0430 tot +0,0487) |
| Producttypes · MAP@5 | 0,3010 | 0,3353 | +0,0343 (+0,0321 tot +0,0364) |
| Producten · recall@12 | 0,0577 | 0,1138 | +0,0560 (+0,0531 tot +0,0589) |
| Producten · MAP@12 | 0,0181 | 0,0550 | +0,0369 (+0,0352 tot +0,0387) |

Bij 33,43% van de kopende klanten stond een gekocht type op de eerste plaats, tegenover 29,40% bij populariteit. De top 12 van het model bevatte per klant gemiddeld 11,38% van de gekochte producten. Bij de baseline was dat 5,77%. De kandidatenlijst beperkt het resultaat. Een product dat daarin ontbreekt, kan de top 12 niet halen.

Precision geeft aan welk deel van de aanbevelingen de klant kocht. Recall geeft aan welk deel van de aankopen in de lijst stond. MAP (Mean Average Precision) beloont treffers bovenaan de lijst. Voor de intervallen trok ik 1.000 keer met teruglegging uit dezelfde testklanten. De spreiding zegt iets over deze groep kopers. Ze geeft geen zekerheid over een ander seizoen of hogere omzet.

Bij 92,5% van de klanten met voorspellingen stond Sweater of Trousers bovenaan. Daarom kijk ik bij het vergelijken van twee klanten ook naar de volgorde van de concrete producten.

De webapp toont de voorspelling voor 23 tot en met 29 september 2020. De aankoopgegevens stoppen op 22 september. Daarom toon ik de kwaliteit op de eerdere testweek en gebruik ik de latere voorspelling om de werking te demonstreren.

### Sessie 20 · 21 december 2026 · Publicatie en controle op Azure

Mijn doel was om de nieuwe webpagina en de gecorrigeerde voorspellingen samen online te krijgen. De Gold-export staat op de private Azure Files-share. De code kwam via [pull request #24](https://github.com/r1057802/crosssell-iq/pull/24) op `main`. In [GitHub Actions](https://github.com/r1057802/crosssell-iq/actions/runs/50854942449) slaagden alle drie de stappen. De workflow bouwde en testte de toepassing, publiceerde het Docker-image en rolde het uit naar Azure Container Apps.

Na de merge leek de website nog de oude versie te tonen. Daarom controleerde ik de actieve revisie, de antwoorden van de API en de bestanden die de browser ophaalde.

| Controle | Resultaat op 21 december |
|---|---|
| Versie op Azure | Revisie `crossselliq--0000015` gebruikte het image van [commit `a8258e9`](https://github.com/r1057802/crosssell-iq/commit/a8258e9a3853373622c59fc8655e61f5e70e4866) en ontving 100% van het verkeer. |
| [Healthcheck](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/health) | De API gaf HTTP 200 en `Healthy`. |
| [Modelresultaten](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/api/model-evaluation) | De MAP@5 voor producttypes was 0,3353, gelijk aan de gecorrigeerde lokale meting. |
| [Webpagina](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/) | Een nieuwe browsersessie toonde *Next purchase forecast*, de knop Shuffle en negen voorbeeldklanten. De geselecteerde klant kreeg vijf producttypes en twaalf producten. |

De HTML, CSS en JavaScript die de browser ophaalde, kwamen overeen met de lokale bestanden. Daarmee was de nieuwe versie bevestigd. Waarom de eerdere browsersessie nog de oude pagina leek te tonen, kon ik niet met zekerheid vaststellen.

### Sessie 21 · 24 december 2026 · LambdaRank voor producten

De run van 21 december vergeleek ook een losse beslisboom en het gemiddelde van drie modellen. Beide zijn inmiddels uit de reguliere training gehaald. In deze proef combineer ik twee modellen. Het [modeloverzicht](../README.md#model-status) laat zien welke aanpak de live app gebruikt.

Voor de top 12 producten is gradient boosting opnieuw getraind op dezelfde kandidaten als LambdaRank. De combinatie van 75% gradient boosting en 25% LambdaRank scoorde in alle vier de validatieweken hoger op MAP@12 dan gradient boosting alleen. Het gemiddelde steeg van 0,051372 naar 0,051598.

Op dezelfde historische testweek steeg MAP@12 binnen deze proef van 0,056031 naar 0,056291. De winst van 0,000259 heeft een 95%-bootstrapinterval van −0,000070 tot +0,000597. Dat interval bevat nul en recall@12 daalde van 11,54% naar 11,51%. Op dat moment bleef LambdaRank een apart experiment. De proef is te herhalen met `ml/compare_rankers.py`.

[Vergelijkingsscript](../ml/compare_rankers.py) · [Volledige resultaten en commando’s](../README.md#optional-local-lambdarank-comparison)

### Sessie 22 · 25 december 2026 · Personalisatie en controle van de publicatie

Ik vergeleek drie manieren om producttypes te rangschikken. Per validatiedatum gebruikte ik de vier voorafgaande trainingsweken. Zo kon ik de acht opgeslagen weken hergebruiken. De toepassing gebruikt acht trainingsweken per ronde. De nieuwe proef liet de testweek van 16 september buiten beschouwing.

| Producttypes | Gemiddelde MAP@5 | Gemiddelde recall@5 | Aandeel van de twee meest voorkomende eerste keuzes |
|---|---:|---:|---:|
| Gradient boosting | 0,31923 | 48,51% | 82,10% |
| LambdaRank | 0,32438 | 48,91% | 80,72% |
| 75% gradient boosting en 25% LambdaRank | 0,32105 | 48,69% | 82,40% |

LambdaRank behaalde in elk van de vier weken de hoogste MAP@5. De laatste kolom meet per week hoe vaak de twee meest gekozen types samen op plaats één staan bij de kopers uit de validatiesteekproef. Het cijfer van 92,5% bij de [testresultaten](#resultaten-van-de-testweek) gaat over alle klanten met voorspellingen op een andere datum. Een volgende vergelijking met acht trainingsweken per ronde moet uitwijzen of LambdaRank zijn voorsprong behoudt.

In de week van 9 september vergeleek ik ook andere aanpassingen bij dezelfde 8.228 kopers.

- **Producttypes.** Het aandeel per type in de volledige aankoopgeschiedenis en in de laatste 28 dagen verhoogde MAP@5 van 0,34123 naar 0,34472. De twee populairste eerste keuzes kwamen wel vaker terug, van 82,12% naar 86,16%.
- **Producten.** Voor elk van de drie favoriete producttypes kwamen maximaal vijf populaire producten uit de leeftijdsgroep in aanmerking. Na het verwijderen van dubbels steeg de gemiddelde lijst van 79,18 naar 79,74 producten. Het aandeel van de gekochte producten dat in de kandidatenlijst zat, steeg van 21,78% naar 21,89%. MAP@12 daalde licht van 0,05446 naar 0,05442.
- **Meer trainingsklanten.** Met dezelfde extra kandidaten en 18,75% in plaats van 12,5% van de trainingsklanten kwam MAP@12 op 0,05508. Het 95%-interval van het verschil met de oorspronkelijke variant liep van −0,00046 tot +0,00165. De proef onderbouwt nog geen definitieve overstap.
- **Belang van kenmerken.** Bij 500 validatieklanten per niveau verwisselde ik telkens één kenmerk willekeurig tussen de kandidaten, drie keer per kenmerk. De gemiddelde MAP daalde het meest bij de populariteit van het producttype in de voorbije week en bij het aantal dagen sinds de laatste aankoop van het concrete product. Dit geeft aan waarop de opnieuw getrainde modellen in deze proef steunen.

#### Wat er op 25 december online stond

De drie notebooks draaiden op een afzonderlijke databasekopie. Alle 47 datacontroles, 13 Python-tests en 74 .NET-tests slaagden. GitHub en de actieve Azure-revisie verwezen nog naar de versie van 21 december. De publieke API gaf negen voorbeeldklanten en dezelfde gekozen testscores als de lokale export. De experimenten hebben de gepubliceerde voorspellingen dus niet gewijzigd.

Zonder `-Publish` controleert het nieuwe script de actieve versie, de beschikbare ruimte, de gezondheid van de API, de voorbeeldklanten en de gekozen testscores. Met `-Publish` krijgt de export een eigen bestandsnaam. Het script controleert de teruggedownloade kopie vóór het databasepad verandert. Bij een simulatie met een beschadigde kopie bleef het oorspronkelijke pad actief. Op 25 december was de publicatiestap nog niet op Azure uitgevoerd.

[Validatiecode](../ml/validate_changes.py) · [Controle en publicatie van Gold](deployment.md#updating-the-database-in-the-cloud)

### Sessie 23 · 25 en 26 december 2026 · Volledige training en publicatie

De volledige vergelijking draaide met `python ml/run_ml.py --isolated` op een kopie van de database. Zo bleef de vorige versie beschikbaar tijdens de training. Elke ronde gebruikte acht trainingsweken. Per niveau bepaalde de gemiddelde MAP op vier validatieweken welk model de voorspellingen zou maken.

- **Producttypes.** LambdaRank leerde per klant en week welke types bovenaan moesten komen. Het behaalde gemiddeld 0,323600 MAP@5 tegenover 0,314044 voor gradient boosting.
- **Producten.** De combinatie van 75% gradient boosting en 25% LambdaRank behaalde 0,051666 MAP@12 tegenover 0,051372 voor gradient boosting. De combinatie gebruikt voor beide percentielscores de laatste trainingsweek van elke ronde als vaste referentie. Dat verklaart het verschil met de losse proef van 24 december.

#### Laatste modelresultaten

De testweek liep van 16 tot en met 22 september 2020. De tabel vergelijkt de metingen voor dezelfde 31.485 kopers. De eerdere proeven gebruikten deze testweek ook. Een nieuwe periode zou meer zekerheid geven over de kleine winst tegenover het vorige model.

| Maatstaf | Populariteit | Versie van 21 december | Versie van 26 december |
|---|---:|---:|---:|
| Producttypes · precision@1 | 0,2940 | 0,3343 | 0,3404 |
| Producttypes · recall@5 | 0,4620 | 0,5077 | 0,5125 |
| Producttypes · MAP@5 | 0,3010 | 0,3353 | 0,3402 |
| Producten · recall@12 | 0,0577 | 0,1138 | 0,1151 |
| Producten · MAP@12 | 0,0181 | 0,0550 | 0,0563 |

De [bootstrapintervallen](../README.md#test-results) meten het verschil met populariteit. De proef van 24 december vergeleek de combinatie rechtstreeks met opnieuw getrainde gradient boosting. Daar bevatte het interval nul. De cijfers onderbouwen dus vooral de winst tegenover populariteit.

Voor 23 tot en met 29 september 2020 staan voorspellingen klaar voor 1.360.868 klanten. Bij 87,5% staat Sweater of Trousers bovenaan. De bron stopt op 22 september, dus de werkelijke aankopen voor die nieuwe week ontbreken.

#### Van training naar de live demo

1. De Python-tests slaagden, maar de pakketcontrole meldde `CVE-2026-92786`. De workflow maakt alleen voor LightGBM 4.7.0 een tijdelijke uitzondering tot 26 januari 2027 om 00.00 UTC. De waarschuwing blijft zichtbaar. Het project gebruikt lokaal getrainde modellen en geen SHAP-voorspellingen. De uitzondering verhelpt de kwetsbaarheid niet.
2. Na de [geslaagde branchcontrole](https://github.com/r1057802/crosssell-iq/actions/runs/51867297141) en [merge van pull request 26](https://github.com/r1057802/crosssell-iq/pull/26) draaide de nieuwe applicatie met de oude voorspellingen. GitHub Actions publiceert de applicatie. De voorspellingen staan apart op Azure Files.
3. De nieuwe export bevatte alleen de negen API-tabellen. Voor de overdracht ging het opslagquotum tijdelijk van 1 naar 2 GiB. Na het terugdownloaden kwam de SHA-256 overeen. Daarna kreeg de app het nieuwe databasepad. Revisie `crossselliq--0000018` ontving al het verkeer en gaf dezelfde modelscores terug als de lokale export.
4. De vorige export kwam overeen met de lokale herstelkopie. Alleen de nieuwste export bleef op de share en het quotum ging terug naar 1 GiB. De [publicatieprocedure](deployment.md#updating-the-database-in-the-cloud) beschrijft de controles en het herstel.
5. Alle drie de notebooks draaiden op een afzonderlijke databasekopie. De 16 Python-tests en 74 .NET-tests slaagden. Alle negen demoklanten kregen vijf types en twaalf producten. De live assistent hield voor Customer 06 bij de grens van 0,98 één type over.

## Persoonlijke eindreflectie

### Waarom ik mijn onderzoeksvraag heb aangepast

Een van de belangrijkste momenten in dit project was toen ik mijn eerste model vergeleek met een simpele lijst van populaire productgroepen. Mijn model haalde een recall@5 van 95,57%. Op het eerste gezicht leek dat een heel goed resultaat. Maar met de populariteitslijst kwam ik al aan 95,46%. Wat had ik dan eigenlijk gewonnen door een persoonlijk model te trainen?

Dat verschil van 0,11 procentpunt deed me opnieuw naar de vraag kijken. Met een brede groep zoals schoenen kon ik al snel juist zitten. Voor een klant maakt het wel degelijk uit of ik sneakers of laarzen voorstel. Bovendien sloot ik een nieuwe aankoop uit zodra iemand al iets uit die groep had gekocht. Daarom ben ik overgestapt naar *Next Purchase Prediction*. Ik voorspel welke producttypes en concrete producten een klant de komende zeven dagen waarschijnlijk koopt. Ook een herhaalaankoop telt mee.

### Wat ik leerde door fouten uit te zoeken

Bij 506 klanten was de lijst met eerder gekochte productgroepen leeg. Toch hadden ze allemaal iets gekocht. Hun artikelen vielen onder `Unknown`. Als ik alleen naar de lege lijst had gekeken, had ik op de website ten onrechte gezegd dat deze klanten nog nooit iets hadden gekocht. Sindsdien kijk ik bij een leeg resultaat eerst welke gegevens er onderweg zijn weggevallen.

Op Azure moest ik op een gelijkaardige manier zoeken. Een upload van de database stopte bij 9,9% en de app las een onvolledig bestand. Bij de laatste publicatie leek de website nog de oude versie te tonen. Toen kon ik gerichter controleren wat er online stond. Ik vergeleek de GitHub-commit met de actieve Azure-versie en controleerde daarna het aantal voorbeeldklanten en de modelscore. Zo kon ik aantonen dat zowel de nieuwe code als de nieuwe gegevens online stonden.

### Wat ik nu anders zou aanpakken

Ik zou vroeger testen of elke voorspelling alleen informatie uit het verleden gebruikt. De aankoopdatums waren chronologisch opgesplitst, maar bij de selectie van producttypes telden aanvankelijk ook latere kopers mee. Die fout zat al in de voorbereiding van de data. Bij een volgend project zou ik meteen testen wat er gebeurt als een producttype pas een week later de grens van 5.000 kopers bereikt.

Ook mijn planning kan beter. Ik kan uit mijn commits nog afleiden wanneer ik aan bepaalde onderdelen werkte, maar ze vertellen me niet hoeveel tijd ik aan één fout besteedde. Ik zou per sessie vooraf mijn taak en tijdsinschatting opschrijven en achteraf kort noteren wat lukte, waar ik vastliep en hoeveel tijd ik zelf werkte. Een model dat twee uur draait, vraagt geen twee uur van mijn aandacht.

### Wat ik uit het eindresultaat meeneem

Voor concrete producten steeg de gemiddelde recall@12 van 5,77% naar 11,51%. Dat is bijna een verdubbeling, maar de meeste gekochte producten ontbraken nog steeds in de top twaalf. Een model kan een product pas bovenaan zetten als het dat product ook te zien krijgt.

Op 25 december heb ik daarom extra kandidaten uit de leeftijdsgroep en de favoriete producttypes getest. In die validatieweek steeg het aandeel aankopen in de kandidatenlijst van 21,78% naar 21,89%, terwijl MAP@12 licht daalde. De open vraag is nu welke aankopen nog ontbreken en hoe die producten ook hoog genoeg in de top twaalf kunnen komen.

## Leerpaden en bewijs

Op 15 november 2026 rondde ik op Microsoft Learn modules uit het leertraject voor Azure Fundamentals en begeleide projecten af. De badges tonen de gevolgde modules. Ik heb het AZ-900-examen niet afgelegd.

| Onderwerp op Microsoft Learn | Toepassing in CrossSellIQ |
|---|---|
| Cloudconcepten en servicetypen | Ik kon afwegen welke verwerking op mijn laptop kon blijven en welk deel via één URL beschikbaar moest zijn. |
| Azure Compute, netwerken en opslag | Ik gebruikte Container Apps voor de webtoepassing en Azure Files voor de Gold-export. |
| Identiteit en toegangsbeheer | GitHub Actions meldt zich via OIDC aan met een beheerde identiteit. De vertrouwensregel beperkt de toegang tot de juiste repository en branch. |
| Kostenbeheer, governance en bewaking | Ik stelde een budget en waarschuwingen in en beperkte het aantal replica’s. |

<details>
<summary>Microsoft Learn-badges bekijken</summary>

**Begeleide Azure-projecten**

Ik oefende onder andere met Cloud Shell, opslag, toegangsbeheer en kostenbewaking.

![Microsoft Learn-badges voor begeleide Azure-projecten](images/ms-learn-badges-1.png)

**Architectuur, beheer en bewaking**

De tweede reeks bevat ook het onderdeel over Microsoft Copilot.

![Microsoft Learn-badges voor Azure-architectuur, bewaking en Copilot](images/ms-learn-badges-2.png)

**Cloudconcepten en beheer**

![Microsoft Learn-badges voor cloudconcepten en beheer](images/ms-learn-badges-3.png)

</details>

### Technisch bewijs

Het budgetbewijs dateert van 25 december. De workflow en de beelden bij de [demo](#voorbereiding-op-de-demo) zijn op 26 december 2026 gecontroleerd.

<details>
<summary>GitHub Actions en Azure-budget bekijken</summary>

De [workflow op main](https://github.com/r1057802/crosssell-iq/actions/runs/51867568657) voltooide de build en tests, de publicatie van het image en de deployment voor commit `0996520`. De waarschuwingen staan bij de run.

![Geslaagde build, publicatie en deployment op main](images/workflow-azure.png)

De volgende afbeelding toont de gefilterde JSON-uitvoer van Azure CLI. Het maandbudget bedraagt 10 in de facturatievaluta van het abonnement. Alle drie de waarschuwingen staan aan. De opdracht laat abonnementsgegevens en e-mailadressen weg.

```powershell
az consumption budget show --budget-name budget-crossselliq --query "{amount:amount,period:timeGrain,thresholds:notifications.*.threshold,enabled:notifications.*.enabled}" --only-show-errors --output json
```

![Azure CLI toont een maandbudget van 10 met actieve drempels op 50%, 80% en 100%](images/azure-budget-cli.png)

</details>

## Voorbereiding op de demo

Ik open de [webapp](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/) vooraf zodat de container tijd heeft om op te starten. Deze stappen horen bij de versie die ik op 26 december heb gecontroleerd.

| Stap | Wat ik laat zien | Wat ik erbij vertel |
|---|---|---|
| 1. Eén klant, twee methodes | Ik kies **Customer 08** en wissel bij *Product types* van **Baseline** naar **Personalized**. | Trousers staat bovenaan bij populariteit. Voor deze klant komt Sweater op één en verschijnt Blazer op twee. |
| 2. Twee klanten, dezelfde methode | Ik open *Products* en wissel van **Customer 08** naar **Customer 06**. | Het eerste product verandert van een blazer in een hoodie. Zes van de twaalf producten komen in beide lijsten voor. |
| 3. Filteren met de assistent | Bij **Customer 06** kies ik *Ask assistant* en vraag ik “Toon alleen mijn persoonlijke aanbevelingen met een score van minstens 0,98.” | Alleen Sweater met score 0,9859 blijft over. De assistent filtert bestaande resultaten. De score geeft de relatieve rang aan en zegt niets over de kans dat de klant iets koopt. |
| 4. De kwaliteit beoordelen | Ik open *Model performance* en toon de [testweek](#laatste-modelresultaten). | MAP@12 stijgt van 0,0181 naar 0,0563. De top twaalf bevat gemiddeld 11,51% van de gekochte producten. Een aankoop buiten de kandidatenlijst telt als gemist. |
| 5. Van code naar cloud | Ik toon de [workflow en het budget](#technisch-bewijs) en open de [healthcheck](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/health). | GitHub Actions publiceert de applicatie na een merge naar `main`. De voorspellingen komen uit een afzonderlijke, private Gold-export. |

<details>
<summary>De twee ranglijsten en het antwoord van de assistent bekijken</summary>

**Customer 08 · Baseline**

![Trousers en Sweater bovenaan de algemene populariteitslijst](images/forecast-baseline.png)

**Customer 08 · Personalized**

![Sweater, Blazer en Trousers bovenaan de persoonlijke rangschikking](images/forecast-personalized.png)

**Customer 06 · Ask assistant**

![De assistent gebruikt filter_recommendations en toont alleen Sweater met 0,9859](images/assistant-filter.png)

**Model performance · Testweek**

![LambdaRank haalt 0,3402 MAP@5 en de combinatie haalt 0,0563 MAP@12](images/model-performance.png)

</details>
