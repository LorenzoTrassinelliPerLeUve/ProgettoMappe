namespace ProgettoMappe.Web.Services;

/// <summary>
/// Task #462 (12/12): uno script di Blazor (<c>/_framework/…</c>) o di una libreria (<c>/_content/…</c>) che non c'è nella
/// pubblicazione non ha nessuna rotta, quindi cadeva nella regola «serve il login» e rispondeva 302 → /accesso. Il browser
/// non lo diceva e le pagine restavano senza interattività. Qui: 404 e un Warning nel log con il percorso, così si vede
/// subito che manca il file (immagine costruita male), non un problema di accesso. Va prima di <c>UseAuthorization</c>.
/// </summary>
public static class FileFramework
{
    public static bool DelFramework(PathString percorso) =>
        percorso.StartsWithSegments("/_framework") || percorso.StartsWithSegments("/_content");

    public static async Task ControllaAsync(HttpContext contesto, Func<Task> prossimo)
    {
        if (contesto.GetEndpoint() is not null || !DelFramework(contesto.Request.Path))
        {
            await prossimo();
            return;
        }

        contesto.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(FileFramework))
            .LogWarning("File statico del framework mancante nella pubblicazione: {Percorso}", contesto.Request.Path.Value);
        contesto.Response.StatusCode = StatusCodes.Status404NotFound;
    }
}
