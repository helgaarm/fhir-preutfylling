# DHG som kilde for preutfylling

Appen støtter den anonyme DHG–FHIR-testfasaden i vedlagte `DHG_FHIR_API_Utviklerveiledning_v2_5 (1).docx`, særlig kapittel 3, 6, 8 og 9. Dokumentets tittelside angir versjon 1.3, 27. september 2026. Forespørselskontrakten er også kontrollert mot testinstansens [Swagger](https://fhir-gravid-test.blackbay-1cf2ad3e.norwayeast.azurecontainerapps.io/swagger/v1/swagger.json).

## Lisens og opprinnelse

Repoeieren bekreftet 4. oktober 2026 nødvendige rettigheter eller tillatelser til referansekoden og DHG-eksemplene. [Opprinnelsesoversikten](PROVENANCE.md) registrerer bekreftelsen og hvilke filer den gjelder. Original DOCX, Swagger-uttrekk og rå API-svar distribueres ikke. MIT-lisensen på klientkoden gir ingen selvstendig rett til tjenestetilgang eller eksterne data.

Se [eksempeloversikten](../examples/README.md) for formålet med de medfølgende JSON-filene.

## Prøv i appen

```sh
dotnet run --project src/GenericPopulation
```

1. Åpne `http://127.0.0.1:5077`.
2. Velg **DHG · Azure Test (syntetiske testpersoner)** som populeringsprofil.
3. Skriv testpersonens fødselsnummer direkte i feltet **Testpersonens fødselsnummer / identifikator**, eller bruk et av de to forslagene fra veiledningen. Personen må allerede finnes i testkilden. Ingen registrering i konfigurasjonen er nødvendig.
4. Appen velger eksemplet **DHG – svangerskap og kontakter**. Et eget innlimt skjema beholdes ved kildebytte; velg DHG-eksemplet selv hvis du vil erstatte det.
5. Trykk **Hent data og preutfyll**. Kontroller forhåndsvisning, ubesvarte felt og merknader før eventuell nedlasting.

Ingen eksterne oppslag gjøres ved oppstart, valg av kilde eller lasting av eksemplet. Bytte av kilde, testperson eller skjema fjerner forrige resultat.

| Valg | Syntetisk NIN fra veiledningen |
| --- | --- |
| Testperson 1 / A | `29760484634` |
| Testperson 2 / B | `11859699482` |

Disse verdiene er forslag i standardkonfigurasjonen. Andre syntetiske testidentifikatorer kan skrives inn direkte, uten at konfigurasjonen endres. Serveren kontrollerer fortsatt formatet (elleve sifre for DHG), og alle ressurser kontrolleres mot pasienten som hentes. Input beholdes bare i sidens minne. Oppslaget starter ved **Hent data og preutfyll**.

## Hva eksemplet gjør

[questionnaire-dhg.json](../examples/questionnaire-dhg.json) (versjon 1.1.0) gjør ett Patient-oppslag og ett søk for hver av Observation, Encounter og CareTeam: **fire HTTP-kall** ved vellykket fullføring. Observation-søket bruker én kommaseparert `code`-verdi med LOINC `18185-9`, LOINC `85354-9` og SNOMED CT `738070007`, slik at både målinger og ultralydtermin beholdes. Resultatet filtreres videre av uttrykkene i skjemaet. Like søk innen samme preutfylling gjenbrukes; data mellom forespørsler eller pasienter gjenbrukes ikke.

Skjemaet viser navn fra `Patient.name.text`, eksplisitt tolkebehov, svangerskapsalder på måledato, blodtrykkskomponenter, ultralydtermin, konsultasjonsdatoer og navn på inneholdte Practitioner-ressurser i CareTeam. Det gjøres ingen nettverksbasert `resolve()` for kontaktene, og deres roller utledes ikke.

Fødselsdato forblir tom når den ikke er uttrykkelig oppgitt; den beregnes aldri fra NIN. `false` og `0` beholdes. Kildens `status: unknown` omtolkes ikke til en klinisk status. Datoer i `valueDateTime` er svarverdier, ikke automatisk måletid. Flere likeverdige treff for et enkelt svar gir tomt felt og en merknad. Testpersonene kan ha forskjellige eller manglende data. Fixtureverdiene i repoet er konstruerte og er ikke en garanti for dagens Azure-svar.

## Kjørbart API-eksempel

Med appen kjørende kan [populate-request-dhg.json](../examples/populate-request-dhg.json) sendes fra PowerShell. [requests.http](../requests.http) har også et REST Client-eksempel.

```powershell
$request = Get-Content -Raw -Encoding UTF8 ./examples/populate-request-dhg.json |
    ConvertFrom-Json
# Valgfritt: velg den andre syntetiske testpersonen.
# $request.patientIdentifier = '11859699482'
$result = Invoke-RestMethod -Method Post `
    -Uri 'http://127.0.0.1:5077/api/populate' `
    -ContentType 'application/json' `
    -Body ([System.Text.Encoding]::UTF8.GetBytes(($request | ConvertTo-Json -Depth 100)))
$qr = ($result.parameter | Where-Object name -eq 'response').resource
```

`$qr` inneholder den nye QuestionnaireResponse. Bruk `/api/questionnaire-response` med samme input for bare QR uten merknader. Feltet er `patientIdentifier` for DHG og `patientId` for vanlige FHIR-kilder. Begge felt samtidig, numerisk NIN, dupliserte inputfelt og identifikatorer med ugyldig format avvises. NIN beholdes som tekst, inkludert eventuelle ledende nuller.

## HTTP-kontrakt

| Operasjon | Forespørsel til DHG | Pasientvalg i formkropp |
| --- | --- | --- |
| Patient | `POST /fhir/Patient/_search` | `identifier` |
| Observation | `POST /fhir/Observation/_search` | `patient.identifier` |
| Encounter | `POST /fhir/Encounter/_search` | `patient.identifier` |
| CareTeam | `POST /fhir/CareTeam/_search` | `patient.identifier` |

Kroppen er `application/x-www-form-urlencoded`, med `Accept: application/fhir+json`. NIN settes ikke i URL-en. Patient-svaret må inneholde nøyaktig én ressurs med gyldig pseudonym ID. Alle senere `subject`-referanser kontrolleres mot denne ID-en. QR bruker pseudonymet; appen kopierer ikke NIN fra input til QR.

Questionnaire bruker fortsatt uttrykk som `Observation?patient={{%patient.id}}&code=http://loinc.org|85354-9`. Den generiske klienten bruker `PatientBinding` til å sende `patient.identifier` i formkroppen. DHG-konfigurasjonen tillater `code`, `category` og ett `date`-filter for Observation. `code` kan inneholde ett eller flere kommaseparerte `system|code`-par med OR-semantikk. Hvert alternativ valideres, og hele listen sendes som ett formfelt. Enkeltkoder fungerer som før; gjentatte `code`-parametere avvises fortsatt. Dato krever `yyyy-MM-dd` med valgfritt `eq`, `ne`, `gt`, `lt`, `ge` eller `le`. Gjentatte datofiltre og parametere som `_sort`, `_include` og `_count` avvises i denne konfigurasjonen. Encounter og CareTeam tillater bare pasientvalget. Disse begrensningene gjelder ikke motoren eller andre kilder.

GravidDemo kan for eksempel bruke `Observation?patient={{%patient.id}}&code=http://loinc.org|18185-9,http://loinc.org|85354-9,http://loinc.org|29463-7` i én rotvariabel. Fjern de tidligere søkevariablene, og la FHIRPath-uttrykkene velge svangerskapsalder, blodtrykk og vekt fra samme Bundle. Behold status-, enhets- og øvrige filtre, og velg eventuell nyeste måling per kode. Dette gir ett Observation-kall når fasaden returnerer hele resultatet; et separat Patient-oppslag kommer i tillegg. HTTP-regresjonen sammenligner svarene fra tre separate søk med dette samlede søket, mot en lokal syntetisk fasade.

Formkroppen begrenses til 4096 byte, hvert svar til 2 MiB og hvert søkeresultat til 2000 ressurser. Et tomt searchset betyr ingen treff; HTTP-feil og OperationOutcome behandles som feil, uten delvis QR. Kildens HTTP-status vises i en kontrollert feilmelding uten rå feilkropp, NIN eller kliniske opplysninger. Redirects følges ikke. Neste-side-lenker avvises fordi POST-kontrakten ikke beskriver paginering.

Oppslagene er ikke en atomisk DHG-transaksjon. Klienten har en grense på 20 sekunder per HTTP-kall, inkludert lesing av hele svarkroppen, og 60 sekunder for hele preutfyllingen, uten automatiske nye forsøk.

## Konfigurasjon og tilgang

Kilden er allerede lagt til i `src/GenericPopulation/appsettings.json`. Transportutdrag (se filen for komplett kapabilitetskonfigurasjon):

```json
{
  "Id": "dhg-test",
  "Name": "DHG · Azure Test (syntetiske testpersoner)",
  "SearchMethod": "POST",
  "DefaultExample": "dhg",
  "PatientLookup": { "Interaction": "search", "Parameter": "identifier", "RequireDistinctResourceId": true },
  "PatientBinding": { "Parameter": "patient.identifier", "ValueFrom": "inputIdentifier" },
  "BaseUrl": "https://fhir-gravid-test.blackbay-1cf2ad3e.norwayeast.azurecontainerapps.io/fhir/",
  "AllowedTestPatientIdentifiers": ["29760484634", "11859699482"]
}
```

Basen skal inkludere `/fhir/` og ende med skråstrek. Bare serverkonfigurasjonen velger endepunkt. Bruk syntetiske testpersoner som er tilgjengelige hos API-tilbyderen. `AllowedTestPatientIdentifiers` er et historisk feltnavn som beholdes for eksisterende oppsett; listen brukes nå bare til valgfrie forslag og begrenser ikke manuell input. Nettleseren får se forslagene, så listen skal bare inneholde syntetiske identifikatorer.

Standardoppsettet gjelder den **anonyme Azure-testinstansen** og konfigurerer ingen Authorization-, DPoP- eller X-Patient-Context-header. Den generiske klienten støtter bearer-autorisasjon også ved POST, men en bearer-header alene implementerer ikke STS/HelseID/DPoP. Tilgangsavtalen for et autentisert miljø må implementeres gjennom `IRequestAuthorizer`. `Mode: dhg-post` og den tidligere DHG-adapteren er fjernet; bruk eksplisitte transportfelt.

DHG kan inngå i en profil sammen med andre kilder. Den sentrale pasienten hentes bare én gang; ingen identitetsmapping skjer i motoren. Se [FHIR-konfigurasjon](FHIR_CONFIGURATION.md) for ruteregler, sentral pasientkilde og binding fra en identifikator på Patient.

## Test uten DHG-tilgang

Et rent lokalt eksempel bruker konstruerte FHIR-fixtures:

```sh
dotnet run --project src/GenericPopulation -- --demo dhg
```

Dette skriver QR og merknader til appens `output/`-mappe, normalt `src/GenericPopulation/output/` ved `dotnet run`. Det gjør ingen nettverkskall. Dataene ligger i [dhg-patient.json](../examples/dhg-patient.json) og [dhg-resources.json](../examples/dhg-resources.json).

Transport- og HTTP-regresjoner:

```sh
dotnet build --configuration Release --warnaserror
dotnet run --project src/GenericPopulation --configuration Release --no-build -- --self-test
dotnet publish src/GenericPopulation --configuration Release --no-build --output publish
python verification/dhg-http-smoke.py --app-dir publish
```

C#-selvtestene kontrollerer generiske konfigurasjonsvalg og FHIR-transport med egne syntetiske oppsett. De laster ikke DHG-kilden fra appsettings eller bruker DHG-eksempelfilene. Å legge til en ny server krever ingen ny leverandørspesifikk C#-testklasse.

Den separate HTTP-testen under `verification/` kontrollerer DHG-eksemplet og dets konfigurasjon. Den starter en lokal DHG-testdobbel og appen på egne loopback-porter, bruker bare syntetiske data og stopper prosessene etterpå. Den inngår i CI og kontakter aldri Azure eller DHG.

Med Python Playwright og en nettleser installert kan UI-testene kjøres mot samme testdobbel med `--browser`. Eksempel i PowerShell med installert Edge:

```powershell
$env:PLAYWRIGHT_CHANNEL = 'msedge'
$env:FHIR_SCREENSHOT_DIR = "$PWD/output/dhg-browser"
python verification/dhg-http-smoke.py --app-dir publish --browser
```

Utelat `PLAYWRIGHT_CHANNEL` for Playwrights egen Chromium. Testene omfatter automatisk eksempelskifte, bevaring av eget skjema, pasientbytte uten gamle svar og mobilvisning. Faktiske eksterne testresultater står i [verifikasjonsrapporten](../verification/RESULTATER.md).
