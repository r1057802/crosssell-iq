# Logboek CrossSellIQ

Logboek en portfolio voor Cloud & Ops (2026-2027). Per milestone en per werksessie noteer ik wat gepland was, wat er echt gebeurd is, waar ik vastliep, welke technische keuzes ik maakte en wanneer ik wat gecommit, gepusht en gemerged heb. De tijdstippen komen uit mijn Git-geschiedenis.

Velden met *Zelf in te vullen* zijn nog open: de bestede uren en de reflectie schrijf ik zelf.

## Planning

| Deadline | Onderdeel | Status |
|---|---|---|
| 30/09/2026 | Projectvoorstel indienen (cloudplatform en onderwerp AI-agent) | Goedgekeurd |
| 02/10/2026 | Feedback op voorstel | |
| 16/10/2026 | Milestone 1: lokale baseline | Af op 10/10/2026 (PR #3) |
| 13/11/2026 | Milestone 2: containerisatie en CI | Af op 12/11/2026 (PR #4 tot #10) |
| 04/12/2026 | Milestone 3: cloud deployment en CI/CD | Af op 20/11/2026 (PR #11 tot #16) |
| 18/12/2026 | Milestone 4: personalisatie en AI-agent | Af op 11/12/2026 (PR #17 en #19 tot #22) |
| Examenperiode | Eindpresentatie met live demo | |

### Overzicht: gepland tegenover werkelijk

| Milestone | Deadline | Werkdagen (volgens commits) | Klaar | Uren gepland | Uren werkelijk |
|---|---|---|---|---|---|
| 1. Lokale baseline | 16/10 | 1, 2, 4 tot 8 en 10 oktober | 10/10, 6 dagen voor de deadline | *Zelf in te vullen* | *Zelf in te vullen* |
| 2. Containerisatie en CI | 13/11 | 4, 7, 8 en 12 november | 12/11, 1 dag voor de deadline | *Zelf in te vullen* | *Zelf in te vullen* |
| 3. Cloud en CI/CD | 04/12 | 19 en 20 november | 20/11, 14 dagen voor de deadline | *Zelf in te vullen* | *Zelf in te vullen* |
| 4. Personalisatie en agent | 18/12 | commits op 20 en 29 november en 11 december; ook gewerkt op 21 november en 4, 5 en 10 december | 11/12, 7 dagen voor de deadline | *Zelf in te vullen* | *Zelf in te vullen* |

## Milestone 1: lokale baseline

**Criteria uit de opdracht:** de app draait lokaal met een baseline-aanbeveler, een duidelijk endpoint geeft aanbevelingen terug, de codestructuur is net. Personalisatie is nog niet nodig.

### Werkplanning Milestone 1

| Periode | Wat |
|---|---|
| 1 tot 5 oktober | Pipeline: raw naar bronze, bronze naar silver, baseline-tabellen in gold, `run_pipeline.py` |
| 6 tot 12 oktober | C#-API: project, endpoint, foutafhandeling, tests |
| 13 tot 14 oktober | Webpagina en README |
| 15 oktober | Alles vanaf nul testen, buffer voor problemen |

Is de pipeline op 6 oktober niet af, dan ga ik verder met de API met wat werkt.

### Sessie 1: 1 oktober 2026

**Gepland**
Projectstructuur opzetten, de H&M-data downloaden en de eerste versie van de datapipeline schrijven.

**Gedaan**
- Projectmap `crosssell-iq` aangemaakt met de mappen `backend`, `data/raw`, `frontend`, `ml`, `tests` en `docs`.
- `CLAUDE.md` geschreven met de projectcontext, de milestones en de werkafspraken voor Claude Code.
- `.gitignore` aangemaakt zodat de data, de database, `.venv` en geheimen niet in Git komen.
- Kaggle CLI geïnstalleerd en ingelogd met `kaggle auth login`.
- `articles.csv`, `customers.csv` en `transactions_train.csv` gedownload en uitgepakt in `data/raw` (samen ongeveer 3,7 GB).
- Een Python virtual environment (`.venv`) ingesteld en gekozen als interpreter in VS Code.
- DuckDB 1.5.6 vastgelegd in een `requirements.txt`.
- Een eerste laadscript (`load_database.py`) geschreven dat de CSV's rechtstreeks naar Silver-tabellen in DuckDB laadt.
- De opdracht (Cloud & Ops-PDF) doorgenomen en mijn planning en aanpak daarmee vergeleken.
- De mappen `pipeline` en `notebooks` aangemaakt voor de nieuwe structuur.

**Waar liep ik vast**
- Kaggle aanmelden met een API-token lukte niet: de commando's op de Kaggle-pagina waren voor Mac en Linux, niet voor PowerShell. Opgelost met `kaggle auth login`, waarbij je via de browser inlogt en geen token hoeft te beheren.
- `pip install` installeerde DuckDB eerst in mijn globale Python 3.13 in plaats van in de `.venv` (Python 3.14). Ik leerde dat een terminal die gestart is voor je de interpreter kiest, de `.venv` niet gebruikt.
- Een map heette `Dockerfile`, maar een Dockerfile moet een bestand zijn. De map verwijderd.
- De mappen `pipeline` en `notebooks` stonden eerst in `data` in plaats van in de hoofdmap. `data` is alleen voor data, code staat ernaast.
- Ik twijfelde of de CSV's in `data/raw` al de Bronze-laag waren. Daar bestaan twee definities voor (zie technische keuzes).

**Wat ging vlot**
- De downloads zelf, en het uitpakken met PowerShell.
- De projectstructuur, zodra duidelijk was wat waar hoort.

**Technische keuzes**

*Datapipeline en medallion-structuur*
- Ik volg een strikte medallion-structuur:
  - **raw** (`data/raw`): de aanleverzone met de originele Kaggle-bestanden, die ik nooit wijzig;
  - **bronze**: de ingeladen data in DuckDB, inhoudelijk ongewijzigd (alle kolommen, alles als tekst), plus de metadatakolommen `_source_file` en `_loaded_at`;
  - **silver**: opgeschoonde tabellen met de juiste types en alleen de nodige kolommen;
  - **gold**: tabellen die klaar zijn voor gebruik. Voor Milestone 1 alleen de baseline-tabellen (populariteit per categorie, categorieën per klant, voorbeeldklanten). De modeldata volgt in Milestone 4.
- Zo kan ik altijd opnieuw beginnen vanaf de originele data, en is elke stap apart te controleren.
- Mijn eerste `load_database.py` sprong rechtstreeks van de CSV's naar Silver. Ik splits het op in `raw_to_bronze.py` en `bronze_to_silver.py`, zodat ik een stap apart opnieuw kan draaien zonder telkens 3,5 GB opnieuw in te laden.
- **`article_id` als tekst**: de ID's beginnen met een nul die zou verdwijnen als getal.

*Mappenstructuur*
- **`pipeline/`** bevat de data-engineering (raw naar gold), **`ml/`** later het model (Milestone 4). Mijn laadscript stond eerst in `ml`, maar data laden en opschonen is geen machine learning. Door ze te scheiden zegt elke mapnaam wat erin zit.
- De pipeline is een apart proces dat vooraf draait en de database bouwt. De C#-API voert de pipeline nooit uit, maar leest alleen het resultaat in read-only modus.

*Notebooks om te verkennen, scripts voor de pipeline*
- Ik verken de data in Jupyter-notebooks in `notebooks/`: de data bekijken, queries uitproberen, rare waarden opsporen en grafieken maken. Daar mag het rommelig zijn.
- Wat werkt, zet ik om naar `.py`-scripts in `pipeline/`. Die scripts draaien altijd van begin tot einde in dezelfde volgorde, met één commando.
- Waarom niet de hele pipeline in notebooks? In een notebook kun je cellen in willekeurige volgorde draaien, waardoor het bij mij werkt maar elders niet. Notebooks zijn in Git ook moeilijk leesbaar, omdat ze alle uitvoer bevatten. En voor Milestone 2 moeten Docker en GitHub Actions de pipeline automatisch kunnen uitvoeren, wat met een script het eenvoudigst is.
- Ik weet dat veel data-engineeringteams wel in notebooks werken, bijvoorbeeld in Databricks of Microsoft Fabric. Daar regelt het platform de volgorde, planning en versiebeheer. In mijn project draait alles lokaal en in Docker zonder zo'n platform, dus kies ik voor scripts.
- De pipeline mag nooit afhangen van een notebook: alles wat de pipeline nodig heeft, staat in de scripts.
- `ipykernel` (nodig om notebooks te draaien) zet ik in een apart `requirements-dev.txt`, omdat de pipeline zelf het niet nodig heeft.

*Omgeving en configuratie*
- **Virtual environment en vaste versies** in `requirements.txt`: zodat mijn project op een andere computer en later in Docker op dezelfde manier werkt.
- **`.env` voor geheimen**: API-sleutels en andere geheimen komen in een `.env`-bestand dat niet in Git staat, met een `.env.example` zonder echte waarden. Voor Milestone 1 heb ik nog geen geheimen, maar de bescherming staat al in `.gitignore`.
- **Geen npm**: de API is C# (NuGet), en de webpagina maak ik met gewone HTML en JavaScript in `wwwroot`. Eén project, één container en één URL maken Milestone 2 en 3 eenvoudiger. Een JavaScript-framework overweeg ik pas voor het optionele dashboard in Milestone 4.
- **Branch `main`**: de hoofdbranch heet `main`, omdat bij Milestone 3 een push naar `main` automatisch moet deployen. Vanaf Milestone 3 werk ik op aparte branches, zodat `main` altijd werkt.

*Data en Git*
- **Data niet in Git**: 3,7 GB is te groot voor een repository, en GitHub weigert bestanden boven 100 MB. Dit moet ik oplossen voor Milestone 2, waar "git clone en één commando" de volledige applicatie moet starten. Mijn plan: de API heeft alleen de kleine gold-tabellen nodig, niet de volledige transacties.

#### Keuze: DuckDB als database

**Probleem**
De H&M-dataset bevat ongeveer 31,8 miljoen transacties (3,5 GB als CSV), 1,4 miljoen klanten en 105.000 artikelen. Ik heb een database nodig die deze data snel kan tellen, groeperen en combineren, zowel in mijn pipeline (bronze, silver, gold) als voor mijn API.

**Overwogen alternatieven**
- **Pandas**: laadt alle data in het werkgeheugen. Met 3,5 GB aan transacties loopt mijn laptop vast, dus dit is niet geschikt voor de volledige dataset.
- **SQLite**: ook een database in één bestand, maar gemaakt voor kleine transacties (zoals één record opslaan of opzoeken), niet voor grote analyses. Veel trager voor mijn soort vragen.
- **PostgreSQL**: een volwaardige databaseserver. Krachtig, maar ik moet hem installeren, beheren en in Azure als aparte, betalende dienst draaien. Voor deze fase is dat te zwaar.

**Waarom DuckDB**
- Het is een analytische database die data per kolom opslaat. Bij een vraag zoals "hoeveel klanten kochten per categorie?" leest het alleen de nodige kolommen, waardoor analyses op 31 miljoen rijen in seconden gaan.
- Het draait als één bestand binnen mijn programma, zonder server, gebruikers of wachtwoorden.
- Het kan CSV-bestanden rechtstreeks lezen, wat de stap van raw naar bronze eenvoudig maakt.
- Het werkt zowel in Python (pipeline) als in C# (API, via DuckDB.NET).
- Met schema's (bronze, silver, gold) kan ik de medallion-structuur in één bestand organiseren.

**Beperkingen**
- Er kan maar één programma tegelijk naar het bestand schrijven. Ik moet dus mijn API en notebooks sluiten voordat ik de pipeline draai. Dat past bij mijn opzet: de pipeline schrijft vooraf, de API leest daarna in read-only modus.
- In de cloud is het een bestand dat met mijn container mee moet. Daarom laat ik de API alleen de kleine gold-tabellen gebruiken.

**Beslissing voor later**
Voor Milestone 1 gebruik ik alleen DuckDB. Bij Milestone 2 beslis ik of ik PostgreSQL toevoeg als database voor de API. Om die overstap makkelijk te houden, zet ik de databasetoegang in mijn API achter een interface (`IRecommendationRepository`), zodat ik alleen die laag moet aanpassen.

**Volgende stap**
- De mappen `pipeline` en `notebooks` naar de hoofdmap verplaatsen, en `requirements.txt` naar de hoofdmap.
- `pipeline/raw_to_bronze.py` schrijven en draaien, en de bronze-tabellen controleren.
- Daarna `bronze_to_silver.py`, en pas als die hetzelfde resultaat geeft, `load_database.py` verwijderen.
- Eerste commit en push naar GitHub.

### Sessie 1, vervolg: Git en de bronze-laag (1 oktober 2026)

**Gepland**
De projectregels bijwerken, de repository op GitHub zetten en de bronze-laag bouwen.

**Gedaan**
- `CLAUDE.md` bijgewerkt naar de nieuwe aanpak. `AGENTS.md` is nu alleen een verwijzing naar `CLAUDE.md`, zodat er één bron van projectregels is.
- `.gitignore` ingevuld (het bestand was leeg): data, de DuckDB-database, `.venv`, `.env`, `kaggle.json` en build-output worden uitgesloten. Getest in een aparte testrepo.
- Repository `crosssell-iq` aangemaakt op GitHub en de eerste commit gepusht ("Initial project blueprint").
- Branch `feature/notebook-pipeline` aangemaakt om de pipeline te bouwen zonder `main` te wijzigen.
- Notebook `01_bronze.ipynb` gemaakt en gedraaid: `bronze.articles` (105.542 rijen), `bronze.customers` (1.371.980) en `bronze.transactions` (31.788.324), telkens gecontroleerd tegenover de CSV's.
- Bronze daarna incrementeel gemaakt met een laadlogboek (`bronze.load_log`).
- De bronze-data verkend als basis voor de opschoonregels van silver.

**Waar liep ik vast**
- Bij de eerste push koppelde ik de remote aan een voorbeeld-URL. Opgelost met `git remote set-url origin`.
- Ik commitde het bronze-notebook op `main` voordat ik de feature-branch aanmaakte. Ik heb het zo gelaten, omdat de versie werkte en het terugdraaien de geschiedenis van `main` zou herschrijven.

**Technische keuzes**

*De pipeline eerst in notebooks, laag per laag*
- Ik bouw de pipeline eerst in notebooks: `01_bronze`, `02_silver`, `03_gold`. Een volgende laag begin ik pas als de vorige gecontroleerd is. Voor Milestone 2 zet ik de logica om naar scripts in `pipeline/`, omdat Docker en GitHub Actions scripts draaien en geen notebooks.
- Elk notebook controleert zijn resultaat (aantal rijen, kolommen, types) en stopt met een fout als een controle faalt.

*Incrementele pipeline*
- De Kaggle-bestanden veranderen nooit, maar ik bouw de pipeline toch incrementeel, zodat nieuwe leveringen verwerkt kunnen worden zonder de code aan te passen.
- Bronze houdt in `bronze.load_log` bij welke bestanden al geladen zijn, en laadt alleen nieuwe bestanden (append). Een tweede run laadt niets: de pipeline is idempotent.
- Het laden van een bestand en de regel in het laadlogboek gebeuren in één databasetransactie. Mislukt een lading, dan wordt alles teruggedraaid.
- Ik volg bestanden en geen rijen, omdat identieke transactierijen echte aankopen zijn: de dataset heeft geen kolom voor het aantal stuks.
- Plan voor de volgende lagen: silver voegt nieuwe transacties toe en werkt klanten en artikels bij met `MERGE`; gold gebruikt `MERGE` voor alle tabellen.
- Met `FULL_REFRESH = True` kan ik een laag altijd van nul opnieuw opbouwen.

*Geen SCD2*
- SCD2 (historiek van wijzigingen bijhouden) gebruik ik niet: de bron is één momentopname zonder wijzigingshistoriek. `MERGE` overschrijft gewijzigde waarden (SCD1). Ik voeg SCD2 pas toe als er nieuwe momentopnames binnenkomen en de historiek nodig wordt.
- Beperking voor Milestone 4: klantkenmerken zoals `age` en `club_member_status` hebben geen datum. Als feature kunnen ze informatie van na de referentiedatum bevatten (lekkagerisico).

*Git*
- Ik werk op een feature-branch en voeg die via een Pull Request samen met `main`. Zo blijft `main` een werkende versie.

**Volgende stap**
- Bronze incrementeel draaien, twee keer, om te tonen dat de tweede run niets laadt.
- `02_silver.ipynb` incrementeel maken en draaien.
- Daarna `03_gold.ipynb` met de baseline-tabellen.

### Sessie 2: 2 oktober 2026

**Gepland**
De incrementele bronze-laag op mijn eigen database draaien en de silver-laag bouwen.

**Gedaan**
- `01_bronze.ipynb` (incrementeel) gedraaid. Omdat mijn database nog bronze-tabellen zonder laadlogboek had, bouwde het notebook bronze één keer opnieuw op en maakte het `bronze.load_log` aan met drie bestanden.
- `02_silver.ipynb` incrementeel gebouwd en gedraaid. Resultaat:
  - `silver.customers`: 1.371.980 klanten, één rij per klant;
  - `silver.articles`: 105.542 artikels, één rij per artikel;
  - `silver.transactions`: 31.788.324 transacties, van 2018-09-20 tot 2020-09-22.
- Alle 17 silver-controles geslaagd: aantallen tegenover bronze, kolommen en types, unieke sleutels, elke transactie heeft een bestaande klant en een bestaand artikel, en de opschoonregels.
- Silver een tweede keer gedraaid: 0 nieuwe bestanden en niets veranderd. Silver is dus idempotent, net als bronze.
- 9.699 klanten hebben nooit iets gekocht. Die heb ik nodig voor de foutafhandeling van de API ("klant zonder aankoopgeschiedenis").
- `CLAUDE.md` en `AGENTS.md` bijgewerkt met de silver-regels.

**Waar liep ik vast**
- Silver faalde met "bronze.load_log not found". VS Code had het bronze-notebook nog open met de oude inhoud. Daardoor draaide de oude versie, en bij het opslagen overschreef VS Code de nieuwe versie op schijf. Opgelost met `git restore notebooks/01_bronze.ipynb`, waarna ik het notebook opnieuw opende.
- De uitvoer van een run was niet zichtbaar omdat ik het notebook niet had opgeslagen na het draaien.

**Technische keuzes**

*Opschoonregels silver*
- `fn` en `active` worden `BOOLEAN`: `1.0` wordt `TRUE`, leeg blijft `NULL`. De dataset zegt niet wat leeg betekent, dus `NULL` (onbekend) is eerlijker dan `FALSE`.
- `fashion_news_frequency`: `None` en `NONE` samengevoegd tot `NONE`.
- `postal_code` laat ik weg: niet nodig voor de baseline, en minder persoonsgegevens bewaren is veiliger (dataminimalisatie). Het staat nog in bronze.
- Bij artikels houd ik alleen de leesbare namen. De numerieke codes bevatten dezelfde informatie, en `detail_desc` gebruik ik niet.
- De categorie `Unknown` blijft in silver. Silver beschrijft de data zoals ze is; of `Unknown` aanbevolen mag worden, beslis ik in gold.
- De 2.974.905 identieke transactierijen blijven staan. De dataset heeft geen kolom voor het aantal stuks: het zijn meerdere stuks van hetzelfde artikel op dezelfde dag, dus echte aankopen.
- `price` is een geschaalde waarde van Kaggle, geen bedrag in euro.

*Incrementeel laden in silver*
- `silver.load_log` houdt bij welke bronze-bestanden silver al verwerkte.
- Transacties zijn gebeurtenissen die achteraf niet veranderen: nieuwe rijen worden toegevoegd (append).
- Klanten en artikels beschrijven een toestand die kan veranderen: ze worden bijgewerkt met `MERGE` (SCD1, de nieuwste momentopname wint).
- `customer_id` en `article_id` zijn primary keys, zodat de database zelf geen dubbele klant of dubbel artikel toelaat.
- Ik gebruik `MERGE ... UPDATE BY NAME` en niet `UPDATE SET *`. Ik testte dat `UPDATE SET *` kolommen op positie koppelt: bij een andere kolomvolgorde komen waarden ongemerkt in de verkeerde kolom.
- Wordt bronze opnieuw opgebouwd, dan merkt silver dat aan de gewijzigde laadtijden en bouwt het zichzelf ook opnieuw op. Zo kan silver nooit verouderde of dubbele data bevatten.

**Volgende stap**
- `02_silver.ipynb` committen op `feature/notebook-pipeline`.
- `03_gold.ipynb` met `gold.category_popularity`, `gold.customer_categories` en `gold.example_customers`. Eerst beslissen wat er met `Unknown` en de heel kleine categorieën gebeurt.

### Sessie 3: 4 tot 8 oktober 2026

**Gepland**
De gold-laag bouwen in `03_gold.ipynb` en de drie notebooks omzetten naar scripts in `pipeline/`, met `run_pipeline.py` als één commando.

**Gedaan**
- `03_gold.ipynb` gebouwd en gedraaid. Resultaat:
  - `gold.customers`: 1.371.980 klanten;
  - `gold.customer_categories`: 4.819.805 rijen (klant en categorie);
  - `gold.category_popularity`: 18 categorieën;
  - `gold.example_customers`: 12 demo-klanten.
- Alle 10 gold-controles geslaagd. Een tweede run gaf "Gold is already up to date": gold is idempotent.
- De logica van de drie notebooks omgezet naar scripts: `raw_to_bronze.py`, `bronze_to_silver.py`, `silver_to_gold.py`, de gedeelde controles in `check_quality.py`, en `run_pipeline.py` dat de drie lagen na elkaar draait.
- De scripts regel per regel vergeleken met de notebooks: de laadlogica en de controles zijn gelijk. De verschillen zijn bewust: `--full-refresh` in plaats van `FULL_REFRESH`, het pad naar de database, en de inspectiequeries die alleen in de notebooks staan.
- `check_quality.py` apart gedraaid op de bestaande database: alle 43 controles geslaagd (16 bronze, 17 silver, 10 gold).
- `requirements.txt` (DuckDB) en `requirements-dev.txt` (`ipykernel`) in de hoofdmap gezet; `ml/requirements.txt` verwijderd.
- README aangevuld met de stappen om de pipeline te draaien en de definitie van de populariteitsscore.

**Planning tegenover werkelijkheid**
- Gepland: pipeline klaar op 5 oktober, daarna de API van 6 tot 12 oktober.
- Werkelijk: de pipeline was op 8 oktober klaar (inclusief controle), de API is nog niet gestart.

**Waar liep ik vast**
- Bij de controle bleek dat 506 klanten alleen artikels uit de categorie `Unknown` kochten. Omdat gold `Unknown` uitsluit, hebben ze 0 categorieën en lijken ze op klanten die nooit iets kochten. Een van de drie demo-klanten met 0 categorieën is zo'n klant (zie technische keuzes).

**Technische keuzes**

*Inhoud van gold*
- `gold.category_popularity`: per categorie het aantal unieke kopers. De `popularity_score` is dat aantal gedeeld door het aantal kopers van de grootste categorie, dus tussen 0 en 1. Het is geen kans dat een klant iets koopt.
- `gold.customer_categories`: per klant de categorieën die die al kocht, met de eerste aankoopdatum en het aantal aankopen.
- `gold.customers`: alle klanten, ook wie nooit iets kocht. Zo kan de API een onbekende klant (`404`) onderscheiden van een bestaande klant zonder aankopen.
- `gold.example_customers`: telkens drie klanten met 0, 1, 2 tot 3 en 4 of meer gekochte categorieën, gekozen op laagste `customer_id`. Elke run geeft dus dezelfde demo-klanten, en omdat het ID een hash is, is die keuze in de praktijk willekeurig.

*Categorieën*
- `Unknown` en lege categorieën worden in gold uitgesloten: een aanbeveling "Unknown" is niet bruikbaar.
- Heel kleine categorieën (bijvoorbeeld `Fun` met 5 kopers) blijven staan. Door hun lage score komen ze altijd onderaan de ranking.

*Klanten met alleen `Unknown`-aankopen*
- De 506 klanten die alleen `Unknown` kochten, krijgen dezelfde aanbevelingen als klanten die nooit iets kochten. Gold scheidt die twee groepen daarom niet.
- De API mag wel niet zeggen dat zo'n klant nooit iets kocht. De melding wordt "geen aankopen in een aanbeveelbare categorie". Dat staat nu in `03_gold.ipynb` en in `CLAUDE.md`/`AGENTS.md`.

*Incrementeel laden in gold*
- `gold.source_log` onthoudt welke silver-versie gold verwerkte. Is silver niet veranderd, dan slaat gold alles over.
- Is silver wel veranderd, dan berekent gold alle tabellen opnieuw. Silver-transacties houden hun bronbestand niet bij, dus gold kan niet per bestand bijwerken. Voor 18 categorieën en één momentopname is volledig herberekenen eenvoudig en correct.
- Dit wijkt af van het oorspronkelijke plan "`MERGE` voor alle gold-tabellen": de code doet wel een `MERGE`, maar na het leegmaken van de tabellen werkt dat in de praktijk als volledig herladen.
- Het herberekenen en het bijwerken van `gold.source_log` gebeuren in één transactie.

*Geen sterschema*
- Gold is geen sterschema met feiten- en dimensietabellen. Gold heeft één gebruiker, de API, en bevat daarom kleine tabellen die precies op de aanbevelingsvraag zijn afgestemd. Een sterschema is vooral nuttig voor BI-analyse en zou hier extra joins toevoegen. De opdracht vraagt er ook niet om. Bij het optionele dashboard in Milestone 4 bekijk ik dit opnieuw.

*Scripts*
- Elk script heeft een `main()`-functie, sluit de databaseverbinding altijd (ook bij een fout) en kan apart draaien. `--full-refresh` bouwt een laag opnieuw op.
- De controles staan één keer in `check_quality.py`. De scripts gebruiken ze na het laden, en het bestand kan ook alleen draaien om een bestaande database read-only te controleren.

*Voor Milestone 4*
- De populariteit gebruikt nu alle data tot september 2020. Om de baseline eerlijk met het gepersonaliseerde model te vergelijken, moet ik ze opnieuw berekenen met alleen data tot de referentiedatum, anders lekt er informatie uit de toekomst in.

**Volgende stap**
- `run_pipeline.py` twee keer draaien om te tonen dat de scripts idempotent zijn.
- `01_bronze.ipynb` opnieuw draaien en opslaan met uitvoer.
- Silver, gold en de scripts committen op `feature/notebook-pipeline`.
- Beginnen aan de C#-API: project, `GET /health`, read-only DuckDB-verbinding en de repository.

### Sessie 4: 8 oktober 2026

**Gepland**
De pipeline committen en pushen, en de C#-API starten.

**Gedaan**
- De pipeline in kleine commits op `feature/notebook-pipeline` gezet en gepusht: de genummerde secties in het bronze-notebook, het silver-notebook, het gold-notebook, de pipeline-scripts met de requirements, en de bijgewerkte projectregels en het logboek.
- Pull Request #1 gemerged in `main`.
- `run_pipeline.py` twee keer gedraaid: elke laag meldde "up to date", alle 43 controles slaagden en het databasebestand bleef ongewijzigd. De scripts zijn dus idempotent, net als de notebooks.
- De DuckDB CLI geïnstalleerd (`winget install DuckDB.cli`) om de database te bekijken in de browser met `duckdb -readonly data\crossselliq.duckdb -ui`.
- API stap 1: een ASP.NET Core-project (.NET 10) in `backend/CrossSellIQ.Api` en een solution-bestand `CrossSellIQ.slnx` in de hoofdmap, met `GET /health`.
- API stap 2: een read-only DuckDB-verbinding (DuckDB.NET 1.5.6, dezelfde versie als de pipeline). `/health` controleert nu ook of de gold-tabellen leesbaar zijn.
- Getest: met de juiste database geeft `/health` `200 Healthy`; met een verkeerd pad `503 Unhealthy`; met een leeg pad start de API niet. Terwijl de API draait, kan de pipeline de database nog openen om te schrijven.
- De werking van de 506 klanten met alleen `Unknown`-aankopen vastgelegd in `03_gold.ipynb`, `CLAUDE.md` en `AGENTS.md`.

**Waar liep ik vast**
- Pull Request #1 bevatte alleen de bronze-commit, omdat de andere commits toen nog niet gemaakt waren. De rest gaat via een tweede Pull Request naar `main`.
- Na `winget install DuckDB.cli` herkende de terminal het commando `duckdb` niet. Windows had het pad aangepast, maar een terminal die al openstond, ziet dat pas na een herstart.
- In `.gitignore` stond `data/`. Die regel geldt voor elke map met die naam, op elk niveau, en omdat Windows geen onderscheid maakt tussen hoofdletters en kleine letters, negeerde Git ook de map `Data/` van de API. De API-code zou dus nooit in Git terechtkomen. Opgelost met `/data/`, zodat alleen de datamap in de hoofdmap genegeerd wordt.

**Technische keuzes**

*Opbouw van de API*
- Lagen: Controller, Service, Repository, database. Elke laag heeft één taak, en de controller bevat geen SQL.
- Het lege `web`-sjabloon in plaats van `webapi`, zodat er geen voorbeeldcode in zit die ik later moet weghalen.
- Een solution-bestand in de hoofdmap, zodat `dotnet build` en `dotnet test` met één commando werken. Dat is ook nodig voor GitHub Actions in Milestone 2.

*Health check*
- `/health` gebruikt de ingebouwde health checks van ASP.NET Core. Docker (Milestone 2) en Azure (Milestone 3) kunnen dat endpoint gebruiken om te zien of de app werkt.
- Bij een fout ziet de buitenwereld alleen `Unhealthy`. De details (pad en foutmelding) staan in de serverlog.

*Databaseverbinding*
- Het pad naar de database staat in `appsettings.json` en niet in de code. In Docker kan ik het overschrijven met de omgevingsvariabele `Database__Path`.
- Een leeg pad is een configuratiefout: de API stopt dan meteen bij het opstarten. Een pad naar een ontbrekend bestand laat de API wel starten, maar `/health` geeft dan `503`. Zo zie je wat er mis is.
- De verbinding is read-only: de API kan de database technisch niet wijzigen.
- Elke aanvraag opent een eigen verbinding en sluit die meteen. Zo blokkeert een draaiende API de pipeline niet.

**Volgende stap**
- API stap 3 tot 6: repository, service en endpoint, foutafhandeling en tests.
- De webpagina en de README.

### Sessie 5: 10 oktober 2026

**Gepland**
De rest van de API (repository, service, endpoints, foutafhandeling, tests), de webpagina en de README.

**Gedaan**
- API stap 3, de repository: `IRecommendationRepository` met de implementatie `DuckDbRecommendationRepository`. Die leest uit gold of een klant bestaat, de populariteit per categorie, de gekochte categorieën van een klant en de demo-klanten. Alle SQL gebruikt parameters.
- API stap 4, de service en de endpoints: `GET /api/recommendations/{customerId}?limit=5` en `GET /api/example-customers`.
- API stap 5, de foutafhandeling: `400` bij een ongeldig ID of een ongeldige `limit`, `404` bij een onbekende klant, `503` als de database niet bereikbaar is, en een melding als een klant geen aanbeveelbare aankopen heeft of al alle categorieën kocht. Daarnaast beveiligingsheaders, waaronder een Content Security Policy.
- API stap 6: een testproject `tests/CrossSellIQ.Api.Tests` met 24 tests. Alle 24 slagen.
- Stap 7: een webpagina in `wwwroot` met een invoerveld, 12 demo-klanten, een tabel met aanbevelingen en score, de al gekochte categorieën, en laad- en foutmeldingen.
- Stap 8: de README herschreven, van clonen tot demo, met de API-endpoints en de definitie van de score.
- Tegen de echte database getest. Een klant met 7 gekochte categorieën kreeg 5 nieuwe, zonder één al gekochte. Een klant zonder aanbeveelbare aankopen kreeg de populairste categorieën met een melding. Een ID in hoofdletters werkte, `abc` gaf `400`, een onbekend ID `404`, en een verkeerd databasepad `503`.
- De webpagina in de browser getest, ook op een mobiele breedte (390 pixels): geen fouten in de console, geen overtredingen van de Content Security Policy, en geen horizontaal scrollen.
- De map `backend` hernoemd naar `src`, en de lege map `frontend` verwijderd. De API staat nu in `src/CrossSellIQ.Api`; het solution-bestand, het testproject en de README zijn aangepast.

**Planning tegenover werkelijkheid**
- Gepland: de API van 6 tot 12 oktober, de webpagina en README op 13 en 14 oktober.
- Werkelijk: de API, de webpagina en de README stonden op 10 oktober. De achterstand van de pipeline is daarmee ingehaald.

**Waar liep ik vast**
- Ik heb `git add backend/` gecommit terwijl stap 3 tot 5 al in de map stonden. Commit `39bfe37` ("Add API project with health endpoint and read-only DuckDB connection") bevat daardoor ook de repository, de service en de foutafhandeling. Bovendien verwijst `CrossSellIQ.slnx` in die commit al naar het testproject, dat er nog niet in zit, waardoor `dotnet build` op precies die commit faalt. Ik heb de commit niet herschreven, omdat hij al gepusht was. De volgende commit voegt de tests toe, en daarmee bouwt het project weer.
- Op de webpagina stond bij de demo-klanten eerst "0 categories bought". Dat klopt niet voor de klant die alleen `Unknown` kocht, en het is hetzelfde probleem als bij de API-melding. Aangepast naar "No recommendable purchases yet".

**Technische keuzes**

*De logica zit in de service, niet in de SQL*
- De repository haalt ruwe gegevens op: de 18 categorieën met hun score, en de categorieën die de klant al kocht. De service sluit de gekochte categorieën uit, sorteert en beperkt het aantal.
- Zo test ik de echte baseline-logica zonder database. Het gaat om zo weinig rijen dat het geen verschil in snelheid maakt.

*Validatie*
- Een klant-ID moet uit precies 64 hexadecimale tekens bestaan. Spaties en hoofdletters worden eerst opgevangen.
- De controle gebeurt vóór er SQL draait. Een poging tot SQL-injectie geeft dus al een `400`, en de SQL gebruikt daarnaast toch parameters.
- `limit` ligt tussen 1 en 20, standaard 5.

*Klanten zonder aanbeveelbare aankopen*
- Dat is geen fout: ze krijgen `200`, de populairste categorieën en de melding "no purchases in a recommendable category". Die melding klopt zowel voor de 9.699 klanten die nooit iets kochten als voor de 506 klanten die alleen `Unknown` kochten.

*Database niet bereikbaar*
- Een centrale handler zet elke databasefout om in `503`. Hij reageert op `DbException`, de gemeenschappelijke basisklasse van databasestuurprogramma's in .NET, zodat het ook werkt als ik later PostgreSQL gebruik.
- De oorzaak staat alleen in de serverlog, niet in het antwoord.

*Antwoord van de API*
- Naast de afgesproken velden (`customerId`, `recommendations` met `category`, `score` en `reason`) geeft de API ook `purchasedCategories` en `message` terug. Zo zie je in de demo meteen dat al gekochte categorieën nooit aanbevolen worden.

*Tests*
- De tests gebruiken een nep-repository met vaste gegevens in plaats van de database. Ze werken dus ook in GitHub Actions (Milestone 2), waar de database van 3 GB niet staat.
- Twee soorten tests: tests van de service (de baseline-logica) en tests van de hele HTTP-route met `WebApplicationFactory` (statuscodes, foutafhandeling).
- In de nep-gegevens staan de categorieën bewust niet gesorteerd, zodat de test bewijst dat de service sorteert.

*Webpagina*
- Gewone HTML, CSS en JavaScript, zonder framework, geserveerd door de API zelf. Eén project en één URL maken Docker en Azure eenvoudiger.
- Alle gegevens uit de API worden met `textContent` op de pagina gezet, nooit met `innerHTML`. Zo kan data uit de API nooit als HTML of script uitgevoerd worden (bescherming tegen XSS).
- De Content Security Policy laat alleen scripts en stijlen van de eigen site toe. Daarom staan JavaScript en CSS in aparte bestanden.
- Toegankelijkheid: labels bij elk veld, zichtbare focus, foutmeldingen die een schermlezer voorleest, en na een zoekopdracht gaat de focus naar de resultaten.

*Mapnamen: `src` in plaats van `backend` en `frontend`*
- De webpagina staat in `wwwroot`, de standaardmap van ASP.NET voor statische bestanden, en wordt door de API zelf geserveerd. Daardoor bevatte de map `backend` ook de frontend, en bleef de map `frontend` leeg.
- `src` (de broncode van de applicatie, naast `tests`) is de gebruikelijke naam in .NET-projecten en beschrijft de inhoud correct. Komt er in Milestone 4 een apart dashboard met een framework, dan kan een aparte frontend-map opnieuw zinvol worden.

**Volgende stap**
- De tests, de webpagina en de README committen en pushen.
- Eindtest: de repository in een lege map clonen en alles opstarten met alleen de README.
- Pull Request #2 naar `main`.

### Afronding Milestone 1

**Commits, pushes en merges**

| Datum en tijd | Wat | Commit of PR |
|---|---|---|
| 1 okt, 21:02 (push 21:04) | Initial project blueprint, op `main` | `888f603` |
| 1 okt, 21:31 (push 21:31) | Bronze-notebook | `ff946d4` |
| 1 okt, 22:21 | Bronze incrementeel met laadlogboek | `f179c19` |
| 8 okt, 15:26 | Genummerde secties in het bronze-notebook | `6d9cd98` |
| 8 okt, 15:36 | Merge naar `main` | PR #1 |
| 8 okt, 16:27 | Silver-notebook | `9d0263e` |
| 8 okt, 21:11 | Gold-notebook en pipeline-scripts met `run_pipeline.py` | `8bef2f2`, `bb49ce8` |
| 8 okt, 21:12 | Projectregels en logboek bijgewerkt | `ebb58dd` |
| 8 okt, 21:15 | Merge naar `main` | PR #2 |
| 8 okt, 21:40 | Alleen de datamap in de hoofdmap negeren (`/data/`) | `26732c1` |
| 10 okt, 14:16 | API-project met `/health` en read-only DuckDB-verbinding | `39bfe37` |
| 10 okt, 15:08 | Map `backend` hernoemd naar `src` | `8b6ea86` |
| 10 okt, 19:45 tot 19:47 | Tests, webpagina, README en logboek | `a70331f`, `0484784`, `6921994`, `b0c991b` |
| 10 okt, 19:50 | Merge naar `main` | PR #3 |

**Planning tegenover werkelijkheid**
- Gepland: klaar op 15 oktober, met een buffer tot de deadline van 16 oktober.
- Werkelijk: alles stond op `main` op 10 oktober, met PR #3. De pipeline liep drie dagen uit (8 in plaats van 5 oktober), maar de API, de webpagina en de README waren sneller klaar dan gepland.
- Wat in sessie 5 "Pull Request #2" heette, werd uiteindelijk PR #3, omdat PR #2 al gebruikt was voor de rest van de pipeline.

**Resultaat tegenover de criteria**

| Criterium | Hoe ik het oploste |
|---|---|
| App draait lokaal met een baseline | Pipeline met één commando (`run_pipeline.py`), API en webpagina met `dotnet run` |
| Duidelijk endpoint met aanbevelingen | `GET /api/recommendations/{customerId}`, met foutafhandeling (`400`, `404`, `503`) |
| Nette codestructuur | Medallion-lagen in de pipeline, en Controller, Service, Repository in de API, met 24 tests |




## Milestone 2: containerisatie en CI

**Criteria uit de opdracht:** `git clone` plus één commando geeft een draaiende volledige stack, de README volstaat om zonder hulp te starten, er staan geen secrets in de repository, en elke push start automatisch een build in GitHub Actions. De engine wordt opgesplitst in logische componenten.

### Sessie 6: 4 november 2026

**Gepland**
Bekijken wat Milestone 2 vraagt, een werkwijze voor branches kiezen en Docker installeren.

**Gedaan**
- De criteria van Milestone 2 naast mijn project gelegd. Er was nog geen Dockerfile, geen Compose-bestand en geen workflow. `.env` en `kaggle.json` stonden al in `.gitignore`.
- Docker Desktop geïnstalleerd: Docker 29.9 en Compose v5.6, met ongeveer 8 GB geheugen voor Docker.
- Mijn lokale `main` bijgewerkt met `git pull` (die liep 16 commits achter) en de branch `feature/milestone-2` aangemaakt vanaf `main`.
- Een plan in stappen gemaakt, één stap per commit: API-image, pipeline-image, Compose, CI.

**Waar liep ik vast**
- Ik wist niet goed op welke branch ik al die tijd werkte. Dat bleek `feature/notebook-pipeline` te zijn, die al via PR #3 in `main` zat.
- Op GitHub stonden drie branches, waarvan twee (`feature/notebook-pipeline` en `feature/milestone-1`) al volledig gemerged waren. Ik heb ze laten staan; ze zitten niet in de weg.

**Technische keuzes**

*Een branch per milestone, geen vaste `dev`-branch*
- Ik maak per milestone een nieuwe branch vanaf een bijgewerkte `main` en merge die met een Pull Request terug. Dat heet GitHub flow.
- Een `dev`-branch betekent twee keer mergen (feature naar `dev`, `dev` naar `main`), zonder echte winst voor een project waar ik alleen aan werk.
- Vanaf Milestone 3 deployt `main` automatisch, dus `main` moet altijd werken. Een PR met een groene CI geeft dat.

### Sessie 7: 7 november 2026

**Gepland**
De API en de pipeline in containers zetten, Docker Compose toevoegen en de CI-workflow maken.

**Gedaan**

| Commit (push) | Wat |
|---|---|
| `1fab220`, 16:18 (16:19) | `Dockerfile` en `.dockerignore` voor de API |
| `ed48945`, 18:10 (18:10) | `Dockerfile.pipeline` en `Dockerfile.pipeline.dockerignore` |
| `23bdcb0`, 18:12 (18:12) | `compose.yaml` en de Docker-secties in de README |
| `ec84a6d`, 19:04 (19:04) | `.github/workflows/ci.yml` en een CI-sectie in de README |

- **API-image:** twee fasen. De build-fase met `dotnet/sdk:10.0` doet `restore` en `publish` in `Release`; de runtime-fase met `dotnet/aspnet:10.0` bevat alleen de gepubliceerde app. De app luistert op poort 8080, draait als gewone gebruiker (`USER $APP_UID`) en krijgt het databasepad via `Database__Path=/data/crossselliq.duckdb`.
- **Pipeline-image:** `python:3.14-slim`, installeert `requirements.txt`, kopieert `pipeline/`, draait als gebruiker `app` en start `run_pipeline.py`.
- **Compose:** twee services. `pipeline` krijgt de lokale map `./data` als bind mount. `api` start pas als de pipeline geslaagd is (`depends_on` met `service_completed_successfully`), krijgt alleen het databasebestand, alleen-lezen, en is bereikbaar op `127.0.0.1:5168`.
- **CI:** bij elke push restore, build en test van de .NET-oplossing, en daarna een build van beide Docker-images.
- De hele Dockerfile regel per regel leren lezen: wat `WORKDIR`, `COPY`, `restore`, `publish`, `--configuration Release`, `--no-restore`, `ENV`, `USER`, `EXPOSE` en `ENTRYPOINT` doen, en waarom er twee fasen zijn.

**Waar liep ik vast**
- Bij de commit van stap 2 viel het woord "Add" weg uit de boodschap: er staat " Docker image for the data pipeline", met een spatie vooraan. Ik heb het zo gelaten, omdat aanpassen een force-push op een gepushte commit zou vragen.
- De README-sectie over de pipeline zat niet in die commit. Ze ging mee met de commit van stap 3, samen met de sectie over Compose.
- Mijn eerste `git status` toonde meer dan stap 2 (ook `compose.yaml` en een extra lege regel in de `Dockerfile`). Ik heb alleen de bestanden van stap 2 klaargezet en de lege regel teruggedraaid met `git restore`.

**Technische keuzes**

*Multi-stage build*
- De SDK-image is ongeveer 900 MB, de runtime-image met mijn app ongeveer 250 MB. De eindimage bevat geen compiler en geen broncode: kleiner, sneller te downloaden en minder aanvalsoppervlak.
- Eerst alleen de `.csproj` kopiëren en `restore` draaien, daarna pas de code. Zo hergebruikt Docker de laag met de NuGet-pakketten zolang de pakketten niet veranderen.

*Veiligheid in de images*
- Beide containers draaien als gewone gebruiker, niet als `root`.
- De `.dockerignore`-bestanden werken als allowlist: eerst alles uitsluiten (`**`), dan alleen de nodige map toelaten. Daardoor kunnen data, `.venv`, `.env` of `kaggle.json` nooit in een image belanden, ook niet als ze per ongeluk in de projectmap staan.
- De API krijgt de database alleen-lezen in Compose. Mijn regel "de API leest alleen" wordt zo door Docker afgedwongen.
- De poort is alleen op mijn eigen laptop bereikbaar (`127.0.0.1`), niet op het netwerk.

*De data blijft buiten de images*
- De database zit niet in de image maar wordt bij het starten aangekoppeld. De image bevat alleen code.
- `create_host_path: false` zorgt voor een duidelijke fout als `./data` ontbreekt, in plaats van een lege map.

*CI zonder data*
- De tests gebruiken de nep-repository, dus GitHub Actions heeft de Kaggle-data niet nodig.
- `permissions: contents: read` en `persist-credentials: false`: de workflow kan de code alleen lezen.
- De versies van de acties staan vast (`actions/checkout@v7.0.1`, `actions/setup-dotnet@v6.1.0`), zodat een nieuwe versie de workflow niet ongemerkt verandert.

### Sessie 8: 8 november 2026

**Gepland**
Milestone 2 naar `main` brengen en het geheel begrijpen.

**Gedaan**
- 16:27: PR #4 gemerged, met de vier commits van sessie 7.
- De volledige Milestone 2 van begin tot einde doorgenomen, bestand per bestand.
- Uitgezocht waarom de frontend en de backend in hetzelfde project zitten: de webpagina staat in `wwwroot` en wordt door de API zelf geserveerd. Dat geeft één container en één URL.
- In de opdracht gevonden waar "één URL" staat: op pagina 5 van de PDF ("Volledig bereikbaar via 1 URL"), als eis voor het hele project. Bij Milestone 3 staat "Publieke URL werkt".

**Technische keuzes**

*Frontend in de API*
- Gewone HTML, CSS en JavaScript hebben geen eigen bouwstap nodig. In de API blijven ze op hetzelfde adres als de data, dus geen CORS-instellingen en één deploy.
- De JavaScript gebruikt relatieve paden (`/api/...`), zodat dezelfde code lokaal en in de cloud werkt.

### Sessie 9: 12 november 2026

**Gepland**
De Dockerfiles opschonen en Milestone 2 afronden voor de deadline van 13 november.

**Gedaan**

| Tijd | Wat | Commit of PR |
|---|---|---|
| 13:32 | Merge van `main` naar `feature/milestone-2` | PR #5 |
| 13:33 | Merge naar `main` | PR #6 |
| 13:37 (push 13:38) | Build-fasen in de API-`Dockerfile` benoemd met commentaar, en de pipeline-gebruiker vereenvoudigd | `28d4088` |
| 13:40 | Merge naar `main` | PR #7 |
| 13:42 | Merge van `main` naar `feature/milestone-2` | PR #8 |
| 13:44 | Merge naar `main` | PR #9 |
| 13:44 | Merge van `main` naar `feature/milestone-2` | PR #10 |

- In `Dockerfile.pipeline` maakt `useradd` nu alleen de gebruiker aan, zonder thuismap, `mkdir` en `chown`. `HOME` staat niet meer in de `ENV`. Met Compose wordt `/app/data` toch overdekt door de aangekoppelde lokale map, en dan bepalen de rechten van die map of er geschreven mag worden.

**Waar liep ik vast**
- Ik heb PR's in twee richtingen gemaakt: van de feature-branch naar `main`, en daarna van `main` terug naar de feature-branch (#5, #8 en #10), om ze gelijk te houden. Dat was niet nodig. Beter is: na het mergen een nieuwe branch maken vanaf een bijgewerkte `main`. Zo doe ik het vanaf Milestone 3.

**Planning tegenover werkelijkheid**
- Gepland: Milestone 2 klaar voor 13 november.
- Werkelijk: klaar op 12 november, met het werk verdeeld over vier dagen (4, 7, 8 en 12 november). Het bouwen zelf gebeurde op één dag (7 november).

### Afronding Milestone 2

**Resultaat tegenover de criteria**

| Criterium | Hoe ik het oploste |
|---|---|
| `git clone` plus één commando | `docker compose up --build -d` bouwt beide images, draait de pipeline en start daarna de API |
| README volstaat | Secties "Run the data pipeline in Docker", "Run the local stack with Docker Compose" en "Continuous integration" |
| Geen secrets in de repository | `.gitignore` en twee `.dockerignore`-bestanden als allowlist. Milestone 2 gebruikt geen secrets. |
| Elke push start een build | `.github/workflows/ci.yml` op elke push, op elke branch |
| Logische componenten | Twee containers: pipeline (Python) en API met webpagina (C#) |

**Beperking**
- De drie Kaggle-bestanden moeten vóór `docker compose up` in `data/raw` staan. Een automatische download met een Kaggle-sleutel uit `.env` stond in mijn eerste plan, maar heb ik niet gebouwd. De README zegt dat duidelijk: "A fresh clone still needs the three Kaggle CSV files placed in `data/raw` before the Compose command".

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

**Reflectie Milestone 2**
*Zelf in te vullen: wat ging goed, wat niet, wat leerde ik, wat zou ik anders doen.*

## Milestone 3: cloud deployment en CI/CD

**Criteria uit de opdracht:** de publieke URL werkt, een push naar `main` deployt automatisch, en ik kan de deploymentarchitectuur en de kostenbeheersing (free tier, credits, budget alerts) uitleggen.

**Live URL:** https://crossselliq.salmonpond-b87be68e.germanywestcentral.azurecontainerapps.io/

De volledige technische uitleg staat in `docs/deployment.md`. Hieronder staat hoe ik het gebouwd heb.

### Sessie 10: 19 november 2026

**Gepland**
De app in Azure zetten met een publieke URL, en een push naar `main` automatisch laten deployen.

**Gedaan, in volgorde**

*Voorbereiding*
- `main` gecontroleerd: op GitHub stond alles van Milestone 2, maar mijn lokale `main` liep 27 commits achter. Bijgewerkt met `git pull` en de branch `feature/milestone-3` aangemaakt vanaf `main`.
- De Azure CLI geïnstalleerd en ingelogd met `az login`.
- Overgeschakeld naar mijn eigen abonnement met `az account set --subscription "Azure for Students"`.
- De diensten `Microsoft.App`, `Microsoft.OperationalInsights` en `Microsoft.Storage` geregistreerd, later ook `Microsoft.ManagedIdentity`.
- De resource group `rg-crossselliq` aangemaakt in Germany West Central.

*Een kleine database voor de cloud*
- 13:03 (push 13:03): `pipeline/export_gold.py`, commit `b74c102`. Het script kopieert alleen het `gold`-schema naar `data/crossselliq_gold.duckdb`, controleert per tabel het aantal rijen en vervangt het oude bestand pas als alles klopt.
- Het storage account `stcrossselliq1057` (`Standard_LRS`, minimaal TLS 1.2, geen publieke blob-toegang) en de file share `gold-data` (quotum 1 GB) aangemaakt, en het gold-bestand geüpload (174.075.904 bytes).

*Het image naar GitHub Container Registry*
- 14:03 (push 14:03): de job `publish-image` in `ci.yml`, commit `b666a64`. Hij draait na een geslaagde `build-and-test`, alleen op `main` of bij een handmatige start, logt in met het ingebouwde `GITHUB_TOKEN` en pusht het image met twee tags: de commit-SHA en `latest`.
- 14:05: PR #11 gemerged. De run op `main` was groen: `build-and-test` in 1m16s, `publish-image` in 43s.
- Gecontroleerd dat het pakket `crossselliq-api` op GitHub publiek staat.

*De Container App*
- De Container Apps-omgeving `cae-crossselliq` aangemaakt, met `--environment-mode WorkloadProfiles`, en de share alleen-lezen gekoppeld als `golddata`.
- 14:43 (push 14:43): `deploy/containerapp.template.yaml`, commit `ffad89f`. Image van GHCR, HTTPS op poort 8080, de share op `/data`, `Database__Path=/data/crossselliq_gold.duckdb`, 0,5 vCPU en 1 GiB, een readiness probe op `/health`, en schalen tussen 0 en 1 replica.
- De Container App `crossselliq` aangemaakt met `az containerapp create --yaml`. Getest: `/health` gaf `Healthy`, de webpagina en de aanbevelingen werkten, een onbekende klant gaf `404`, ongeldige invoer `400`, `http` werd doorgestuurd naar `https`, en de security headers kwamen mee.

*Automatisch deployen*
- De managed identity `id-crossselliq-github` aangemaakt, met de rol Contributor op alleen `rg-crossselliq`, en een federated credential `github-main` die alleen mijn repository op `main` vertrouwt.
- Drie repository secrets gezet in GitHub: `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` en `AZURE_SUBSCRIPTION_ID`.
- 14:59 (push 14:59): de job `deploy` in `ci.yml`, commit `e3c8b66`. Hij logt in met OIDC, zet de app op het image van de commit en controleert daarna `/health` met tot 10 pogingen.
- 15:04: PR #12 gemerged. Na het oplossen van de OIDC-fout (zie hieronder) werden alle drie de jobs groen, en draaide Azure het image `crossselliq-api:22e7b7f...`, de commit van de merge.

*Documentatie, kosten en beveiliging*
- 15:37 (push 15:37): `docs/deployment.md` en een uitgebreide README, commit `01c6ed0`.
- In de Azure Portal het budget `budget-crossselliq` ingesteld: 10 per maand, met e-mailwaarschuwingen bij 50, 80 en 100% van de werkelijke kosten.
- 15:48 (push 15:48): de Privacy Policy, de Terms and Conditions, links in de footer, de HSTS-header en vijf nieuwe tests, commit `4fe007f`. Alle 29 tests slaagden.
- 15:50: PR #13 gemerged.
- Op GitHub de ruleset `protect-main` gemaakt: niet verwijderen, alleen via een Pull Request, `build-and-test` moet groen zijn, en geen force push.
- 16:40 (push 16:40): mijn contactadres en de bewaartermijn van de logs (30 dagen) op de juridische pagina's, commit `fcaba23`.
- 16:43: PR #14 gemerged.

*De database-update getest*
- Het gold-bestand opnieuw geëxporteerd, geüpload en de revision herstart. Daarna gaf `/health` `Healthy` en werkten de aanbevelingen.
- 17:13 (push 17:13): de documentatie bijgewerkt met wat te doen als een upload afbreekt, commit `b8b680c`.
- 17:15: PR #15 gemerged.

**Waar liep ik vast**

| Probleem | Oorzaak | Oplossing |
|---|---|---|
| `AuthorizationFailed` bij het registreren van de diensten | Het abonnement "Thomas More - Unit 3 Kempen" was geselecteerd, en daarop heb ik geen rechten | Met `az account list --all` mijn eigen abonnement gevonden en overgeschakeld naar "Azure for Students" |
| `RequestDisallowedByAzure` bij het aanmaken van de opslag | Azure for Students laat maar vijf regio's toe, en West Europe hoort er niet bij | Met `az policy assignment list` de toegelaten regio's gevonden, Germany West Central gekozen en de lege resource group opnieuw aangemaakt |
| `ExpressEnvironmentResourceNotSupported` bij het koppelen van de opslag | De nieuwe CLI maakt standaard een Express-omgeving, en die ondersteunt geen opslag. De modus kan achteraf niet veranderen | De omgeving en twee achtergebleven Log Analytics-workspaces verwijderd, en de omgeving opnieuw aangemaakt met `--environment-mode WorkloadProfiles` |
| `$key` en later `$revision` werden niet herkend | De commando's waren voor PowerShell, maar ik zat in cmd | PowerShell gebruikt, of in cmd een `for /f`-constructie |
| Ik plakte terminaluitvoer terug in de terminal | Commando's en uitvoer door elkaar gekopieerd | Alleen de commando's plakken |
| `AADSTS700213` in de job `deploy` | GitHub zet tegenwoordig vaste ID's in het OIDC-subject (`repo:r1057802@186014311/crosssell-iq@1400585094:ref:refs/heads/main`), en de federated credential verwachtte het oude formaat | De credential bijgewerkt met het exacte subject uit de log, daarna "Re-run failed jobs" |
| Ik kwam in de instellingen van de repository terecht in plaats van bij die van het pakket, met "Change to private" open | Twee verschillende instellingenpagina's | Niets aangeklikt; het pakket stond al publiek |
| Het budget was niet zichtbaar | Het bereik stond op het factureringsaccount, en een filter verborg Azure for Students | Het bereik gewijzigd naar Azure for Students |
| De ruleset gaf "This ruleset does not target any resources" | Er was geen target branch ingesteld | De default branch (`main`) toegevoegd |
| De upload brak af op 9,9% en de live app gaf even fouten | Netwerk-time-out, waardoor er een half bestand op de share stond | Opnieuw volledig geüpload tot 100%, de revision herstart en `/health` gecontroleerd |
| `--overwrite true` bestond niet | Die optie heeft `az storage file upload` niet | De upload zonder die optie opnieuw uitgevoerd; ze vervangt het bestand toch |
| Het eerste gold-bestand was 787 MB | De primary key-indexen namen alleen al 560 MB in | De tabellen kopiëren zonder indexen en gesorteerd op sleutel: 169 MB |

**Technische keuzes**

*De pipeline draait lokaal, alleen gold gaat naar de cloud*
- De pipeline heeft het transactiebestand van 3,5 GB nodig en bouwt een database van 3,1 GB. De API leest alleen een paar kleine gold-tabellen. De pipeline in de cloud draaien zou meer kosten, langer duren en de ruwe Kaggle-data in Azure zetten.
- De export is een apart script en geen nieuwe laag: mijn incrementele pipeline bleef ongewijzigd. Het bestand wordt bij elke run volledig opnieuw gebouwd; het is klein, en zo kan het nooit oude rijen bevatten. Het script is wel idempotent.

*Kleiner en sneller zonder indexen*

| Variant | Grootte | Tijd per aanvraag |
|---|---|---|
| Met primary keys | 787 MB | 11,5 ms |
| Zonder keys, ongesorteerd | 228 MB | 17,1 ms |
| Zonder keys, gesorteerd op sleutel | 169 MB | 4,5 ms |

- DuckDB bewaart per blok rijen de kleinste en grootste waarde. Staan de klanten op volgorde, dan slaat het blokken over bij het opzoeken.
- De indexen weglaten is veilig, omdat dit bestand alleen gelezen wordt. In de grote database blijven de primary keys staan.

*Azure Container Apps*
- Het Consumption-profiel: ik betaal alleen voor de tijd dat de app draait.
- `minReplicas: 0`: zonder bezoekers gaat de app uit en kost ze niets. Het nadeel is een cold start van een paar seconden. Voor de examendemo zet ik het minimum tijdelijk op 1.
- `maxReplicas: 1`: begrenst de kosten, ook bij veel verkeer.
- De readiness probe op `/health` stuurt pas verkeer naar een nieuwe versie als die de database kan lezen.
- Azure Files, alleen-lezen gekoppeld: de database zit niet in het image, en de API kan ze niet wijzigen. DuckDB lezen vanaf een netwerkschijf bleek geen probleem.

*Configuratie in code*
- `deploy/containerapp.template.yaml` beschrijft de app (infrastructure as code). Het abonnements-ID staat er niet in: een plaatshouder wordt pas bij het aanmaken ingevuld, in een tijdelijk bestand buiten de repository.

*GHCR in plaats van Azure Container Registry*
- GHCR is gratis en werkt meteen met GitHub Actions; ACR kost ongeveer $5 per maand van mijn krediet.
- Het pakket staat publiek, zodat Azure het zonder wachtwoord kan ophalen. Het image bevat alleen de app-code, die al publiek op GitHub staat, en geen data of secrets.

*CI/CD in drie jobs*

| Keuze | Waarom |
|---|---|
| Testen vóór publiceren vóór deployen (`needs`) | Een kapotte versie komt nooit live |
| Alleen `main` deployt | Feature-branches kunnen experimenteren zonder de live app te raken |
| De commit-SHA als tag | Ik weet altijd welke code live staat, en kan met één commando terug naar een vorige versie |
| OIDC in plaats van een wachtwoord | Er staat geen geheim in GitHub dat kan uitlekken of verlopen |
| Rechten alleen op `rg-crossselliq` | Ook als er iets misgaat, kan de workflow niets buiten mijn project raken |
| Health check na de deploy | Ik weet dat de app echt werkt, niet alleen dat het commando slaagde |
| `concurrency: production` | Twee snelle merges deployen na elkaar, niet tegelijk |
| Standaard alleen leesrechten | Alleen `publish-image` mag packages schrijven, alleen `deploy` mag een OIDC-bewijs vragen |

*Een managed identity in plaats van een app registration*
- Een app registration wordt aangemaakt in de directory van Thomas More, en studenten mogen daar waarschijnlijk geen apps registreren. Een managed identity staat in mijn eigen resource group.

*Kostenbeheersing*
- Het gratis tegoed van Container Apps (180.000 vCPU-seconden, 360.000 GiB-seconden en 2 miljoen requests per maand) dekt met 0,5 vCPU en 1 GiB ongeveer 100 actieve uren per maand.
- Het budget waarschuwt per e-mail, maar stopt niets. De harde grens is mijn studentenkrediet.
- Het share-quotum van 1 GB en de bewaartermijn van 30 dagen voor de logs beperken de opslag.

*HSTS rechtstreeks in de middleware*
- `app.UseHsts()` stuurt de header alleen mee als de app zelf een HTTPS-verzoek ziet. Azure handelt TLS af en stuurt het verzoek als HTTP door naar de container, dus de app zet de header zelf, alleen buiten Development.

*Juridische pagina's*
- Ze beschrijven wat de app echt doet: geen cookies, geen accounts, geen tracking, ingevoerde ID's worden niet bewaard. Bovenaan staat dat de tekst niet door een jurist is nagekeken en geen naleving van de GDPR claimt.

*`main` beschermen*
- De ruleset dwingt af dat alles via een Pull Request met een groene `build-and-test` gaat. Vanaf nu deployt elke merge naar `main`, dus `main` moet altijd werken.

### Sessie 11: 20 november 2026, voormiddag

**Gepland**
De juridische pagina's afwerken.

**Gedaan**
- Zes keuzes gemaakt voor de open velden, en die in de pagina's gezet:
  - Privacy Policy: gerechtvaardigd belang als rechtsgrond (art. 6.1.f GDPR), de vijf privacyrechten met wat ze in de praktijk betekenen, klachten bij de Belgische Gegevensbeschermingsautoriteit, en dat de data in de EU verwerkt wordt (Germany West Central), met een link naar het privacybeleid van Microsoft.
  - Terms and Conditions: een aansprakelijkheidstekst (gratis demo, eigen risico, "to the extent permitted by law") en Belgisch recht.
- De README aangepast. Nergens staat nog "To be completed".
- 12:14 (push 12:14): commit `44732bf`. Beide externe links gecontroleerd, en de 29 tests slaagden.
- 12:16: PR #16 gemerged. De nieuwe teksten stonden daarna live.

**Technische keuzes**
- Ik claim alleen wat ik kan waarmaken: elke zin over Microsoft verwijst naar hun eigen privacybeleid, en ik beweer niets over hun interne verwerking.
- Een rechtbank noem ik niet: daarvoor is mijn woonplaats nodig, en voor een demo is Belgisch recht genoeg.

### Afronding Milestone 3

**Resultaat tegenover de criteria**

| Criterium | Hoe ik het oploste |
|---|---|
| Publieke URL werkt | Azure Container Apps, met HTTPS en `/health` |
| Push naar `main` deployt automatisch | Drie jobs in GitHub Actions: `build-and-test`, `publish-image`, `deploy` |
| Deploymentarchitectuur uitleggen | `docs/deployment.md`, met schema, onderdelen, CI/CD, OIDC en rollback. *Nog te oefenen.* |
| Kostenbeheersing uitleggen | Schalen naar 0, gratis tegoed, budget met waarschuwingen, gedocumenteerd in `docs/deployment.md`. *Nog te oefenen.* |

**Planning tegenover werkelijkheid**
- Gepland: klaar voor de deadline van 4 december.
- Werkelijk: het bouwen gebeurde op 19 november, en de juridische pagina's waren af op 20 november. Dat is 14 dagen voor de deadline.

**Bewijs voor dit logboek**
- *Zelf toe te voegen:* screenshots van de groene run met drie jobs in Actions, het budget in Azure, de live site en de juridische pagina's.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

**Reflectie Milestone 3**
*Zelf in te vullen: wat ging goed, wat niet, wat leerde ik, wat zou ik anders doen.*

## Milestone 4: personalisatie en AI-agent

**Criteria uit de opdracht:** de aanbevelingen zijn aantoonbaar gepersonaliseerd, de agent verfijnt aanbevelingen op basis van gebruikersinput, ik kan baseline en gepersonaliseerd naast elkaar tonen, en het portfolio is grotendeels up-to-date.

### Sessie 12: 20 november 2026, avond

**Gepland**
De baseline concreter maken: per aanbevolen categorie ook producten tonen, met zo weinig mogelijk wijzigingen.

**Gedaan**
- De productniveaus in `silver.articles` verkend: 105.542 artikelen (`article_id`, één kleur), 47.224 producten (`product_code`), 131 producttypes en 19 productgroepen. De transacties lopen van 20 september 2018 tot 22 september 2020.
- Een nieuwe gold-tabel `gold.category_top_products` toegevoegd in `silver_to_gold.py` en `03_gold.ipynb`: per categorie de 5 producten met de meeste unieke kopers in de laatste 28 dagen van de data. Resultaat: 70 rijen verdeeld over 16 categorieën.
- Twee extra kwaliteitschecks in `check_quality.py` en in het notebook: elk product hoort bij een aanbeveelbare categorie, en scores en ranks zijn geldig. Alle 12 gold-checks slaagden, en een tweede run gaf "Gold is already up to date".
- De nieuwe tabel toegevoegd aan de controle van `export_gold.py`. Het gold-bestand werd 170,9 MB.
- In de API een methode `GetTopProductsAsync` in de repository, en in de service een tweede stap: elke aanbevolen categorie krijgt een lijst `products`.
- Op de webpagina onder elke categorie een uitklapbare lijst "5 top products".
- Twee nieuwe tests: producten horen bij hun categorie en zijn gesorteerd op rank, en een categorie zonder recente aankopen krijgt een lege lijst. Alle 31 tests slaagden.
- De README aangevuld met de nieuwe vorm van het antwoord en de sectie "Top products per category", en de projectregels in `CLAUDE.md` en `AGENTS.md` bijgewerkt.
- De API lokaal op de echte database getest, en de pagina in de browser.

| Tijd | Wat | Commit of PR |
|---|---|---|
| 23:48 (push 23:51) | Top products per aanbevolen categorie, op `feature/top-products` | `71fdc2d` |
| 23:55 | Merge naar `main` | PR #17 |

- Het nieuwe gold-bestand moest vóór de merge naar Azure, omdat de nieuwe API de tabel zoekt. Op 21 november toonde de live site de producten per categorie.

**Waar liep ik vast**
- 96 productcodes komen in meer dan één categorie voor. Daarom is de sleutel `(category, product_code)` en niet alleen `product_code`.
- 2.176 productcodes hebben licht verschillende namen, zoals "Strap top" en "Strap top (1)". Ik neem de eerste naam alfabetisch, zodat het resultaat telkens hetzelfde is.
- De categorieën `Furniture` en `Interior textile` hebben geen aankopen in de laatste 28 dagen. Hun productlijst is leeg, en de pagina toont dan een zin in plaats van een lijst.

**Technische keuzes**

*Twee stappen: eerst de categorie, dan de producten*
- Het projectdoel blijft cross-sell naar een nieuwe categorie. De producten maken de aanbeveling concreter.
- Is de categorie nieuw voor de klant, dan kocht de klant er nog geen enkel product in. Ik heb dus geen tabel per klant en product nodig, en de cloud-database blijft klein.

*Een product is een `product_code`*
- Met `article_id` zou ik dezelfde trui in vijf kleuren aanbevelen.

*Alleen de laatste 28 dagen*
- Mode is seizoensgebonden. Een product dat in 2018 populair was, wordt misschien niet meer verkocht.

*De productscore is relatief binnen de categorie*
- Het aantal kopers gedeeld door het aantal kopers van het populairste product in die categorie. Net als de categoriescore is het populariteit, geen kans op aankoop.

### Sessie 13: 21 november 2026

**Gepland**
Milestone 4 plannen en het logboek bijwerken.

**Gedaan**
- Vastgelegd in `CLAUDE.md` en `AGENTS.md` dat de aanbeveling twee niveaus heeft (categorie en product binnen die categorie), dat in Milestone 4 beide gepersonaliseerd worden, en dat elk niveau vergeleken wordt met zijn populariteitsbaseline. De methode voor de productpersonalisatie kies ik na verkenning.
- Uitgezocht hoe ik het model kan testen zonder aparte testdata: met een chronologische split op referentiedata. Features alleen van vóór de referentiedatum, het target uit de 30 dagen erna, het model leren op een vroegere referentiedatum en testen op de laatste 30 dagen van de data, met precision@k en recall@k tegenover de baseline.
- Bekeken hoe de AI-agent nuttig wordt in plaats van een losse chatbot: een klein aantal functies op mijn eigen API (`GetCustomerRecommendations`, `FilterRecommendations`, `ExplainRecommendation`), die alleen echte data teruggeven.
- Een objectieve inschatting gemaakt van de risico's van productpersonalisatie.
- Dit logboek per milestone bijgewerkt.

**Technische keuzes**

*De kern eerst*
- Het categoriemodel en de agent zijn de criteria van Milestone 4. De productpersonalisatie is een uitbreiding die ik eerlijk evalueer, ook als ze de baseline niet verslaat.

*Risico's die ik vooraf noteer*
- Een eerste aankoop in een nieuwe categorie binnen 30 dagen komt weinig voor, dus de data is sterk onevenwichtig.
- Het exacte product raden is nog moeilijker, en populariteit is een sterke baseline.
- `product_group_name` heeft maar 18 aanbeveelbare groepen, en een paar ervan heeft bijna iedereen al.
- De "top producten van de laatste 28 dagen" moeten per referentiedatum berekend worden, anders lekt er informatie uit de toekomst.

**Volgende stap**
- `git switch main`, `git pull` en `git switch -c feature/milestone-4`.
- In een notebook verkennen hoeveel klanten in een periode van 30 dagen echt een nieuwe categorie kopen.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

### Sessie 14: 29 november 2026

**Gepland**
Milestone 3 nakijken tegenover de criteria, en controleren of alles van de vorige sessies gepusht is.

**Gedaan**
- De criteria van Milestone 3 overlopen: de publieke URL, de automatische deploy bij een push naar `main` en de uitleg van de architectuur.
- De outputs van `03_gold.ipynb` met de nieuwe tabel `gold.category_top_products` opgeslagen en gecommit.
- Nagekeken of `API_TABLES` in `export_gold.py` nog klopte met de tabellen die de API leest, en uitgezocht waarom het exportbestand zonder primary keys en gesorteerd op de sleutel zoveel kleiner en sneller is.
- De onderdelen van de deployment opnieuw doorgenomen: GHCR, OIDC met een federated credential, de managed identity en de Azure Files-share die als `/data` in de container hangt.

| Tijd | Wat | Commit of PR |
|---|---|---|
| 17:21 | Notebook-outputs met top products | `d4c5a50` |

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

### Sessie 15: 4 en 5 december 2026

**Gepland**
Milestone 4 bouwen: een gepersonaliseerd model met technieken uit de AI-cursus, de vergelijking met de baseline en de AI-agent.

**Gedaan**
- Op 4 december gekozen welke cursustechnieken ik gebruik: logistische regressie (hoofdstuk 07), een beslisboom (hoofdstuk 06) en "samen gekocht" als feature (hoofdstuk 08). Bewust geen neuraal netwerk (zie Technische keuzes).
- Op 5 december de eerste volledige versie gebouwd, nog voor de cross-sell-vraag (eerste aankoop in een nieuwe productgroep binnen 30 dagen):
  - een nieuwe map `ml/` met training, evaluatie en scoring, los van `pipeline/`;
  - gold-tabellen voor de targets, de trainingsdata en de aanbevelingen per klant;
  - in de API een parameter `mode=personalized` naast de baseline, en `GET /api/model-evaluation`;
  - op de webpagina een keuze tussen model en baseline, en een tabel met de testresultaten;
  - een AI-assistent met functies op mijn eigen data.
- Testresultaat van die eerste versie, op 46.035 klanten in de laatste 30 dagen van de data:

| Maat | Baseline | Model |
|---|---|---|
| Productgroepen, precision@1 | 0,5438 | 0,5531 |
| Productgroepen, recall@3 | 0,8307 | 0,8318 |
| Productgroepen, recall@5 | 0,9546 | 0,9557 |

- De assistent eerst gebouwd voor een betaalde LLM-API. Omdat die vooraf gekocht tegoed vraagt, overgestapt op de gratis versie van de Google Gemini API (REST `generateContent` met function calling).
- De sleutel `GEMINI_API_KEY` komt uit een omgevingsvariabele of uit een lokaal `.env`-bestand dat in `.gitignore` staat. `.env.example` bevat alleen de naam.

**Waar liep ik vast**
- De eerste modelversies verloren van de baseline. Pas na drie aanpassingen won het model: trainen op de echte vraag ("welke groep, gegeven dat de klant iets nieuws koopt"), de seizoensgevoelige trendfeatures weglaten, en een seizoensfeature toevoegen (wat klanten een jaar eerder in dezelfde periode nieuw kochten).
- Ook daarna bleef de winst klein. Met ongeveer 14 kandidaatgroepen per klant bevat een top 5 bijna altijd de juiste, ook bij de baseline (95,5%).
- Ik had nog geen API-sleutel, dus de assistent kon ik die dag niet echt testen.

**Technische keuzes**

*Geen neuraal netwerk*
- De data is een tabel met kenmerken per klant en item. Daarop zijn bomen en lineaire modellen even goed of beter, veel sneller, en ze draaien op mijn laptop.
- De aanbevelingen moeten uitlegbaar zijn.

*De agent krijgt alleen functies op mijn eigen API*
- De agent mag geen scores of redenen verzinnen. Hij kan alleen gebruiken wat de functies teruggeven.

*Gratis Gemini-versie*
- Geen kosten en geen creditcard. Een Google AI Studio-project zonder betaalgegevens kan geen kosten maken: boven het gratis quotum weigert Gemini de vraag.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

### Sessie 16: 10 december 2026

**Gepland**
Milestone 4 lokaal testen en beoordelen of het resultaat goed genoeg is.

**Gedaan**
- Vastgesteld dat de winst van het model op productgroepen te klein was om personalisatie overtuigend te tonen. De oorzaak was de vraag zelf: populariteit rangschikte bijna elke nieuwe aankoop al juist.
- **Van productgroep naar producttype.** Het producttype (`product_type_name`, bijvoorbeeld Sneakers of Hoodie) wordt de categorie:
  - dubbele namen samengevoegd, bijvoorbeeld "Earrings" in "Earring";
  - alleen types met minstens 5.000 kopers zijn aanbeveelbaar: 73 types;
  - een nieuwe gold-tabel `gold.article_categories` koppelt elk artikel aan zijn type;
  - de hele medallion-pipeline opnieuw gecontroleerd: 16 bronze-, 17 silver- en 13 gold-controles slaagden.
- Resultaat op producttypes, nog voor de cross-sell-vraag (64.024 klanten): precision@1 0,2269 tegenover 0,2314 en recall@5 0,4150 tegenover 0,4509. In de top 5 was de winst nu 3,6 procentpunt in plaats van 0,1.
- **Een nieuwe vraag.** Ik heb de cross-sell-vraag vervangen door de vraag van de Kaggle-wedstrijd: welke producttypes en welke producten koopt een klant de komende 7 dagen?
  - twee niveaus: de top 5 producttypes en de top 12 producten (`product_code`, alle kleuren van één item);
  - herhaalaankopen tellen mee: een type of product dat de klant al kocht, mag opnieuw aanbevolen worden;
  - de baseline wordt wat de meeste klanten kochten in de laatste 7 dagen. In gold kwamen de kolom `recent_buyers` en de tabel `gold.top_products` (de 12 populairste producten) erbij.
- **Kandidaten voor producten.** Alle 47.000 producten voor elke klant scoren is te zwaar. Elke klant krijgt eerst ongeveer 77 kandidaten: zijn aankopen van de laatste 16 weken, de 50 populairste producten van de week, de 30 populairste in zijn leeftijdsgroep, en de 10 populairste in elk van zijn 3 favoriete types.
- **Features per niveau**, alleen met data van vóór de referentiedatum:
  - producttypes: hoe vaak en hoe recent de klant het type kocht, de populariteit en trend van de laatste week, het aandeel in dezelfde week een jaar eerder, "samen gekocht" en het profiel van de klant (afdelingen, leeftijd, prijsniveau);
  - producten: hoe vaak en hoe recent de klant het product kocht, de populariteit (ook in de leeftijdsgroep), hoe nieuw het product is, en hoe vaak de klant het type van het product koopt.
- **Gradient boosting toegevoegd** (`HistGradientBoostingClassifier`) naast logistische regressie, de beslisboom en hun ensemble.
- **Walk-forward cross-validation** in plaats van één trainweek:
  - 4 folds, elk getraind op 8 weken en gevalideerd op de week erna (19/08, 26/08, 02/09 en 09/09/2020);
  - het model met de hoogste gemiddelde MAP@k wint: MAP@5 voor types, MAP@12 voor producten;
  - het eindmodel traint op de 8 weken van 22/07 tot 09/09;
  - de testweek van 16/09 dient alleen om te rapporteren.
- De run duurde enkele uren. Gradient boosting won op beide niveaus. Resultaat op de testweek (31.485 klanten):

| Maat | Baseline | Model (gradient boosting) | Winst (95%-bootstrapinterval) |
|---|---|---|---|
| Producttypes, precision@1 | 0,2940 | 0,3349 | +0,041 (+0,036 tot +0,045) |
| Producttypes, recall@5 | 0,4620 | 0,5092 | +0,047 (+0,044 tot +0,050) |
| Producttypes, MAP@5 | 0,3010 | 0,3362 | +0,035 (+0,033 tot +0,038) |
| Producten, recall@12 | 0,0577 | 0,1141 | +0,056 (+0,054 tot +0,059) |
| Producten, MAP@12 | 0,0181 | 0,0550 | +0,037 (+0,035 tot +0,039) |

- Alle 1.360.868 klanten gescoord: 5 types en 12 producten per klant, met een score en een reden. Alle 9 modelcontroles slaagden.
- De pipeline opnieuw gedraaid: 14 gold-controles slaagden. Een tweede run van de pipeline en van `ml/run_ml.py` veranderde niets.
- De export voor Azure is 667 MB, onder het quotum van 1 GB. De API en de webpagina getest op dat bestand. 59 C#-tests slaagden.

**Waar liep ik vast**
- Met maar twee trainweken verloor het model op producttypes nog van de baseline (MAP@5 0,2986 tegenover 0,3010). Dat leidde tot de walk-forward validatie en gradient boosting.
- Gradient boosting leerde met één trainweek te veel ruis. Ik heb het model sterker begrensd: maximaal 15 bladeren per boom, minstens 2.000 rijen per blad en 150 bomen.
- De eerste walk-forward-run crashte bij het wegschrijven met een `ConversionException`. Pandas-categorieën worden in DuckDB een `ENUM` met alleen de waarden van de eerste week. Al het trainwerk was verloren, omdat het model pas na de tabellen werd opgeslagen. Nu worden die kolommen als `VARCHAR` weggeschreven, en het model wordt eerst opgeslagen.
- De pc begon te swappen (10 tot 12 GB geheugen), vooral door de cache van DuckDB. Met `SET memory_limit = '3GB'` en een steekproef van 1/8 van de klanten in de train- en validatieweken bleef het rond 5 GB, en duurde een fold ongeveer 3 minuten in plaats van 10.
- De ruwe uitkomsten van gradient boosting (0,003 tot 0,88) waren moeilijk uit te leggen op de pagina. De score in de app is nu een percentiel.

**Technische keuzes**

*De vraag van Kaggle in plaats van cross-sell*
- Bij cross-sell kon een model weinig toevoegen aan populariteit. Bij "wat koopt de klant de komende 7 dagen" zijn de eigen geschiedenis en herhaalaankopen sterke persoonlijke signalen.
- 7 dagen en een top 12 komen uit de H&M-wedstrijd. Daardoor is MAP@12 een bekende maat.

*Walk-forward in plaats van gewone K-fold*
- K-fold mengt de weken willekeurig. Het model zou dan trainen op weken na de week die het voorspelt, en dat is informatie uit de toekomst.
- De testweek gebruik ik nooit om te kiezen. Anders zou het eindcijfer te optimistisch zijn.

*Bootstrap*
- De testklanten 1.000 keer opnieuw trekken, met teruglegging, laat zien of de winst toeval kan zijn. Alle intervallen liggen ruim boven nul.

*Een steekproef op het gehashte klant-ID*
- Het eerste teken van de hash bepaalt of een klant in de steekproef zit. Dat is willekeurig, maar bij elke run hetzelfde.

*De score is een percentiel*
- 0,98 betekent dat het model dit item hoger zet dan 98% van de kandidaten. Het is een rangschikkingsscore, geen kans op aankoop. De rangschikking zelf gebruikt nog altijd de ruwe uitkomst van het model.

*Redenen*
- De reden is de feature die bij de logistische regressie het meest bijdraagt, vergeleken met de andere kandidaten van dezelfde klant. Het is een benadering van waarom gradient boosting het item hoog zet.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

### Sessie 17: 11 december 2026

**Gepland**
Het werk committen en live zetten.

**Gedaan**
- Het werk opgesplitst in twee branches:
  - `feature/next-purchase-baseline`: alleen de nieuwe baseline (populairste types en producten van de laatste 7 dagen) in de pipeline, de API, de webpagina, de tests en de README;
  - `feature/milestone-4`: daarbovenop het model, de gepersonaliseerde modus, de assistent en Docker.
- Elke branch apart getest: 31 tests op de baseline-branch, 59 op de Milestone 4-branch. De baseline-API ook getest op een proefexport van 191 MB.
- Het nieuwe gold-bestand (667 MB) naar Azure Files geüpload en de revisie herstart, nog vóór de eerste merge.
- De Gemini-sleutel als secret `gemini-api-key` in de Container App gezet en via `GEMINI_API_KEY=secretref:gemini-api-key` aan de app gekoppeld. De sleutel staat niet in Git, niet in de image en niet als tekst in de configuratie.
- Na de merge van PR #20 gaf de live assistent een `502`. In de logboeken van Azure stond dat Google `gemini-2.5-flash` niet meer aanbiedt aan nieuwe API-sleutels. Met mijn sleutel getest dat `gemini-3.5-flash-lite` werkt en function calling ondersteunt.
- In Azure `Agent__Model=gemini-3.5-flash-lite` gezet, zodat de assistent meteen werkte, en daarna hetzelfde model als standaard in de code gezet.
- Live gecontroleerd: `/health`, de gepersonaliseerde modus en de baseline (andere lijsten), de tabel met testresultaten (125 rijen), de foutcodes `400` en `404`, de juridische pagina's, en een vraag aan de assistent die de echte score en reden teruggaf.

| Tijd | Wat | Commit of PR |
|---|---|---|
| 13:31 | Baseline op aankopen van de laatste 7 dagen | `ce9eda7` |
| 13:31 | 7-dagenbaseline in de API en op de webpagina | `4813b24` |
| 13:32 | Model voor producttypes en producten met walk-forward validatie | `7cc5786` |
| 13:32 | Gepersonaliseerde modus en Gemini-assistent | `1488a04` |
| 13:32 | Documentatie van model, testresultaten en assistent | `7f4496b` |
| 13:59 | Merge van de baseline naar `main` | PR #19 |
| 14:03 | Merge van Milestone 4 naar `main` | PR #20 |
| 14:20 | `gemini-3.5-flash-lite` als standaardmodel | `4584b78`, PR #21 (14:22) |
| 14:24 | Het nieuwe standaardmodel in de README | `1074667`, PR #22 (14:31) |

**Waar liep ik vast**
- Al het werk van Milestone 4 stond tot 11 december niet in Git. Het splitsen in twee branches vroeg daardoor een aparte baselineversie van bestanden waarin beide soorten wijzigingen door elkaar stonden.
- De eerste poging om de secret te zetten mislukte: de sleutel werd niet geplakt in de verborgen prompt van `Read-Host`, waardoor de waarde leeg was.

**Technische keuzes**

*Twee PR's in plaats van één*
- Elke merge naar `main` gaat meteen live. Met de baseline eerst kon ik die stap apart controleren voordat het model en de assistent volgden.

*Eerst de database, dan de code*
- De nieuwe code leest tabellen die in de oude clouddatabase niet bestonden. De oude code negeert extra tabellen, dus eerst uploaden en dan mergen werkt in beide richtingen.

*Het model van de assistent is een instelling*
- Omdat het model uit `Agent__Model` komt, kon ik het live vervangen zonder nieuwe deploy.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

### Sessie 18: 13 december 2026

**Gepland**
Milestone 4 afronden in de documentatie.

**Gedaan**
- Dit logboek aangevuld voor Milestone 4.
- In `docs/deployment.md` beschreven dat `Agent__Model` in Azure staat, en waarom.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

### Afronding Milestone 4

**Resultaat tegenover de criteria**

| Criterium | Hoe ik het oploste |
|---|---|
| Aanbevelingen zijn aantoonbaar gepersonaliseerd | Een model per niveau (gradient boosting), gekozen met walk-forward validatie. Op een aparte testweek beter dan de baseline op elke maat, met een 95%-bootstrapinterval boven nul. Live krijgt elke klant een eigen lijst. |
| De agent verfijnt aanbevelingen op basis van gebruikersinput | Een Gemini-assistent met vier functies op mijn eigen data: `get_customer_recommendations`, `filter_recommendations`, `explain_recommendation` en `get_model_evaluation`. Hij verzint geen scores en zegt het wanneer data ontbreekt. |
| Baseline en gepersonaliseerd tonen | Een keuze tussen "Personalized model" en "Baseline" op de webpagina, en de tabel "Model versus baseline" met de testresultaten. |
| Portfolio is grotendeels up-to-date | Dit logboek, de README (vraag, model, resultaten en beperkingen) en `docs/deployment.md`. |

**Planning tegenover werkelijkheid**
- Gepland: klaar voor de deadline van 18 december.
- Werkelijk: live op 11 december, 7 dagen voor de deadline. De onderzoeksvraag veranderde onderweg twee keer: van productgroep naar producttype, en daarna van cross-sell naar de aankopen van de komende 7 dagen.

**Beperkingen die ik zelf noem**
- Bij ongeveer 95% van de klanten is de reden bij producttypes "Customers who buy the same product types often buy this one".
- Bij meer dan 90% van de klanten staat Sweater of Trousers op plaats 1, omdat die het meest gekocht werden in de laatste weken van de data.
- Ongeveer 22% van de gekochte producten zat in de testweek bij de kandidaten. Dat is het plafond voor de recall bij producten.
- Het model is getraind op één momentopname. Bij nieuwe data moeten de pipeline en `ml/run_ml.py` opnieuw draaien.

**Bewijs voor dit logboek**
- *Zelf toe te voegen:* screenshots van de live site in beide modi, de tabel "Model versus baseline", een antwoord van de assistent met "Functions used", en de groene runs in Actions.

**Tijd:** *Zelf in te vullen: gepland ... uur, werkelijk ... uur.*

**Reflectie Milestone 4**
*Zelf in te vullen: wat ging goed, wat niet, wat leerde ik, wat zou ik anders doen.*

## Leerpaden en certificaten

Op 15/11/2026, als voorbereiding op Milestone 3, heb ik op Microsoft Learn de modules van de leerroute AZ-900 (Microsoft Azure Fundamentals) en een reeks begeleide Azure-projecten voltooid. Alle modules hebben de status "Geslaagd voor module-evaluatie". Het AZ-900-examen zelf heb ik niet afgelegd.

| Leerpad | Onderdelen | Voltooid |
|---|---|---|
| AZ-900, cloudconcepten | Cloud-computing beschrijven; De voordelen van het gebruik van cloudservices beschrijven; Cloudservicetypen beschrijven | 15/11/2026 |
| AZ-900, architectuur en services | De belangrijkste architectuuronderdelen van Azure beschrijven; Azure Compute-services beschrijven; Azure-netwerkservices beschrijven; Azure Storage-services beschrijven; Azure-identiteit, -toegang en -beveiliging beschrijven | 15/11/2026 |
| AZ-900, beheer en governance | Kostenbeheer in Azure beschrijven; Functies en hulpprogramma's in Azure beschrijven voor governance en naleving; Functies en hulpprogramma's beschrijven voor het beheren en implementeren van Azure-resources; Bewakingshulpprogramma's in Azure beschrijven | 15/11/2026 |
| Begeleide Azure-projecten | Een statische website implementeren met Azure Blob Storage; Azure-resources beheren met Cloud Shell en de Azure CLI; Azure bewaken met waarschuwingen voor servicestatus en activiteitenlogboek; Kostenbeveiligingsrails instellen in Azure; Bestanden veilig delen; Nieuwe werknemer-toegang configureren (Entra ID en RBAC); Een eenvoudig website-eindpunt bouwen met Azure Functions; Resources organiseren en beveiligen met tags en vergrendelingen | 15/11/2026 |
| Overig | Aan de slag met Microsoft Copilot | 15/11/2026 |

**Bewijs**

![Badges van de begeleide Azure-projecten](images/ms-learn-badges-1.png)

![Badges van de begeleide projecten, Microsoft Copilot en de AZ-900-modules over architectuur, services en bewaking](images/ms-learn-badges-2.png)

![Badges van de AZ-900-modules over cloudconcepten en beheer](images/ms-learn-badges-3.png)

Wat ik onderweg leerde, per milestone (de details staan in de sessies):

| Milestone | Onderwerpen |
|---|---|
| 1 | Medallion-architectuur, incrementeel en idempotent laden, `MERGE` (SCD1), DuckDB, ASP.NET Core met lagen, health checks, tests met een nep-repository, XSS en Content Security Policy |
| 2 | Docker en multi-stage builds, `.dockerignore` als allowlist, containers zonder `root`, Docker Compose met `depends_on` en bind mounts, GitHub Actions, GitHub flow |
| 3 | Azure Container Apps, Azure Files, regio- en abonnementsbeperkingen, managed identities en OIDC, GHCR, CI/CD in drie jobs, kostenbeheer met budgetten, HSTS achter een proxy, rulesets op GitHub |
| 4 | Aanbevelingen op twee niveaus, productniveaus in de H&M-data, kandidaten genereren en rangschikken, logistische regressie, beslisbomen en gradient boosting, walk-forward cross-validation, precision@k, recall@k en MAP@k, bootstrap, function calling met de Gemini API, secrets in Azure Container Apps |
