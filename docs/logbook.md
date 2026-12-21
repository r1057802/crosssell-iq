# CrossSellIQ | Logboek en portfolio

**Nicolas Diaz Valencia** · Applied Data Intelligence · Thomas More

**Cloud & Ops en Artificial Intelligence** · Academiejaar 2026–2027 · Stand op 21 december 2026

[Live demo](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/) · [Opdracht](Cloud%26Ops_INTRO.pdf) · [Handleiding](../README.md) · [Cloudarchitectuur](deployment.md)

## Mijn project in het kort

**Welke vijf producttypes en welke twaalf producten zal een bestaande H&M-klant de komende zeven dagen waarschijnlijk kopen?** Met CrossSellIQ vergelijk ik een persoonlijke rangschikking met de populairste aankopen van de voorbije week. In de webapp kan ik voor dezelfde klant tussen beide methodes wisselen en de assistent vragen om bijvoorbeeld alleen sneakers te tonen.

Mijn eerste model voorspelde de aankoop van een nieuwe productgroep. Het vond in de top vijf nauwelijks meer aankopen dan een simpele populariteitslijst. Die uitkomst veranderde de richting van het project. [Bij milestone 4](#4-personalisatie-en-ai-assistent) staan de cijfers achter die beslissing.

## Planning en uitvoering

Mijn projectvoorstel werd goedgekeurd. De deadline voor het voorstel was 30 september. De sessies hieronder vonden plaats in 2026. De aankoopgegevens komen uit de periode 2018 tot 2020.

| Milestone | Deadline | Bereikt op | Wat toen werkte | Bewijs |
|---|---|---|---|---|
| [1. Lokale aanbevelingen](#1-lokale-aanbevelingen) | 16 okt | 10 okt | Pipeline, API en webpagina | [PR #3](https://github.com/r1057802/crosssell-iq/pull/3) |
| [2. Docker en automatische builds](#2-docker-en-automatische-builds) | 13 nov | 12 nov | Twee containers en CI, met de CSV-bestanden vooraf lokaal | [PR #7](https://github.com/r1057802/crosssell-iq/pull/7) |
| [3. Azure en automatische deployment](#3-azure-en-automatische-deployment) | 4 dec | 20 nov | Publieke site, automatische deployment en kostenbewaking | [PR #16](https://github.com/r1057802/crosssell-iq/pull/16) |
| [4. Personalisatie en AI-assistent](#4-personalisatie-en-ai-assistent) | 18 dec | 11 dec | Aanbevelingen op twee niveaus, vergelijking en assistent | [PR #22](https://github.com/r1057802/crosssell-iq/pull/22) |

De documentatie van milestone 4 volgde op 13 december. De [controle van 21 december](#controle-na-de-milestones) staat apart omdat die na de deadline viel. Verderop staan de [leerbewijzen](#leerpaden-en-bewijs) en de [voorbereiding op de demo](#voorbereiding-op-de-demo).

### Planning en geschatte werktijd

Voor de vier milestones samen schat ik **34 tot 43 uur** werk. Mijn oorspronkelijke planning vermeldt taken en deadlines. De geplande en bestede uren staan nergens volledig genoteerd. De Microsoft Learn-modules en de controle van 21 december vallen buiten deze schatting.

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

| Onderdeel | Wat gebeurt er bij een wijziging? |
|---|---|
| Applicatie | GitHub Actions bouwt en test de code. Na een merge naar `main` publiceert de workflow het image in GitHub Container Registry. Azure Container Apps start de versie met de bijbehorende commitcode. De workflow controleert daarna `/health`. |
| Data | De pipeline draait lokaal. Het exportscript vergelijkt de aantallen per Gold-tabel met de bron. Ik upload de export naar een private Azure Files-share en herstart de revisie. De API heeft alleen leestoegang. |

Dat onderscheid werd belangrijk toen ik nieuwe tabellen toevoegde. De oude applicatie kon de extra tabellen negeren. De nieuwe versie had ze nodig. Daarom zette ik eerst de bijgewerkte database klaar en publiceerde ik daarna de code.

### Drie problemen bij de eerste deployment

| Wat ging mis? | Wat heb ik gedaan? | Hoe heb ik het gecontroleerd? |
|---|---|---|
| Mijn studentenabonnement liet de gekozen regio niet toe. De eerste containeromgeving ondersteunde ook geen gekoppelde opslag. | Ik controleerde het Azure-beleid, koos Germany West Central en maakte de omgeving opnieuw aan met `WorkloadProfiles`. | De container kon de database op de share lezen. |
| Azure weigerde de aanmelding van GitHub Actions met `AADSTS700213`. | Ik vergeleek het OIDC-subject uit het foutbericht met de ingestelde vertrouwensregel en corrigeerde die voor de repository en `main`. | Na het herstarten van de mislukte job draaide Azure het image van de juiste commit. |
| De upload stopte bij 9,9%. De live app las een onvolledig bestand. | Ik herhaalde de upload tot 100% en herstartte de revisie. | Ik controleerde de healthcheck én een echte aanbeveling en documenteerde het herstel. |

### Kosten en beschikbaarheid

De app kan terugschalen naar nul actieve containers. Bij verkeer draait maximaal één container met 0,5 vCPU en 1 GiB geheugen. Bij weinig verkeer bespaart dit rekentijd. Het eerste bezoek kan daardoor langer duren. Ik stelde een maandelijks budget van 10 in de facturatievaluta van het abonnement in. Bij 50%, 80% en 100% volgt een e-mail. Het budget stopt de resources niet. De opslagshare heeft een quotum van 1 GB.

**Bewijs**

[Architectuur, kosten en herstel](deployment.md) · [Containerconfiguratie](../deploy/containerapp.template.yaml) · [Gold-export](../pipeline/export_gold.py) · [PR #12](https://github.com/r1057802/crosssell-iq/pull/12) · [PR #16](https://github.com/r1057802/crosssell-iq/pull/16)

## 4. Personalisatie en AI-assistent

Ik wilde voor twee klanten verschillende aanbevelingen kunnen tonen, het model vergelijken met een eenvoudige populariteitslijst en de lijst via een vraag kunnen verfijnen.

| Sessie | Datum | Gepland | Uitgevoerd en gecontroleerd |
|---|---|---|---|
| 12 | 20 nov, avond | Categorieën concreter maken | Ik voegde de vijf populairste producten per categorie toe. Met `product_code` telde ik de kleuren van hetzelfde artikel samen. |
| 13 | 21 nov | De modelaanpak plannen | Ik controleerde de productlijsten op de website en werkte de eerste opzet uit voor een chronologische evaluatie en de assistent. |
| 14 | 29 nov | Controleren wat al op GitHub stond | Ik vergeleek de export met de tabellen die de API gebruikt, bewaarde de Gold-notebookuitvoer en vulde het logboek aan met de leerbewijzen. |
| 15 | 4 en 5 dec | De eerste persoonlijke aanbevelingen bouwen | Ik trainde een eerste model voor nieuwe productgroepen binnen 30 dagen. De winst tegenover populariteit was klein. De assistent had nog geen werkende API-sleutel. |
| 16 | 10 dec | Onderzoeken waarom het model zo weinig toevoegde | Ik vergeleek productgroepen en producttypes, wijzigde de vraag en trainde voor beide niveaus met vier opeenvolgende validatieweken. |
| 17 | 11 dec | De baseline, modellen en assistent publiceren | Ik uploadde eerst de Gold-export van ongeveer 667 MB. Daarna volgden de baseline, de gepersonaliseerde versie en de oplossing voor de Gemini-fout. Ik controleerde beide modi en stelde de assistent een vraag op de live site. |
| 18 | 13 dec | Documentatie afronden | Ik beschreef de modelkeuze voor de assistent en werkte het logboek bij. PR #23 voegde de documentatie samen. |

### Waarom de onderzoeksvraag veranderde

In de eerste versie wilde ik raden in welke **nieuwe productgroep** een klant binnen 30 dagen zou kopen. Op 46.035 kopende klanten haalde de baseline al een recall@5 van 0,9546. Het model kwam op 0,9557. Dat verschil van 0,11 procentpunt liet weinig ruimte om de waarde van personalisatie te tonen.

Een productgroep zoals schoenen is breed. Bij een fijnere indeling kan het model bijvoorbeeld sneakers en laarzen apart rangschikken. In een tussenproef met producttypes steeg recall@5 van 0,4150 naar 0,4509. De populatie en het doel veranderden tussen de proeven. De cijfers zijn daarom alleen binnen elke proef te vergelijken.

Op 10 december koos ik voor **de volgende aankoop binnen zeven dagen**. Iemand die al een trui kocht, kan opnieuw een trui kopen. Dat gedrag was uitgesloten in de oorspronkelijke vraag. De naam CrossSellIQ bleef behouden.

In het bijgewerkte [Gold-notebook](../notebooks/03_gold.ipynb) slaagden alle 14 controles voor de nieuwe indeling. De uitvoer toont 73 producttypes, 12 voorbeeldklanten en 12 producten voor de algemene populariteitslijst. De 43 controles uit oktober hadden nog betrekking op de drie lagen van de eerste versie.

### Hoe ik de lijsten maak en vergelijk

Voor de API is een product één `product_code`. De kleuren van dezelfde trui tellen dus samen. Een `article_id` verwijst naar één kleurvariant. Daardoor kan ik twaalf verschillende producten tonen zonder dezelfde trui in meerdere kleuren aan te bevelen.

1. **Baseline.** Ik tel het aantal verschillende kopers per type en product in de zeven dagen vóór de voorspelling. Elke klant krijgt dezelfde rangschikking.
2. **Personalisatie.** Het model gebruikt onder meer hoe vaak en hoe recent iemand iets kocht, de populariteit in de leeftijdsgroep en de voorkeur voor bepaalde producttypes. Voor producten maak ik eerst een kandidatenlijst uit recente aankopen en populaire producten in het algemeen, binnen de leeftijdsgroep en binnen favoriete types.
3. **Modelkeuze.** Ik vergelijk logistische regressie, een beslisboom, gradient boosting en een combinatie van de drie. Elke ronde gebruikt acht trainingsweken gevolgd door één validatieweek. De vier validatieweken starten op 19 en 26 augustus en op 2 en 9 september 2020. De hoogste gemiddelde MAP bepaalt per niveau de keuze.
4. **Evaluatie.** Ik vergelijk de ranglijsten met de aankopen van 16 tot en met 22 september 2020. Producten buiten de kandidatenlijst blijven meetellen als gemiste aankopen. De test meet welke producttypes en producten kopende klanten kozen. Of een klant überhaupt zou kopen, is een andere vraag.

### Resultaten na de correctie van 21 december

Voor deze lokale run telde ik per week alleen kopers mee die vóór de referentiedatum bekend waren bij de selectie van producttypes. Over de vier validatieweken haalde gradient boosting de hoogste gemiddelde MAP op beide niveaus. Bij producttypes was dat 0,3183 tegenover 0,2840 voor populariteit. Bij producten was dat 0,0518 tegenover 0,0186.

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

### Wat ging er mis en hoe loste ik dat op?

- **Geheugen.** Bij een eerste poging gebruikte de pc 10 tot 12 GB en begon hij naar schijf uit te wijken. Ik stelde de geheugenlimiet van DuckDB in op 3 GB en gebruikte voor training en validatie een vaste steekproef van één achtste van de klanten. De selectie op het eerste teken van de klantcode maakt de proef herhaalbaar.
- **Opslag.** Een nieuwe productcategorie paste niet in het `ENUM` dat DuckDB uit de eerste trainingsweek had afgeleid. Ik schreef de categorieën daarna als `VARCHAR` weg en bewaarde het model vóór het schrijven van de tabellen.
- **Uitleg.** Een score van 0,98 betekent dat het item hoger scoort dan ongeveer 98% van de referentiekandidaten. Dat is geen aankoopkans. De reden bij een aanbeveling komt uit logistische regressie en is een benadering van de rangschikking van gradient boosting.
- **Assistent.** De eerste live vraag gaf een `502`. Het ingestelde Gemini-model was voor de gebruikte sleutel niet beschikbaar. Via `Agent__Model` kon ik overschakelen naar `gemini-3.5-flash-lite` en de vraag opnieuw testen. De sleutel staat als geheim in Azure. De assistent kan aanbevelingen ophalen, ze filteren, een item uitleggen of de evaluatiematen opvragen.

**Bewijs**

[Kenmerken voor types](../ml/features.py) · [Kandidaten voor producten](../ml/product_features.py) · [Training](../ml/train.py) · [Evaluatie](../ml/evaluation.py) · [Agentfuncties](../src/CrossSellIQ.Api/Services/AgentTools.cs) · [PR #20](https://github.com/r1057802/crosssell-iq/pull/20) · [PR #21](https://github.com/r1057802/crosssell-iq/pull/21) · [PR #23](https://github.com/r1057802/crosssell-iq/pull/23)

## Controle na de milestones

**Sessie 19 · 21 december 2026 · Lokale verbeteringen**

De opdracht voor deze sessie was nagaan of de historische selectie klopte, wat er na een onderbroken modelrun zou gebeuren en of de demo de juiste gegevens toonde.

| Bevinding | Wijziging | Controle |
|---|---|---|
| De grens van 5.000 unieke kopers werd voor alle weken berekend met de volledige dataset. Zo telden latere aankopen mee bij de selectie van types. | Voor elke referentiedatum tellen alleen eerdere kopers mee. Dezelfde selectie geldt voor kenmerken, kandidaten en aankoopdoelen. | Op 24 juni 2020 voldeden 69 types aan de grens. Op de scoredatum van 23 september waren het er 73. |
| Een onderbroken run kon een nieuw model combineren met oude aanbevelingen. | Het modelbestand en de database delen een run-ID. De aanbevelingen krijgen pas na de controles de status voltooid. | Een test simuleerde een fout bij het opslaan. Een tweede test controleerde dat een onvolledige run de vorige export ongemoeid laat. |
| De healthcheck controleerde alleen de populariteitstabel. | De API controleert alle negen tabellen en de geselecteerde testresultaten op beide niveaus. | De tests behandelen ontbrekende en lege tabellen en een onvoltooide run. |
| De assistent kon vrije tekst van Gemini als antwoord doorgeven. | Gemini kiest de functie en de filters. De server gebruikt de geselecteerde klant en stelt het antwoord samen met de resultaten uit de API. | Geautomatiseerde tests met een gesimuleerde Gemini-respons controleerden de klantkeuze, foutafhandeling en ongefundeerde tekst. |
| Drie van de twaalf voorbeeldklanten kregen alleen de populariteitslijst. | De keuzelijst en Shuffle gebruiken uitsluitend klanten met voorspellingen voor beide niveaus. Dezelfde voorwaarde geldt voor handmatig ingevoerde klantcodes. | Voor alle negen geschikte voorbeelden toonde de webpagina vijf producttypes en twaalf producten. De drie overige codes werden in beide standen geweigerd. |
| Een aanvraag van meer dan 16 KiB aan de assistent gaf HTTP 500. | De foutafhandeling behoudt nu de status 413 van de webserver. | Een test met Kestrel en een aparte controle op de draaiende lokale app gaven beide HTTP 413. |

**Stand van de controle**

De lokale run startte om 14.59 uur. Het modelbestand werd om 16.19 uur opgeslagen en de database om 17.21 uur bijgewerkt. De run kreeg de status voltooid. Voor 1.360.868 klanten zijn er 6.804.340 aanbevelingen voor producttypes en 16.330.416 voor producten. De aantallen in alle negen tabellen van de Gold-export kwamen overeen met de bron.

Lokaal slaagden 74 .NET-tests en 7 Python-tests. Daarnaast heb ik de assistent via de lokale API met de echte Gemini-dienst gecontroleerd. Voor dezelfde klant bleven bij een minimumscore van 0,8 alle zeventien aanbevelingen over. Bij 0,99 bleef er één over. Gemini koos beide keren de filterfunctie. De namen en scores kwamen overeen met de aanbevelingen uit de API.

Ook na de correctie blijft er een beperking. Het klantenbestand bevat één momentopname. Ik kan aankopen per historische week afbakenen, maar ik kan niet voor elke week reconstrueren welke leeftijd toen in het klantprofiel stond.

Op de publieke site waren de eerdere resultaten nog zichtbaar. Bij een eerste aanvraag voor `/health` verliep de wachttijd van 30 seconden. De volgende aanvraag gaf HTTP-status `200` met als antwoord `Healthy`. Dat maakt het nuttig om voor de demo zowel de healthcheck als een aanbeveling te openen.

**Bewijs**

[Python-tests](../tests/test_pipeline_ml.py) · [Healthchecks](../tests/CrossSellIQ.Api.Tests/HealthTests.cs) · [Agenttests](../tests/CrossSellIQ.Api.Tests/AgentTests.cs) · [Klantselectie](../tests/CrossSellIQ.Api.Tests/RecommendationsApiTests.cs) · [Webpagina](../src/CrossSellIQ.Api/wwwroot/index.html)

## Leerpunten uit de sessies

Deze voorbeelden komen uit de oorspronkelijke notities over het testen van de API, de eerste deployment en de modelkeuze.

**Hetzelfde resultaat kan twee oorzaken hebben.** De 506 klanten met alleen `Unknown` maakten duidelijk waarom ik de eerste melding op de webpagina moest aanpassen. Sindsdien maak ik bij de aanbevelingen onderscheid tussen een onbekende klant en een bestaande klant zonder bruikbare aankoopgeschiedenis.

**Een nieuwe werkbranch bespaart extra merges.** Op 12 november gebruikte ik meerdere pull requests om dezelfde wijzigingen op twee branches te krijgen. Voor de volgende milestone werkte ik eerst `main` bij en maakte ik van daaruit een nieuwe branch.

**Ook de data kan een deployment doen mislukken.** Bij de onderbroken upload werkte de code nog, maar de database op de share was onvolledig. Na het herstel controleerde ik zowel de status van de app als de aanbevelingen. Die twee controles heb ik ook in de voorbereiding van mijn demo opgenomen.

**De baseline hielp me de vraag te verbeteren.** Bij productgroepen haalde populariteit al bijna 96% recall in de top vijf. Daarom onderzocht ik eerst wat er gebeurde als ik de groepen verfijnde. De stap naar concrete producten maakte ook zichtbaar hoeveel aankopen al buiten de kandidatenlijst vielen, nog vóór het model ze kon rangschikken.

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

## Voorbereiding op de demo

De nieuwe Gold-export is lokaal getest. Voor de volgende publicatie upload ik die naar de private share en herstart ik de revisie. Na de deployment controleer ik de publieke versie opnieuw, inclusief de klantselectie en een echte vraag aan Gemini.

| Tijdens de demo | Wat ik laat zien |
|---|---|
| 1. Eén klant, twee methodes | Ik open de [webapp](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/), kies een voorbeeldklant en vergelijk de persoonlijke lijst met de baseline. |
| 2. Twee klanten, dezelfde methode | Ik wissel van klant en kijk welke producten en posities veranderen. De populariteitslijst blijft gelijk. |
| 3. Een gerichte vraag | Ik vraag de assistent om alleen aanbevelingen met een score boven 0,8 te tonen. Ik vergelijk de scores in het antwoord met de oorspronkelijke lijst. |
| 4. De kwaliteit van de voorspellingen | Ik leg met één treffer uit wat de positie in de top 12 betekent en waarom een aankoop buiten de kandidatenlijst meetelt als gemist. |
| 5. Van code naar cloud | Ik volg een commit door [GitHub Actions](https://github.com/r1057802/crosssell-iq/actions), toon de [healthcheck](https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/health) en licht het verschil tussen een deployment en een data-update toe. |

Bij de definitieve publicatie verzamel ik nog screenshots van de geslaagde workflow, het Azure-budget, de twee aanbevelingsmodi en het antwoord van de assistent. Bij schermafbeeldingen scherm ik klantcodes en accountgegevens af.
