using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace GenericPopulation;

internal static class FhirCallTraceSelfTests
{
    private const string Patient = "{\"resourceType\":\"Patient\",\"id\":\"synthetic-patient\"}";
    private static JsonElement View(FhirCallTrace trace) => JsonSerializer.SerializeToElement(trace.Snapshot(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
    private static void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }

    public static IEnumerable<(string, Func<SysTask>)> Cases()
    {
        yield return ("Kallinspektør: GET, headere og rått svar; hemmeligheter maskeres også ved ekko", async () =>
        {
            const string secret = "synthetic-access-secret-12345";
            var trace = new FhirCallTrace();
            using var client = new HttpClient(new Handler((request, _) =>
            {
                Check(request.Headers.Authorization?.Parameter == secret, "wire authorization unchanged");
                var response = Reply(Patient.Replace("synthetic-patient", secret));
                response.Headers.Add("Set-Cookie", "session=synthetic-cookie-secret; Path=/; Max-Age=0; HttpOnly");
                response.Headers.Add("X-Trace", new[] { "first", "second" });
                response.Headers.Add("X-Echo", secret);
                response.TrailingHeaders.Add("X-Checksum", "synthetic-checksum");
                return SysTask.FromResult(response);
            }));
            client.DefaultRequestHeaders.Add("X-Client", "test");
            using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/fhir/Patient/synthetic-patient");
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secret);
            request.Headers.Add("X-Api-Key", "synthetic-api-key-secret");
            await FhirHttpResponse.SendAsync(client, request, default, trace, "synthetic");
            var view = View(trace);
            var call = view.GetProperty("calls")[0];
            var json = view.ToString();
            Check(!json.Contains(secret) && !json.Contains("synthetic-cookie-secret") && !json.Contains("synthetic-api-key-secret"), "no known secrets in trace");
            Check(call.GetProperty("request").GetProperty("headers").GetProperty("Authorization")[0].GetString() == "[MASKERT]", "masked header remains visible");
            Check(call.GetProperty("request").GetProperty("url").GetString() == request.RequestUri!.AbsoluteUri, "cookie attributes must not redact normal URL characters");
            Check(call.GetProperty("response").GetProperty("headers").GetProperty("X-Trace").GetArrayLength() == 2, "all header values");
            Check(call.GetProperty("response").GetProperty("status").GetInt32() == 200 && call.GetProperty("durationMs").GetDouble() >= 0, "status and duration");
            Check(call.GetProperty("request").GetProperty("headers").GetProperty("X-Client")[0].GetString() == "test", "default request headers");
            Check(call.GetProperty("response").GetProperty("trailers").GetProperty("X-Checksum")[0].GetString() == "synthetic-checksum", "response trailers");
        });
        yield return ("Kallinspektør: POST-kropp beholder hele listen av koder uten ekstra kall", async () =>
        {
            var trace = new FhirCallTrace();
            var requests = 0;
            const string codes = "http://loinc.org|18185-9,http://loinc.org|85354-9,http://loinc.org|29463-7";
            using var client = new HttpClient(new Handler(async (request, ct) =>
            {
                requests++;
                var body = await request.Content!.ReadAsStringAsync(ct);
                Check(Uri.UnescapeDataString(body).Contains(codes), "all codes sent together");
                return Reply(Patient);
            }));
            using var request = new HttpRequestMessage(HttpMethod.Post, "http://127.0.0.1/fhir/Observation/_search")
            { Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["code"] = codes, ["patient"] = "synthetic-patient" }) };
            await FhirHttpResponse.SendAsync(client, request, default, trace, "synthetic");
            var call = View(trace).GetProperty("calls")[0];
            Check(requests == 1 && trace.TotalCalls == 1 && call.GetProperty("request").GetProperty("method").GetString() == "POST", "one POST");
            Check(Uri.UnescapeDataString(call.GetProperty("request").GetProperty("body").GetString()!).Contains(codes), "inspect encoded form");
            Check(call.GetProperty("response").GetProperty("body").GetString() == Patient, "raw response preserved");
        });
        yield return ("Kallinspektør: hver neste side vises som eget kall og token i neste-URL maskeres", async () =>
        {
            var trace = new FhirCallTrace();
            var requests = 0;
            using var client = new HttpClient(new Handler((request, _) =>
            {
                requests++;
                if (requests == 2) Check(request.RequestUri!.Query.Contains("synthetic-page-token"), "paging URL unchanged on wire");
                return SysTask.FromResult(Reply(requests == 1
                    ? "{\"resourceType\":\"Bundle\",\"type\":\"searchset\",\"link\":[{\"relation\":\"next\",\"url\":\"Observation?patient=synthetic-patient&page=2&access_token=synthetic-page-token\"}]}"
                    : "{\"resourceType\":\"Bundle\",\"type\":\"searchset\"}"));
            }));
            var source = new HttpFhirDataSource(client, new FhirSourceOptions { Id = "synthetic", BaseUrl = "http://127.0.0.1/fhir/" }, trace: trace);
            await source.SearchAsync(FhirSearch.Parse("Observation?patient=synthetic-patient", "synthetic-patient"),
                new(new Hl7.Fhir.Model.Patient { Id = "synthetic-patient" }, true), default);
            var view = View(trace);
            Check(requests == 2 && source.RequestCount == 2 && view.GetProperty("calls").GetArrayLength() == 2, "two actual HTTP pages");
            Check(!view.ToString().Contains("synthetic-page-token"), "paging credential hidden in URL and earlier response");
        });
        foreach (var (body, status, media, expected) in new[]
        {
            ("<html>synthetic error</html>", HttpStatusCode.ServiceUnavailable, "text/html", "source-http"),
            ("<html>wrong content</html>", HttpStatusCode.OK, "text/html", "source-content"),
            ("{malformed", HttpStatusCode.OK, "application/fhir+json", "source-json")
        })
        {
            yield return ($"Kallinspektør: feil {expected} beholder status, headere og kropp", async () =>
            {
                var trace = new FhirCallTrace();
                using var client = new HttpClient(new Handler((_, _) => SysTask.FromResult(Reply(body, status, media))));
                using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/fhir/Patient/test");
                try { await FhirHttpResponse.SendAsync(client, request, default, trace); throw new InvalidOperationException("expected source failure"); }
                catch (PopulationException e) { Check(e.Code == expected, "same source error"); }
                var call = View(trace).GetProperty("calls")[0];
                Check(call.GetProperty("error").GetString() == expected && call.GetProperty("response").GetProperty("body").GetString() == body, "error evidence retained");
                Check(call.GetProperty("response").GetProperty("status").GetInt32() == (int)status, "original status");
            });
        }
        yield return ("Kallinspektør: nettverksfeil eksponerer ikke rå unntak eller falsk respons", async () =>
        {
            var trace = new FhirCallTrace();
            using var client = new HttpClient(new Handler((_, _) => throw new HttpRequestException("secret-in-exception")));
            using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/fhir/Patient/test");
            try { await FhirHttpResponse.SendAsync(client, request, default, trace); }
            catch (HttpRequestException) { }
            var call = View(trace).GetProperty("calls")[0];
            Check(call.GetProperty("response").ValueKind == JsonValueKind.Null && call.GetProperty("error").GetString() == "connection", "transport failure");
            Check(!View(trace).ToString().Contains("secret-in-exception"), "exception message excluded");
        });
        yield return ("Kallinspektør: grenser avkorter visningen uten å avkorte FHIR-behandlingen", async () =>
        {
            var trace = new FhirCallTrace();
            var body = "{\"resourceType\":\"Patient\",\"id\":\"test\",\"name\":[{\"text\":\"" + new string('x', FhirCallTrace.MaxBodyCharacters + 100) + "\"}]}";
            using var client = new HttpClient(new Handler((_, _) => SysTask.FromResult(Reply(body))));
            for (var i = 0; i < FhirCallTrace.MaxCalls + 1; i++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/fhir/Patient/test");
                var result = await FhirHttpResponse.SendAsync(client, request, default, trace);
                Check(((Hl7.Fhir.Model.Patient)result).Name[0].Text!.Length > FhirCallTrace.MaxBodyCharacters, "engine receives complete resource");
            }
            var view = View(trace);
            var calls = view.GetProperty("calls");
            Check(view.GetProperty("omittedCalls").GetInt32() == 1 && calls.GetArrayLength() == FhirCallTrace.MaxCalls, "explicit omitted call count");
            Check(calls[0].GetProperty("response").GetProperty("bodyTruncated").GetBoolean(), "truncation visible");
            Check(calls.EnumerateArray().Sum(c => c.GetProperty("response").GetProperty("body").GetString()!.Length) <= FhirCallTrace.MaxTotalCharacters, "total body budget");
            Check(View(new FhirCallTrace()).GetProperty("calls").GetArrayLength() == 0, "separate runs never share history");
        });
        yield return ("Kallinspektør: utelatte kall maskerer nye hemmeligheter i tidligere svar", async () =>
        {
            const string pageSecret = "synthetic-omitted-page-secret", headerSecret = "synthetic-omitted-header-secret";
            var trace = new FhirCallTrace();
            var count = 0;
            using var client = new HttpClient(new Handler((request, _) =>
            {
                count++;
                if (count == FhirCallTrace.MaxCalls + 1)
                    Check(request.RequestUri!.Query.Contains(pageSecret) && request.Headers.Authorization?.Parameter == headerSecret,
                        "omitted call still sends its original credentials");
                var body = count == FhirCallTrace.MaxCalls
                    ? "{\"resourceType\":\"Bundle\",\"type\":\"searchset\",\"link\":[{\"relation\":\"next\",\"url\":\"http://127.0.0.1/fhir/Observation?access_token=" + pageSecret
                        + "\"}],\"meta\":{\"tag\":[{\"code\":\"" + headerSecret + "\"}]}}"
                    : Patient;
                return SysTask.FromResult(Reply(body));
            }));
            for (var i = 0; i <= FhirCallTrace.MaxCalls; i++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, i == FhirCallTrace.MaxCalls
                    ? "http://127.0.0.1/fhir/Observation?access_token=" + pageSecret : "http://127.0.0.1/fhir/Patient/test");
                if (i == FhirCallTrace.MaxCalls) request.Headers.Authorization = new("Bearer", headerSecret);
                await FhirHttpResponse.SendAsync(client, request, default, trace);
            }
            var view = View(trace);
            Check(view.GetProperty("calls").GetArrayLength() == FhirCallTrace.MaxCalls && view.GetProperty("omittedCalls").GetInt32() == 1,
                "detail cap still enforced");
            Check(!view.ToString().Contains(pageSecret) && !view.ToString().Contains(headerSecret), "later credentials redacted from retained responses");
            Check(view.GetProperty("calls")[FhirCallTrace.MaxCalls - 1].GetProperty("response").GetProperty("body").GetString()!.Contains("[MASKERT]"),
                "retained next-page URL is visibly masked");
        });
        yield return ("Kallinspektør: avbrutt strømming bevarer delvis respons og opprinnelig kansellering", async () =>
        {
            using var body = new StallingStream();
            var trace = new FhirCallTrace();
            using var client = new HttpClient(new Handler((_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) };
                response.Content.Headers.ContentType = new("application/fhir+json");
                return SysTask.FromResult(response);
            })) { Timeout = TimeSpan.FromMilliseconds(200) };
            using var request = new HttpRequestMessage(HttpMethod.Get, "http://127.0.0.1/fhir/Patient/test");
            try { await FhirHttpResponse.SendAsync(client, request, default, trace); throw new InvalidOperationException("expected timeout"); }
            catch (OperationCanceledException) { }
            var call = View(trace).GetProperty("calls")[0];
            Check(call.GetProperty("error").GetString() == "timeout-or-cancelled", "timeout category");
            Check(call.GetProperty("response").GetProperty("bodyTruncated").GetBoolean() && body.Disposed, "partial body and disposal");
        });
    }

    private static HttpResponseMessage Reply(string body, HttpStatusCode status = HttpStatusCode.OK, string media = "application/fhir+json")
        => new(status) { Content = new StringContent(body, Encoding.UTF8, media) };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => send(request, ct);
    }
    private sealed class StallingStream() : MemoryStream(Encoding.UTF8.GetBytes("{"))
    {
        public bool Disposed { get; private set; }
        public override bool CanSeek => false;
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (Position > 0) await SysTask.Delay(Timeout.InfiniteTimeSpan, ct);
            return await base.ReadAsync(buffer, ct);
        }
        protected override void Dispose(bool disposing) { Disposed = true; base.Dispose(disposing); }
    }
}
