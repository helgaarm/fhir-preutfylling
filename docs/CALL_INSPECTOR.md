# FHIR-kall i testappen

Velg **Registrer FHIR-kall**, kjør preutfyllingen og åpne **Vis FHIR-kall**.
Dialogen viser én rad per faktisk utgående HTTP-kall, også for Patient og
sidehenting. Identiske søk som gjenbrukes av motoren gir ikke ekstra rader.
Metode, URL, kilde, tidspunkt, varighet, status, headere og kropper kan inspiseres.
Eventuelle etterfølgende responsheadere (trailers) vises også.
GET-søk viser parametere i URL-en; POST-søk viser den formkodede kroppen.
JSON vises formatert, mens annet innhold vises som ren tekst.

Feilresponsen beholdes i inspektøren selv om preutfyllingen avbrytes. Ved en
nettverksfeil uten mottatt respons vises dette eksplisitt. Kontrollerte feilkoder
brukes i stedet for rå unntaksmeldinger. Manglende eller delvis lest kropp
merkes; en HTTP-status alene betyr ikke at FHIR-behandlingen lyktes.

## Avgrensning og levetid

- Registrering er av som standard og gjelder kun valgt preutfylling. Metadata-
  kontrollen **Test tilkobling** er en separat operasjon og inngår ikke.
- Målingen skjer i appens FHIR-transport. Den viser HTTP-meldingene som er
  tilgjengelige i .NET, med innholdsheadere og vert. Dette er ikke en opptakelse
  av nettverkspakker; transportens interne forsøk og fasadens interne kall vises ikke.
- Serveren holder detaljene i den aktuelle forespørselen og returnerer dem til
  samme klient. Ingen delt historikk, loggfiler, database eller oppslagsendepunkt
  for tidligere kjøringer opprettes. HTTP-svaret har `Cache-Control: no-store`.
- Nettleseren bruker bare sidens minne. Ny kjøring, endret pasient/profil/skjema,
  omlasting, forlatelse av siden eller **Fjern kall-detaljer** tømmer visningen.
  QR og Parameters kan fortsatt eksporteres uten transportdetaljene.
- Innholdet kan inneholde testpersonens identifikator og FHIR-data.
  Authorization, Cookie, Set-Cookie, DPoP og headere med token, secret eller
  API-key i navnet maskeres. Kjente hemmelige verdier maskeres også når de
  gjenfinnes i URL, andre headere eller kropp. Kildespesifikke hemmeligheter
  i andre, ukjente innholdsfelt kan ikke generelt identifiseres automatisk.
- Maksimalt 64 kall får detaljer. Totalt antall og antall utelatte kall vises.
  Hver kropp begrenses til 131 072 tegn, med et samlet budsjett på 1 048 576
  tegn per kjøring. Avkortingen gjelder visningen; motorens eksisterende
  grense på 2 MiB per FHIR-svar gjelder fortsatt. Enkeltverdier i øvrige headere
  avkortes etter 8192 tegn. All kildeinformasjon gjengis som tekst, aldri HTML.

## API

`POST /api/populate/inspect` tar samme JSON-input som `/api/populate` og utfører
samme preutfylling. HTTP-status beholdes, men responsen er `application/json`:

```json
{
  "result": { "resourceType": "Parameters", "parameter": [] },
  "trace": {
    "totalCalls": 1,
    "omittedCalls": 0,
    "calls": [
      {
        "number": 1,
        "sourceId": "demo",
        "startedAt": "2026-12-02T00:00:00Z",
        "durationMs": 12.5,
        "request": {
          "method": "GET",
          "url": "http://127.0.0.1:5077/demo/fhir/Patient/demo-patient",
          "headers": { "Accept": ["application/fhir+json"] },
          "body": null,
          "bodyTruncated": false
        },
        "response": {
          "status": 200,
          "version": "1.1",
          "headers": { "Content-Type": ["application/fhir+json"] },
          "body": "{\"resourceType\":\"Patient\",\"id\":\"demo-patient\"}",
          "bodyTruncated": false
        },
        "error": null
      }
    ],
    "maxBodyCharacters": 131072,
    "maxTotalCharacters": 1048576
  }
}
```

Eksemplet over er forkortet. `result` er Parameters ved suksess og
OperationOutcome ved feil. `response` er `null` når ingen HTTP-respons ble
mottatt. En valideringsfeil før kildeoppslag gir tom `calls`. Den eksisterende
verts- og opprinnelseskontrollen gjelder også dette endepunktet.
`/api/populate` og `/api/questionnaire-response` beholder sine FHIR-formater
uten kall-detaljer, og vanlige API-feil eksponerer fortsatt ikke kildefeilens kropp.

## Lokale regresjoner

`--self-test` dekker GET/POST, flere kodeverdier, paginering, maskering av
hemmeligheter også ved ekko, feilresponser, ugyldig JSON, nettverksfeil,
strømmeavbrudd og registreringsgrenser. `verification/dhg-http-smoke.py`
sammenligner registrerte kall med den syntetiske mottakerserverens kall.
Med `--browser` kjøres også `browser-call-inspector-tests.py`, som dekker
dialogen, tastatur, GET/POST, feil, sletting, eksport, mobil og HTML som ren tekst.
`--browser-inspector` kjører kun denne nettlesersuiten sammen med HTTP-kontrollene.
