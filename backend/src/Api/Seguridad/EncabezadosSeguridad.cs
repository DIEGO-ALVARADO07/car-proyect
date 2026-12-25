namespace Inventario.Api.Seguridad;

/// <summary>
/// Encabezados de seguridad de todas las respuestas (también las de error). La API solo entrega JSON y
/// archivos para descargar: ninguna respuesta debe mostrarse como página ni quedar guardada en caché.
/// </summary>
internal static class EncabezadosSeguridad
{
    public static IApplicationBuilder UseEncabezadosSeguridad(this IApplicationBuilder app) => app.Use((http, siguiente) =>
    {
        http.Response.OnStarting(() =>
        {
            var encabezados = http.Response.Headers;
            encabezados.XContentTypeOptions = "nosniff";
            encabezados.XFrameOptions = "DENY";
            encabezados.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'";
            encabezados["Referrer-Policy"] = "no-referrer";
            encabezados.CacheControl = "no-store";
            return Task.CompletedTask;
        });
        return siguiente(http);
    });
}
