using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using ProgettoMappe.Web.ReportFineStagione2;
using Xunit;

namespace ProgettoMappe.Api.Tests;

/// <summary>Modificare la slide parlando (task #513, pezzo C): domanda, lettura della risposta, chat spenta senza chiave. Senza rete.</summary>
public class ChatSlideTests
{
    [Fact]
    public void Domanda_TestiNumerati()
    {
        var d = ChatSlide.Domanda(11, ["Il 2026 a confronto", "Media delle\nmassime"], " scrivi media delle medie ");
        Assert.Contains("Slide 11.", d);
        Assert.Contains("[0] Il 2026 a confronto", d);
        Assert.Contains("[1] Media delle massime", d);
        Assert.EndsWith("Richiesta del consulente: scrivi media delle medie", d);
    }

    [Fact]
    public void Leggi_SoloModificheValide()
    {
        var r = ChatSlide.Leggi("""Ecco: {"risposta": "Fatto.", "modifiche": [{"i": 1, "testo": "Media delle medie"}, {"i": 9, "testo": "fuori"}, {"i": 0, "testo": ""}]}""", 2)!;
        Assert.Equal("Fatto.", r.Messaggio);
        var m = Assert.Single(r.Modifiche);
        Assert.Equal(1, m.I);
        Assert.Equal("Media delle medie", m.Testo);
        Assert.Null(ChatSlide.Leggi("non è json", 2));
        Assert.Equal("Nessuna modifica proposta.", ChatSlide.Leggi("""{"modifiche": []}""", 2)!.Messaggio);
    }

    [Fact]
    public async Task SenzaChiave_Spenta()
    {
        var conf = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["ReportFineStagione2:Chat:FileChiave"] = "" }).Build();
        var chat = new ChatSlide(new HttpClient(), conf, NullLogger<ChatSlide>.Instance);
        Assert.False(chat.Accesa);
        Assert.Null(await chat.ChiediAsync(11, ["x"], "y", CancellationToken.None));
        var assente = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            { ["ReportFineStagione2:Chat:FileChiave"] = Path.Combine(Path.GetTempPath(), "non-esiste-" + Guid.NewGuid()) }).Build();
        Assert.False(new ChatSlide(new HttpClient(), assente, NullLogger<ChatSlide>.Instance).Accesa);
    }

    [Fact]
    public void Script_NonNelPdf()
    {
        var s = ChatSlide.Script("/report-fine-stagione-2/1/2026/chat");
        Assert.Contains("\"/report-fine-stagione-2/1/2026/chat\"", s);
        Assert.Contains("stampa", s);
        Assert.Contains(".slide h1", s);
        Assert.DoesNotContain("__SEL__", s);
    }
}
