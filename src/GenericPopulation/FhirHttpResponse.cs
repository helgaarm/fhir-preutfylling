using Hl7.Fhir.Model;
using Hl7.Fhir.Serialization;

namespace GenericPopulation;

/// <summary>
/// Felles lesing av HTTP-svar for GET og POST: begrenser størrelse, kontrollerer
/// innholdstype og deserialiserer FHIR. Rå kildefeil eksponeres ikke for brukeren.
/// </summary>
internal static class FhirHttpResponse
{
    private const int MaxBytes = 2 * 1024 * 1024;

    /// <summary>HttpClient-fristen gjelder hele kallet, også strømming etter mottatte headere.</summary>
    public static async Task<Resource> SendAsync(HttpClient client, HttpRequestMessage request, CancellationToken ct,
        FhirCallTrace? trace = null, string sourceId = "")
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(client.Timeout);
        var call = trace is null ? null : await trace.StartAsync(client, request, sourceId, deadline.Token);
        string? error = null;
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
            if (call is not null) trace!.Response(call, response);
            try { return await ReadAsync(response, deadline.Token, trace, call); }
            finally { if (call is not null) trace!.ResponseTrailers(call, response); }
        }
        catch (Exception e)
        {
            // Exception text can contain URLs or secrets. Only expose controlled error categories.
            error = e is PopulationException failure ? failure.Code : e is OperationCanceledException
                ? "timeout-or-cancelled" : e is HttpRequestException ? "connection" : "response-read";
            throw;
        }
        finally
        {
            if (call is not null)
            {
                trace!.RequestHeaders(call, client, request);
                trace.Complete(call, error);
            }
        }
    }

    /// <summary>Leser inntil 2 MiB FHIR JSON; transportfeil og OperationOutcome avbryter innhentingen.</summary>
    private static async Task<Resource> ReadAsync(HttpResponseMessage response, CancellationToken ct, FhirCallTrace? trace, FhirCallRecord? call)
    {
        // Read a bounded error preview only for explicit inspection; normal API errors remain sanitized.
        if (call is not null && (!response.IsSuccessStatusCode ||
            response.Content.Headers.ContentType?.MediaType is not ("application/fhir+json" or "application/json") ||
            response.Content.Headers.ContentLength > MaxBytes))
        {
            using var preview = new MemoryStream();
            var complete = false;
            try
            {
                await using var body = await response.Content.ReadAsStreamAsync(ct);
                var chunk = new byte[8192];
                while (preview.Length <= FhirCallTrace.MaxBodyCharacters)
                {
                    var size = await body.ReadAsync(chunk.AsMemory(), ct);
                    if (size == 0) { complete = true; break; }
                    preview.Write(chunk, 0, size);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or IOException or HttpRequestException) { }
            trace!.Body(call.Response!, System.Text.Encoding.UTF8.GetString(preview.ToArray()), !complete);
        }
        // Feilsvar fra kilden kan inneholde pasientdata eller tilgangsinformasjon.
        if (!response.IsSuccessStatusCode)
            throw new PopulationException("source-http", "FHIR-kilden svarte med HTTP " + (int)response.StatusCode + ". Kontroller kilde, tilgang og valgt testperson.", (int)response.StatusCode);
        if (response.Content.Headers.ContentType?.MediaType is not ("application/fhir+json" or "application/json"))
            throw new PopulationException("source-content", "Uventet innholdstype fra FHIR-kilden.");
        if (response.Content.Headers.ContentLength > MaxBytes)
            throw new PopulationException("response-size", "Datakildens svar er for stort.");
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var memory = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        // Håndhev også grensen under lesing: Content-Length kan mangle eller være misvisende.
        var completeBody = false;
        try
        {
            while ((read = await stream.ReadAsync(buffer.AsMemory(), ct)) != 0)
            {
                if (memory.Length + read > MaxBytes)
                    throw new PopulationException("response-size", "Datakildens svar er for stort.");
                await memory.WriteAsync(buffer.AsMemory(0, read), ct);
            }
            completeBody = true;
        }
        finally
        {
            if (call is not null) trace!.Body(call.Response!, System.Text.Encoding.UTF8.GetString(memory.ToArray()), !completeBody);
        }
        ct.ThrowIfCancellationRequested();
        Resource resource;
        try { resource = new FhirJsonDeserializer().Deserialize<Resource>(System.Text.Encoding.UTF8.GetString(memory.ToArray())); }
        catch (Exception) { throw new PopulationException("source-json", "Ugyldig FHIR JSON fra datakilden."); }
        ct.ThrowIfCancellationRequested();
        if (resource is OperationOutcome)
            throw new PopulationException("source-outcome", "FHIR-kilden returnerte OperationOutcome i stedet for de forespurte dataene.");
        return resource;
    }
}
