# FHIR preutfylling — .NET/C# testapp

[MIT-lisens](LICENSE) · [Tredjepartsmerknader](THIRD-PARTY-NOTICES.md) · [Lisensgjennomgang](docs/LICENSE_REVIEW.md) · [Sikkerhet og privat rapportering](SECURITY.md) · [Bidra](CONTRIBUTING.md)

En lokal fullstack-app som tar **FHIR R4 Questionnaire (Q)** som JSON, henter **Patient fra en sentral kilde og relevante ressurser fra ett eller flere FHIR-endepunkter**, evaluerer uttrykkene i Q og lager en **QuestionnaireResponse (QR)**. Bygger videre på den vedlagte arkitekturbeskrivelsen og C#-demokoden.

Backend er ASP.NET Core / C# på **.NET 9**, med **Firely Hl7.Fhir.R4 6.6.0**. Frontend er HTML, CSS og JavaScript som serveres av samme app. Du trenger ikke Node, npm, database eller en ekstern FHIR-server for å prøve demoen.

## Start i Visual Studio Code

1. Installer [.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0) versjon **9.0.300 eller nyere i 9.0-serien** og eventuelt [Visual Studio Code](https://code.visualstudio.com/) med den anbefalte **C# Dev Kit**-utvidelsen. Dev Kit har [egne bruksvilkår](https://code.visualstudio.com/docs/csharp/cs-dev-kit-faq); terminalalternativet nedenfor trenger ikke utvidelsen.
2. Pakk ut prosjektet og åpne **FhirPreutfylling.code-workspace**, eller åpne prosjektmappen med `code .`.
3. Trykk **F5** og velg **FHIR preutfylling · web**. Prosjektet bygges og nettleseren åpnes på **http://127.0.0.1:5077**. Første bygg trenger tilgang til NuGet.
4. Behold kilden **Lokal demo** og Patient-ID **demo-patient**. Klikk **Hent data og preutfyll**.
5. Se forhåndsvisningen, QR JSON og merknader. **Last ned QR** gir en ren FHIR QuestionnaireResponse. **QR + merknader** gir en FHIR Parameters-konvolutt.

Terminalalternativ fra prosjektroten:

```sh
dotnet restore
dotnet build --no-restore
dotnet run --project src/GenericPopulation
```

Stopp med Ctrl+C. VS Code har også en `self-test`-task og en egen feilsøkingskonfigurasjon for selvtestene. Sett gjerne et breakpoint i `PopulationEngine.CreateAsync` eller `HttpFhirDataSource.ReadPatientAsync`.

Start webappen fra en vanlig terminal med nettverkstilgang når eksterne FHIR-kilder er konfigurert. En bakgrunnsprosess arver proxyinnstillinger fra miljøet som starter den. Appen stopper nå med en konkret forklaring hvis den oppdager en lokal sperreproxy på port 9 for en ekstern kilde. Start da fra en vanlig terminal eller en godkjent prosess med nettverkstilgang. Appen endrer ikke proxyinnstillinger eller sertifikatkontroll. Selvtester og rene lokale testmiljøer kan fortsatt kjøres uten ekstern tilgang.

**Test tilkobling** ved hver kilde på framsiden og under **Konfigurasjon → Kilder** viser et statuslys med tekst og tidspunkt. Kontrollen gjør én anonym GET til `metadata` under lagret FHIR-base, med fem sekunders tidsfrist, uten pasientoppslag, token eller omdirigeringer. Den leser maksimalt 256 KiB servermetadata. Grønt betyr at serveren svarer med et `CapabilityStatement` for FHIR R4 (4.0.1); gult betyr for eksempel krav om tilgang, manglende metadata (404/405) eller uventet innhold; rødt betyr nettverksfeil, tidsavbrudd eller serverfeil. Grått betyr at kilden ikke er sjekket eller at resultatet er over ett minutt gammelt. Kontrollen bekrefter ikke tilgang til pasientdata. Den kjører bare når du trykker på knappen; ulagrede kildeendringer må lagres først.

## Prøv hele flyten

### Se FHIR-kallene

Kryss av **Registrer FHIR-kall** før preutfylling. Etter kjøringen åpner
**Vis FHIR-kall** en dialog med hvert utgående kall: kilde, metode, URL,
forespørselsheadere og kropp, responsheadere og kropp, HTTP-status og tidsbruk.
Dialogen er også tilgjengelig når en kilde feiler. Neste sider vises som egne
kall, slik at du kan kontrollere antall Observation-søk.

Detaljene finnes bare i minnet for denne kjøringen og fjernes ved endret input,
ny kjøring, omlasting eller **Fjern kall-detaljer**. Authorization, cookies og
kjente tilgangshemmeligheter maskeres; testpersonens data er synlige i innholdet.
Store kropper avkortes med tydelig merking. QR-nedlastingene inneholder ikke
kall-detaljer. [API, grenser og virkemåte](docs/CALL_INSPECTOR.md).

### Preutfyll et skjema

Nettleseren laster svangerskapseksemplet som standard. Du kan bytte til personopplysninger, lime inn en egen Q eller laste opp en `.json`-fil. **Egen Q må følge støtteprofilen nedenfor**, inkludert uttrykk som beskriver databehovet; motoren utleder ikke datakoblinger fra spørsmålets tekst.

Velg **Eget skjema** for å arbeide med egen JSON, eller trykk **Last opp JSON** direkte. Opplasting og redigering virker også mens serverkonfigurasjonen lastes eller hvis lastingen feiler; preutfylling krever at konfigurasjonen er tilgjengelig. Et eget skjema beholdes ved profilbytte.

[Kartlegging før første konsultasjon med Gravid-preutfylling](questionnaires/README.md) ligger som egen testfil i `questionnaires/`. Den bevarer originalens 220 elementer og metadata, med tre dokumenterte flervalgsrettelser. Last opp filen i appen; se skjemadokumentasjonen for regler, opprinnelse og begrensninger.

Skriv testpersonens **Patient-ID** eller **fødselsnummer / identifikator** direkte i feltet på forsiden, og trykk **Hent data og preutfyll**. Du trenger ikke registrere personen eller endre konfigurasjonen. Eventuelle konfigurerte testpersoner vises som valgfrie forslag; andre identifikatorer kan skrives inn med samme formatkontroll. Testpersonen må allerede finnes i FHIR-kilden. Manuell input lagres bare i sidens minne, ikke i konfigurasjonen eller nettleserlagring.

Den lokale FHIR-kilden eksponerer:

- `GET /demo/fhir/Patient/demo-patient`
- `GET /demo/fhir/Observation?patient=demo-patient&code=http%3A%2F%2Floinc.org%7C18185-9%2Chttp%3A%2F%2Floinc.org%7C85354-9`

Webflyten gjør faktiske HTTP-kall også mot demoen. Svangerskapseksemplet (versjon 1.1.0) gir **2 kall**: Patient og ett Observation-søk med kommaseparerte koder (OR). Én felles `obsBundle` filtreres per kodingssystem og kode før nyeste måling velges. Det gir fødselsdato, svangerskapsalder **210 dager på måledatoen**, blodtrykk **128/76 mmHg** og måletid. Kommentarfeltet blir ubesvart. Personopplysninger gir ett Patient-kall, to fornavn, etternavn, fødselsdato og et eksplisitt `false`.

QR har versjonert `questionnaire`, `subject`, ny `id`, `authored`, korrekt `item`/`answer.value[x]` og status **in-progress**. Preutfylling er et forslag som skal kontrolleres, og gjør ikke besvarelsen automatisk `completed`. Nettleseren viser resultatet uten å lagre det; den er ikke en full skjemautfyller.

## Bruk din FHIR-testserver

Åpne **Konfigurasjon** øverst i appen for å se, redigere og legge til **kilder**, **populeringsprofiler** og **Questionnaire-versjoner**. Enkle innstillinger har egne felt; ruteregler, pasientbinding og API-begrensninger redigeres som JSON med hjelpetekst. **Valider utkast** kontrollerer hele oppsettet uten å lagre eller kontakte FHIR-kildene. **Lagre og ta i bruk** aktiverer oppsettet for nye kall, og **Last ned JSON** eksporterer utkastet.

GUI-endringer lagres i `.local/fhir-configuration.json` under appens innholdsmappe, utenfor Git og publiserte bygg. Filen overstyrer hele `Fhir`-delen fra appsettings og miljøvariabler ved neste oppstart. Appsettings endres ikke. Se [lagring, tilbakestilling og konfigurasjons-API](docs/FHIR_CONFIGURATION.md#rediger-konfigurasjonen-i-appen).

Velg **Lokal demo · flere endepunkter** for å prøve én sentral pasientkilde og to kliniske endepunkter i samme populering. Profilen foreslår **Svangerskap · flere kilder**, som beholder separate søk og gir tre HTTP-kall. `Fhir:PopulationProfiles` ruter etter ressurstype, kode, etterspurt profil eller en bestemt søkevariabel. Et samlet kodesøk krever at alle kodene rutes til samme kilde; ellers avvises det. Se [konfigurasjonsveiledningen](docs/FHIR_CONFIGURATION.md) for fullstendige eksempler og [kjørbar fler-kildeforespørsel](examples/populate-request-multi-source.json).

Endepunkter kan også styres **per Questionnaire-URL og eksakt versjon** gjennom `Fhir:QuestionnaireBindings`. Velg **Skjemastyrte kilder · versjon 1/2** i eksempelvelgeren for å prøve dette. Profilen velges automatisk og kan ikke overstyres for registrerte skjemaversjoner. Sett `Fhir:RequireQuestionnaireBinding` til `true` dersom alle skjemaer skal kreve en slik kobling.

For DHG-fasaden er **DHG · Azure Test** allerede tilgjengelig i kildevalget. Velg kilden og skriv en syntetisk testpersons fødselsnummer, eller bruk et av de to forslagene; eksemplet **DHG – svangerskap og kontakter** lastes automatisk. Klikk **Hent data og preutfyll** for å gjøre oppslagene. Se [DHG-veiledningen](docs/DHG.md) for kontrakt, kjørbare eksempler og lokal testing uten eksterne kall.

Andre FHIR-testservere med vanlig GET-kontrakt konfigureres slik:

Bruk **Konfigurasjon → Kilder → Legg til**. Du kan også legge kilden til i `src/GenericPopulation/appsettings.json` og starte appen på nytt, dersom du ikke har en lagret `.local/fhir-configuration.json` som overstyrer standardene:

```json
{
  "Demo": { "Port": 5077 },
  "Fhir": {
    "Sources": [
      {
        "Id": "demo",
        "Name": "Lokal demo · syntetiske data",
        "BaseUrl": "http://127.0.0.1:5077/demo/fhir/"
      },
      {
        "Id": "testserver",
        "Name": "Min FHIR R4-testserver",
        "BaseUrl": "https://fhir.example.no/r4/",
        "BearerTokenEnvironmentVariable": "FHIR_TEST_TOKEN"
      }
    ]
  }
}
```

Erstatt eksempeladressen med en faktisk FHIR-base, **med avsluttende skråstrek**. HTTPS kreves, bortsett fra lokale loopback-adresser. Velg kilden i nettleseren og angi en eksisterende logisk `Patient.id`. Serveren må støtte `GET Patient/{id}` og søkene i Q. Absolutte subject-referanser må bruke samme FHIR-base; ellers brukes `Patient/{id}`.

Hvis kilden trenger bearer-token, sett miljøvariabelen `FHIR_TEST_TOKEN` før oppstart. Eksempel i PowerShell:

```powershell
$env:FHIR_TEST_TOKEN = Read-Host 'Token til FHIR-testserver' -MaskInput
dotnet run --project src/GenericPopulation
```

`-MaskInput` krever PowerShell 7.1+. Ved F5 må miljøvariabelen være tilgjengelig for VS Code-prosessen; start eventuelt VS Code fra terminalen der variabelen er satt. Token legges på hvert HTTP-kall, også sidehenting. Utelat `BearerTokenEnvironmentVariable` for kilder uten autentisering. Ikke legg token i Q, frontend, kildekode eller `launch.json`.

Kilder velges fra serverens konfigurasjon. Vilkårlige URL-er fra Q eller populeringsforespørsler godtas ikke; endepunkter endres gjennom konfigurasjonen. Alle kilder bruker samme FHIR-klient. DHG-testkilden konfigurerer `POST _search` med `identifier`/`patient.identifier` i formkroppen. OAuth-pålogging, tokenfornyelse, STS, HelseID, DPoP og X-Patient-Context er ikke implementert; autentiserte miljøer krever en avtalt tilgangskontrakt implementert gjennom `IRequestAuthorizer`. Det er ingen automatisk kapabilitetsoppdagelse.

## API

### Q inn, QR og merknader ut

`POST /api/populate`, `Content-Type: application/json`:

```json
{
  "sourceId": "demo",
  "patientId": "demo-patient",
  "questionnaire": {
    "resourceType": "Questionnaire",
    "...": "bruk en komplett Q fra examples/"
  }
}
```

Dette er et illustrert utdrag. En komplett kjørbar request ligger i **examples/populate-request.json**.

Bruk `"profileId": "demo-multi"` i stedet for `sourceId` for flere endepunkter. Pasientinput bestemmes av profilens sentrale pasientkilde. `sourceId` beholdes for enkeltkildeklienter; de to valgene kan ikke kombineres.

Når Questionnaire-URL og versjon er registrert, utelates begge valgene: serveren finner profilen fra skjemaet. Se [populate-request-questionnaire.json](examples/populate-request-questionnaire.json). Et motstridende profilvalg eller ukjent versjon av en registrert URL gir HTTP 422 før kildekall. `X-Population-Profile` angir valgt profil i svaret.

For `sourceId: "dhg-test"` brukes `patientIdentifier` (godkjent syntetisk NIN som tekst) i stedet for `patientId`. Begge feltene samtidig avvises. Se **examples/populate-request-dhg.json**. Returnert QR bruker DHGs pseudonyme Patient-ID, og appen kopierer ikke NIN fra requesten til QR.

Svaret er `application/fhir+json` med `resourceType: Parameters` og parameterne:

- `response`: QuestionnaireResponse.
- `issues`: OperationOutcome med informasjon og eventuelle merknader.
- `source`: én per brukt kilde, med kilde-ID og antall HTTP-kall/søk, uten pasientverdier.

`X-Fhir-Requests` viser antall kildekall i operasjonen. Kritiske kildefeil returnerer OperationOutcome uten en delvis QR. HTTP 400/415 brukes for ugyldig API-input, 422 for ustøttet Q/kontekst, 502 for kildefeil, 504 for tidsavbrudd og 413 for for stor request.

### Bare QR som respons

`POST /api/questionnaire-response` bruker samme input og returnerer en ren QuestionnaireResponse. **Bruk `/api/populate` når merknader skal vises eller behandles**; direkteendepunktet utelater merknadene og kan ha ubesvarte felt ved tvetydige/feiltypede kildeverdier.

Eksempel, med appen kjørende og terminalen i prosjektroten:

```sh
curl -X POST http://127.0.0.1:5077/api/populate \
  -H 'Content-Type: application/json' \
  --data-binary @examples/populate-request.json
```

PowerShell:

```powershell
$r = Invoke-RestMethod -Method Post `
  -Uri 'http://127.0.0.1:5077/api/questionnaire-response' `
  -ContentType 'application/json' -InFile './examples/populate-request.json'
$r | ConvertTo-Json -Depth 100
```

`requests.http` kan brukes med VS Code REST Client-utvidelsen (valgfri). Dette er en **egen testkontrakt**, ikke en full implementasjon av standardoperasjonen `Questionnaire/$populate`.

## Støtteprofil for Q

| Område | Støttet |
| --- | --- |
| FHIR-versjon | R4 / 4.0.1 |
| Q-metadata | `status: active`, canonical `url`, eksplisitt `version`, unike `linkId` |
| Kontekst | Én SDC `launchContext`: `patient`, type `Patient` |
| Variabler | Standard `variable`, på root/item, evaluert i angitt rekkefølge med nedarvet scope |
| FHIR-søk | `application/x-fhir-query`; relative søk; kun `{{%patient.id}}` som malbinding |
| Ressurser | Sentral Patient read/search; pasientrelaterte R4-ressurser med konfigurert referansesti (standard `subject`) |
| Søkeparametere | Obligatorisk logisk `patient`; øvrige parametere og API-begrensninger styres per kilde, innen klientens pasientavgrensede søkekontrakt |
| Initialverdier | `text/fhirpath` via SDC `initialExpression`, eller statisk `initial.value[x]` |
| Svar | boolean, integer, decimal, date, dateTime, time, string/text, uri, Quantity, Coding for choice/open-choice |
| Beregnede FHIRPath-svar | Eksplisitte adaptere for `System.Boolean`, `System.String`, `System.Integer` og `System.Date`; ingen automatisk konvertering mellom tekst, boolske verdier og tall |
| Valg | Opprinnelige answerOption eller lokale, inneholdte ValueSet med eksplisitte koder; svarkoden kontrolleres mot listen |
| Struktur | Grupper, én initial instans av gjentatt gruppe, gjentatte spørsmål og underspørsmål i answer.item; display-items utelates fra QR |
| Visningsvilkår | enableWhen med =, != og exists, any/all og referanser til andre spørsmål; deaktiverte grener utelates fra QR |
| Quantity | Verdi, system og kode kreves; comparator støttes ikke; enhet beholdes |

Originale metadata, verdilister, spørsmål og struktur kan beholdes når Gravid-regler legges til. SDC-uttrykk får `%questionnaire`, `%qitem` og `%context` fra motoren. Gjenkjente presentasjons- og ekstraksjonsutvidelser bevares uten at testmotoren utfører disse funksjonene. Eksisterende Helsenorge-preutfylling, beregninger og ekstraksjon kjøres ikke, og gir en synlig merknad i resultatet. Det er fortsatt ikke støtte for Reference, Attachment, CQL, calculatedExpression, itemPopulationContext eller dynamiske/eksterne valgsett. Ukjente extensions og modifierExtensions avvises. `resolve()` og `trace()` er sperret. Dette er en preutfyllingsvisning, ikke en full Helsenorge-skjemaklient, full SDC-konformitet eller profil-/terminologivalidering.

Eksemplenes kliniske koder og utvalgsregler ligger i Q, ikke i motoren. Flere likeverdige treff for et ikke-gjentatt spørsmål gir et tomt felt og en merknad. `false` og `0` beholdes. Feil pasient eller kritisk HTTP-feil stopper hele preutfyllingen. Eksisterende QR aksepteres ikke som input.

## Prosjektstruktur

```text
FhirPreutfylling.slnx          Solution for .NET 9 / VS Code
FhirPreutfylling.code-workspace
.vscode/                      F5, build-task, self-test og utvidelser
src/GenericPopulation/
  Program.cs                  Webvert, API, lokal FHIR-kilde og CLI
  PopulationEngine.cs         Q → variabler/søk → typet QR
  ExpressionEvaluator.cs      Firely FHIRPath
  QuestionnaireGuard.cs       Støtteprofil og strukturkontroller
  AnswerMapper.cs             Bevarer svarenes FHIR-datatyper
  HttpFhirDataSource.cs        Generisk GET/POST, Patient, paginering og pasientkontroll
  FhirHttpResponse.cs          Felles begrensning og validering av HTTP-svar
  FhirSourceOptions.cs        Transport, pasientbinding, API-begrensninger og autorisasjon
  FhirSearch.cs               Relativ query-binding og pasientkontroll
  RoutingFhirDataSource.cs    Populeringsprofiler, prioriterte regler og kildesporing
  QuestionnaireProfileRegistry.cs  Profilvalg per Questionnaire-URL og eksakt versjon
  RoutingSelfTests.cs        Regresjoner for ruting, cache og generisk transport
  FixtureDataSource.cs        Syntetiske demoressurser
  SelfTests.cs                Opprinnelige regresjonstester uten ekstra testrammeverk
  FhirSourceSelfTests.cs       Generiske konfigurasjonsvalg, pasientisolering og feilgrenser
  wwwroot/                    Norsk, responsivt webgrensesnitt
examples/                     Q-er, Patient, Observations og eksempelrequest
verification/                 HTTP-/nettlesertester og testresultater
```

Webappen velger én populeringsprofil per operasjon. Profilen henter Patient fra én sentral kilde og ruter hvert klinisk søk til ett konfigurert endepunkt. Cachen skiller mellom kilder. Kilder er påkrevde som standard; `OptionalSources` kan tillate manglende data med tydelig advarsel ved utilgjengelighet. Pasientavvik og ugyldige data stopper alltid operasjonen. Det finnes ingen automatisk reservekilde eller sammenslåing av samme søk fra flere endepunkter.

## Test og publiser lokalt

```sh
dotnet build
dotnet run --project src/GenericPopulation -- --self-test
```

Med appen kjørende, i en annen terminal:

```sh
python verification/http-smoke.py
```

DHG-kontrakten testes med en lokal syntetisk server. Testen starter og stopper appen selv på egne porter og gjør ingen eksterne kall:

```sh
dotnet publish src/GenericPopulation -c Release -o publish
python verification/dhg-http-smoke.py --app-dir publish
```

Nettlesertester (krever Python og Playwright; kjøres også i CI mot en lokal testkilde):

```sh
python -m pip install playwright
python -m playwright install chromium
python verification/browser-smoke.py
python verification/browser-state-tests.py
```

Kjør alle nettleserregresjoner, inkludert initialisering av første testperson og profilbytte,
mot en automatisk startet lokal DHG-testdobbel:

```sh
python verification/dhg-http-smoke.py --app-dir publish --browser
```

CLI med fixtures direkte, uten HTTP:

```sh
dotnet run --project src/GenericPopulation -- --demo pregnancy
dotnet run --project src/GenericPopulation -- --demo general
dotnet run --project src/GenericPopulation -- --demo pregnancy --no-consent
dotnet run --project src/GenericPopulation -- --demo dhg
```

CLI skriver syntetisk QR og Outcome til `output/`. `--no-consent` er et historisk demoflagg fra referansekoden som simulerer avslag på preutfylling; det er ikke en faktisk samtykkemekanisme.

```sh
dotnet publish src/GenericPopulation -c Release -o publish
cd publish
dotnet GenericPopulation.dll
```

Publisert app kjøres fra `publish` slik at appsettings og wwwroot blir funnet. .NET 9 ASP.NET Core Runtime kreves. Porten endres med `Demo:Port`; oppdater også demokildens `BaseUrl` og eventuell `applicationUrl` i launchSettings.

## Avgrensning og verifikasjon

Dette er en lokal utviklerapp for **syntetiske/testdata og betrodde Q-definisjoner**. Den har ingen brukerinnlogging eller klinisk tilgangskontroll; Patient-ID er testkontekst. Den lytter på loopback, blokkerer kryssopprinnelses-POST, har ingen CORS-åpning, bruker `no-store`, logger ikke FHIR-data, følger ikke HTTP-redirects og begrenser kildekall til konfigurerte baser. Nettleseren bruker ikke localStorage. FHIRPath-kontrollene er ikke en sandbox for ondsinnede programmer; HTTP-tidsavbrudd avbryter heller ikke et allerede kjørende synkront FHIRPath-uttrykk.

Grenser: 512 KiB API-request, 480 KiB opplastet Q, 500 items, 12 gruppenivåer, 4 000 tegn per FHIRPath, 20 sider per søk, 2 000 ressurser per søk og 2 MiB per kilderespons. HTTP-kall har 20 sekunders tidsgrense inkludert lesing av hele svarkroppen, og en operasjon har 60 sekunders kanselleringsfrist.

Bygg, selvtester, HTTP- og nettleserflyt er kontrollert. DHG Test er også verifisert med én preutfylling for hver av de to dokumenterte syntetiske testpersonene. Se **verification/RESULTATER.md**. Autentisert klinisk FHIR-tilgang er ikke verifisert; tilkobling til andre servere og deres tilgangsmodell må testes separat. Demoen er ikke produksjonsklar og skriver ikke tilbake til FHIR-kilden.

## Lisens og sikkerhet i det offentlige repoet

Prosjektets egen kode og dokumentasjon er utgitt under [MIT-lisensen](LICENSE), copyright 2026 Armann Helgason. Behold lisens- og copyrightteksten ved videreformidling. De låste NuGet-pakkene er under MIT/BSD-3-Clause og beholder sine egne merknader.

[Tredjepartsmerknadene](THIRD-PARTY-NOTICES.md), [lisensgjennomgangen](docs/LICENSE_REVIEW.md) og [opprinnelsesoversikten](docs/PROVENANCE.md) beskriver biblioteklisensene og eierens rettighetsbekreftelse. Originale lisenstekster ligger i [LICENSES/](LICENSES/); de følger normal build/publish og kan leses via **Lisenser** i appens bunntekst. Behold disse filene når appen pakkes videre.

Kontroller lisensoversikten med `python scripts/check-licenses.py` etter restore, og med `python scripts/check-licenses.py --publish-dir publish` etter publisering. CI kjører begge kontrollene. Ved nye pakker eller versjoner må lisensoversikten oppdateres etter manuell vurdering.

Repoet har konfigurasjon for CI, CodeQL, Gitleaks, Dependency Review og ukentlige Dependabot-oppdateringer. NuGet-avhengigheter er låst i `packages.lock.json`. CI bruker `dotnet restore --locked-mode` og avviser audit-advarsler også for transitive pakker. Actions bruker faste commit-ID-er og minimale tokenrettigheter.

Les [SECURITY.md](SECURITY.md) for privat rapportering. [Sikkerhetsoppsett](docs/GITHUB_SECURITY.md) og [verifisert status](docs/SECURITY_SETUP_STATUS.md) beskriver hvilke GitHub-innstillinger som faktisk er aktivert, og hvilke som eventuelt krever eierens administrasjonstilgang.
