using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using ProgettoMappe.Web.Conoscenza;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>
/// Lettore di Bacca (task #513, pezzo F) provato con un file di token finto e risposte registrate: niente rete, niente token vero.
/// </summary>
public class LettoreBaccaTests : IDisposable
{
    private const string Base = "https://bacca.prova/api/report/v1";
    private readonly string _fileToken = Path.Combine(Path.GetTempPath(), $"bacca-finto-{Guid.NewGuid():N}.txt");

    public LettoreBaccaTests() => File.WriteAllText(_fileToken, "token-finto-123\n");

    public void Dispose() => File.Delete(_fileToken);

    /// <summary>Risponde con la prima risposta in coda per l'indirizzo (senza la query del limite) e tiene le richieste.</summary>
    private sealed class BaccaFinta : HttpMessageHandler
    {
        public readonly Dictionary<string, Queue<HttpResponseMessage>> Risposte = [];
        public readonly List<HttpRequestMessage> Richieste = [];

        public void Aggiungi(string indirizzo, HttpStatusCode codice, string corpo = "", TimeSpan? riprovaDopo = null)
        {
            var r = new HttpResponseMessage(codice) { Content = new StringContent(corpo, Encoding.UTF8, "application/json") };
            if (riprovaDopo is { } d)
                r.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(d);
            if (!Risposte.TryGetValue(indirizzo, out var coda))
                Risposte[indirizzo] = coda = new Queue<HttpResponseMessage>();
            coda.Enqueue(r);
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage richiesta, CancellationToken ct)
        {
            Richieste.Add(richiesta);
            var chiave = richiesta.RequestUri!.ToString().Replace("&limite=500", "").Replace("?limite=500", "");
            return Task.FromResult(Risposte.TryGetValue(chiave, out var coda) && coda.Count > 0
                ? coda.Dequeue() : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private (LettoreBacca Lettore, BaccaFinta Finta, List<TimeSpan> Attese) Crea(string? fileToken = null)
    {
        var finta = new BaccaFinta();
        var attese = new List<TimeSpan>();
        var lettore = new LettoreBacca(new HttpClient(finta), Options.Create(new BaccaOptions { Indirizzo = Base, FileToken = fileToken ?? _fileToken }),
            NullLogger<LettoreBacca>.Instance)
        {
            Attendi = (t, _) => { attese.Add(t); return Task.CompletedTask; },
        };
        return (lettore, finta, attese);
    }

    [Fact]
    public async Task Tenute_TutteLePagineColTokenDelFile()
    {
        var (lettore, finta, _) = Crea();
        finta.Aggiungi($"{Base}/tenute", HttpStatusCode.OK,
            """{"dati":[{"id":"t1","nome":"Michele Satta","location":"Bolgheri"}],"prossimo":"https://bacca.prova/api/report/v1/tenute?cursore=abc"}""");
        finta.Aggiungi($"{Base}/tenute?cursore=abc", HttpStatusCode.OK, """{"dati":[{"id":"t2","nome":"Cantina Due","location":null}],"prossimo":null}""");

        var tenute = await lettore.TenuteAsync(CancellationToken.None);

        Assert.Equal(["Michele Satta", "Cantina Due"], tenute.Select(t => t.Nome));
        Assert.All(finta.Richieste, r => Assert.Equal("Bearer token-finto-123", r.Headers.Authorization!.ToString()));
        Assert.Equal($"{Base}/tenute?limite=500", finta.Richieste[0].RequestUri!.ToString());
    }

    [Fact]
    public async Task Testo_IndiceRifatto_RiparteDallaPrimaPagina()
    {
        var (lettore, finta, _) = Crea();
        var prima = $"{Base}/testo?tenuta=t1";
        finta.Aggiungi(prima, HttpStatusCode.OK, """{"dati":[{"file_id":"f1","posizione":1,"testo":"vecchio"}],"prossimo":"https://bacca.prova/p2"}""");
        finta.Aggiungi("https://bacca.prova/p2", HttpStatusCode.Conflict);
        finta.Aggiungi(prima, HttpStatusCode.OK,
            """{"dati":[{"file_id":"f1","posizione":1,"pagina":2,"sezione":"Obiettivi","intestazione":"2026","testo":"Ridurre il rame","occurred_at":"2026-04-01T08:00:00Z","canale":"sharepoint"}],"prossimo":null}""");

        var blocchi = await lettore.TestoAsync("t1", null, CancellationToken.None);

        var b = Assert.Single(blocchi); // il blocco letto prima del 409 non resta
        Assert.Equal(("f1", 2, "Obiettivi", "Ridurre il rame"), (b.FileId, b.Pagina, b.Sezione, b.Testo));
        Assert.Equal(new DateTimeOffset(2026, 4, 1, 8, 0, 0, TimeSpan.Zero), b.Quando);
    }

    [Fact]
    public async Task Chat_TroppeRichieste_AspettaERiprova()
    {
        var (lettore, finta, attese) = Crea();
        var dal = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        var indirizzo = $"{Base}/chat?tenuta=t1&aggiornati_dal=2026-12-01T00%3A00%3A00Z";
        finta.Aggiungi(indirizzo, HttpStatusCode.TooManyRequests, riprovaDopo: TimeSpan.FromSeconds(7));
        finta.Aggiungi(indirizzo, HttpStatusCode.OK,
            """{"dati":[{"evento_id":"e1","canale":"whatsapp","occurred_at":"2026-12-02T10:00:00Z","autore":"Giovanni","testo":"Vendemmia finita","thread":""}],"prossimo":null}""");

        var messaggi = await lettore.ChatAsync("t1", dal, CancellationToken.None);

        Assert.Equal("Vendemmia finita", Assert.Single(messaggi).Testo);
        Assert.Contains(TimeSpan.FromSeconds(7), attese);
        Assert.Equal(2, finta.Richieste.Count);
    }

    [Fact]
    public async Task Errore_DiceIlCodiceMaiIlToken()
    {
        var (lettore, finta, _) = Crea();
        finta.Aggiungi($"{Base}/tenute", HttpStatusCode.Unauthorized);
        var errore = await Assert.ThrowsAsync<BaccaException>(() => lettore.TenuteAsync(CancellationToken.None));
        Assert.Equal(HttpStatusCode.Unauthorized, errore.Codice);
        Assert.Contains("401", errore.Message);
        Assert.DoesNotContain("token-finto", errore.Message);
    }

    [Fact]
    public async Task SenzaFileDelToken_Spenta()
    {
        var (lettore, finta, _) = Crea(Path.Combine(Path.GetTempPath(), "nessun-file-bacca.txt"));
        Assert.False(lettore.Acceso);
        await Assert.ThrowsAsync<BaccaException>(() => lettore.TenuteAsync(CancellationToken.None));
        Assert.Empty(finta.Richieste);
    }

    [Fact]
    public void Trova_PerNome_EDubbioNull()
    {
        TenutaBacca[] tenute = [new("t1", "Az. Agr. Michele Satta", null), new("t2", "Tenuta San Guido", null),
            new("t3", "Cantina Rossi", null), new("t4", "Rossi Vini", null)];
        Assert.Equal("t1", SlideTrova(tenute, "MICHELE SATTA"));
        Assert.Equal("t1", SlideTrova(tenute, "Società Agricola Michele Satta s.r.l."));
        Assert.Null(SlideTrova(tenute, "Rossi")); // due tenute possibili: la corrispondenza la conferma una persona
        Assert.Null(SlideTrova(tenute, "Altra azienda"));
    }

    private static string? SlideTrova(IEnumerable<TenutaBacca> tenute, string nome) => LettoreBacca.Trova(tenute, nome)?.Id;
}
